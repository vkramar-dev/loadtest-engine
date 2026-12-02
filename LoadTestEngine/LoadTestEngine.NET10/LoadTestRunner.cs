/*
 * LoadTest Engine
 * Precision at scale.
 *
 * Copyright (c) 2026 Vladimir Kramar
 * Licensed under the MIT License.
 *
 * https://github.com/vkramar-dev/loadtest-engine
 */

using LoadTestEngine.Notifications;

namespace LoadTestEngine;

/// <summary>Runs constant and stepped load tests and collects performance measurements.</summary>
public static class LoadTestRunner
{
    /// <summary>Reports warm-up and measurement progress, independently of console output.</summary>
    /// <remarks>
    /// Notifications are normally sent once per second.
    /// Handlers run synchronously; keep them short and unsubscribe when no longer needed.
    /// The completed notification indicates that workers have finished, not that results are ready.
    /// </remarks>
    public static event EventHandler<LoadTestProgressEventArgs> ProgressChanged;

    /// <summary>Runs a constant load test with a single scenario and integer worker identifiers.</summary>
    /// <param name="workerCount">Number of configured workers, from 1 to 3,000,000.</param>
    /// <param name="warmupInSeconds">Warm-up duration in seconds, from 0 to 3600. Warm-up executions are not recorded.</param>
    /// <param name="durationInSeconds">Measurement duration in seconds, from 1 to 86400.</param>
    /// <param name="scenario">Asynchronous handler receiving a zero-based worker identifier.</param>
    /// <param name="workingDirectory">Dedicated directory for temporary measurements, reports, and diagnostic logs. If null, uses loadtest_engine under the local application data directory. Existing files matching load_test_*_*.bin are deleted at startup; do not store unrelated files with these names here.</param>
    /// <param name="consoleOutput">Whether to write progress and results to the console.</param>
    /// <param name="generateHtmlReport">Whether to save a self-contained HTML report in the working directory. Report-writing failures are logged without discarding the calculated result.</param>
    /// <param name="validateMeasurementData">Whether to verify each persisted measurement segment has its expected byte length. If false, whole-record count mismatches are accepted and results may be inaccurate; structural and I/O checks still apply.</param>
    /// <param name="cancellationToken">Token used to cancel scheduling and processing. It is not passed to scenario handlers; capture it in a handler or context if needed.</param>
    /// <returns>A task that returns the test results after processing and cleanup.</returns>
    /// <remarks>Each worker repeatedly invokes the handler. Prefer asynchronous, non-blocking handlers.
    /// The configured worker count is not a guarantee of actual concurrency.
    /// See the generic overload for measurement and execution semantics.</remarks>
    /// <exception cref="ArgumentNullException">The scenario handler is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The worker count or a duration is outside its supported range.</exception>
    /// <exception cref="ArgumentException">The working directory is empty or whitespace, or path normalization rejects the argument.</exception>
    /// <exception cref="System.IO.IOException">An I/O error prevents preparing the working directory (including paths rejected by the file system), or storing or reading measurements.</exception>
    /// <exception cref="System.IO.InvalidDataException">A measurement segment is structurally invalid, or its length differs from the expected length when validation is enabled.</exception>
    /// <exception cref="UnauthorizedAccessException">The working directory or measurement files cannot be accessed due to insufficient permissions.</exception>
    /// <exception cref="InvalidOperationException">Another load test is already running.</exception>
    /// <exception cref="OperationCanceledException">The run is canceled.</exception>
    public static Task<LoadTestResult> RunLoadAsync(
        int workerCount,
        int warmupInSeconds,
        int durationInSeconds,
        TestHandler<int> scenario,
        string workingDirectory = null,
        bool consoleOutput = true,
        bool generateHtmlReport = true,
        bool validateMeasurementData = true,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(workerCount, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(workerCount, GlobalState.MaxWorkers);

        return LoadTestRunner.RunLoadAsync(
            Enumerable.Range(0, workerCount).ToArray(),
            warmupInSeconds,
            durationInSeconds,
            new TestScenario<int>[] { new TestScenario<int>("Test Scenario", 1, scenario) },
            workingDirectory,
            consoleOutput,
            generateHtmlReport,
            validateMeasurementData,
            cancellationToken);
    }

    /// <summary>Runs a constant load test with weighted scenarios and individual worker contexts.</summary>
    /// <typeparam name="TWorkerContext">The type of the individual worker context.</typeparam>
    /// <param name="workerContexts">One context per configured worker, with 1 to 3,000,000 entries. Each worker receives its own array entry for every scenario execution.</param>
    /// <param name="warmupInSeconds">Warm-up duration in seconds, from 0 to 3600. Warm-up executions are not recorded.</param>
    /// <param name="durationInSeconds">Measurement duration in seconds, from 1 to 86400.</param>
    /// <param name="scenarios">Between 1 and 100 non-null scenarios with unique names. Relative weights determine the repeated execution schedule of each worker.</param>
    /// <param name="workingDirectory">Dedicated directory for temporary measurements, reports, and diagnostic logs. If null, uses loadtest_engine under the local application data directory. Existing files matching load_test_*_*.bin are deleted at startup; do not store unrelated files with these names here.</param>
    /// <param name="consoleOutput">Whether to write progress and results to the console.</param>
    /// <param name="generateHtmlReport">Whether to save a self-contained HTML report in the working directory. Report-writing failures are logged without discarding the calculated result.</param>
    /// <param name="validateMeasurementData">Whether to verify each persisted measurement segment has its expected byte length. If false, whole-record count mismatches are accepted and results may be inaccurate; structural and I/O checks still apply.</param>
    /// <param name="cancellationToken">Token used to cancel scheduling and processing. It is not passed to scenario handlers; capture it in a handler or context if needed.</param>
    /// <returns>A task that returns the aggregated constant load results after processing and cleanup.</returns>
    /// <remarks>
    /// Workers execute scenarios concurrently using multithreaded and asynchronous execution.
    /// Prefer asynchronous, non-blocking handlers. CPU-bound or blocking handlers, including
    /// handlers that repeatedly complete synchronously, can monopolize ThreadPool threads
    /// and delay or prevent other workers from starting within the measurement window.
    /// Worker counts in results and reports describe configured load, not observed concurrency.
    /// Actual concurrency may be lower without an explicit warning.
    /// Only one load test session may run at a time on the same machine.
    /// Await all operations started within a scenario.
    /// Warm-up executions are not recorded. Handler exceptions during measurement are recorded as failures without stopping the session.
    /// Operations completing at or after the measurement boundary are reported in the completion tail.
    /// Cancellation does not return partial results.
    /// Temporary measurement files are removed on a best-effort basis.
    /// </remarks>
    /// <exception cref="ArgumentNullException">A required array or scenario entry is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A worker count, scenario count, or duration is outside its supported range.</exception>
    /// <exception cref="ArgumentException">No scenarios are supplied, or the working directory is empty or whitespace, or path normalization rejects the argument.</exception>
    /// <exception cref="System.Data.DuplicateNameException">Scenario names are duplicated.</exception>
    /// <exception cref="System.IO.IOException">An I/O error prevents preparing the working directory (including paths rejected by the file system), or storing or reading measurements.</exception>
    /// <exception cref="System.IO.InvalidDataException">A measurement segment is structurally invalid, or its length differs from the expected length when validation is enabled.</exception>
    /// <exception cref="UnauthorizedAccessException">The working directory or measurement files cannot be accessed due to insufficient permissions.</exception>
    /// <exception cref="InvalidOperationException">Another load test is already running.</exception>
    /// <exception cref="OperationCanceledException">The run is canceled.</exception>
    public static async Task<LoadTestResult> RunLoadAsync<TWorkerContext>(
        TWorkerContext[] workerContexts,
        int warmupInSeconds,
        int durationInSeconds,
        TestScenario<TWorkerContext>[] scenarios,
        string workingDirectory = null,
        bool consoleOutput = true,
        bool generateHtmlReport = true,
        bool validateMeasurementData = true,
        CancellationToken cancellationToken = default)
    {
        LoadTestContext<TWorkerContext>.ValidateParams(workerContexts, warmupInSeconds, durationInSeconds,
            scenarios, workingDirectory, null);

        GlobalState.CaptureState();

        LoadTestContext<TWorkerContext> ctx = null;

        try
        {
            ctx = new LoadTestContext<TWorkerContext>(workerContexts, warmupInSeconds, durationInSeconds,
                scenarios, workingDirectory, consoleOutput, generateHtmlReport, cancellationToken,
                validateMeasurementData);

            ctx.InitializeAndStartApp();

            ctx.StartMonitoringGC();

            ctx.CalibrateTimestamps();
            long measurementStartTimestamp = ctx.MeasurementStartTimestamp;
            long measurementEndTimestamp = ctx.MeasurementEndTimestamp;

            ctx.StartProgressMonitor();

            ParallelOptions options = new()
            {
                MaxDegreeOfParallelism = workerContexts.Length,
                CancellationToken = cancellationToken,
            };

            /*
             * Execute independent workers concurrently. Each worker maintains its own
             * context and scenario schedule iterator throughout the load test.
             */
            await Parallel.ForAsync<int>(0, workerContexts.Length, options, async (i, ct) =>
            {
                TWorkerContext context = workerContexts[i];
                var iterator = ctx.ScenarioSchedule.GetIterator();

                // Warm-up runs without a bound collector, so nested calls are not measured.
                while (!ct.IsCancellationRequested)
                {
                    if (Stopwatch.GetTimestamp() >= measurementStartTimestamp)
                        break;

                    TestScenario<TWorkerContext> scenario = iterator.Next();
                    await scenario.ExecuteSafeAsync(context);
                }

                // Distribute workers across the bounded collector pool. AsyncLocal
                // lets nested measured calls use the same collector across awaits.
                MetricsCollector currentCollector = ctx.Collectors[i % GlobalState.MaxCollectors];
                MetricsCollector.Current.Value = currentCollector;

                /*
                 * Main measurement loop. Each worker continuously executes weighted
                 * scenarios sequentially until the measurement window closes
                 * or cancellation is requested.
                 * Operations already in progress are allowed to complete.
                 */
                while (!ct.IsCancellationRequested)
                {
                    if (Stopwatch.GetTimestamp() >= measurementEndTimestamp)
                        break;

                    TestScenario<TWorkerContext> scenario = iterator.Next();
                    await scenario.ExecuteMeasuredAsync(context, currentCollector, measurementEndTimestamp);
                }
            });

            // All in-flight scenarios have finished. The metrics processor
            // separates late completions from normal statistics.
            await ctx.ProgressMonitor.CompleteAsync();

            ctx.ProgressMonitor = null; // CompleteAsync already disposed its timer.

            ctx.AddWarningsIfExists();

            await ctx.CompleteCollectors();

            LoadTestResult result = await ctx.CompileLoadTestResult();

            ctx.WriteResultIntoConsole();

            ctx.SaveReportResult(result);

            return result;
        }
        catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested
            && ex.CancellationToken == cancellationToken)
        {
            throw;
        }
        catch (Exception ex)
        {
            if (ctx != null)
                DiagnosticLogger.Write(ex, GlobalState.PathToFolder ?? workingDirectory);
            throw;
        }
        finally
        {
            try
            {
                if (ctx != null)
                    await ctx.CleanUp();
            }
            finally
            {
                GlobalState.ReleaseState();
            }
        }
    }

    /// <summary>Runs a stepped load test by progressively activating groups of workers during measurement.</summary>
    /// <typeparam name="TWorkerContext">The type of the individual worker context.</typeparam>
    /// <param name="workerContexts">One context per configured worker, with 1 to 3,000,000 entries. Each worker receives its own array entry for every scenario execution.</param>
    /// <param name="warmupInSeconds">Warm-up duration in seconds, from 0 to 3600. Warm-up executions are not recorded.</param>
    /// <param name="durationInSeconds">Measurement duration in seconds, from 1 to 86400.</param>
    /// <param name="stepCount">Number of load steps, from 2 to 20, not exceeding the worker count. Each step must last at least five seconds.</param>
    /// <param name="scenarios">Between 1 and 100 non-null scenarios with unique names. Relative weights determine the repeated execution schedule of each worker.</param>
    /// <param name="workingDirectory">Dedicated directory for temporary measurements, reports, and diagnostic logs. If null, uses loadtest_engine under the local application data directory. Existing files matching load_test_*_*.bin are deleted at startup; do not store unrelated files with these names here.</param>
    /// <param name="consoleOutput">Whether to write progress and results to the console.</param>
    /// <param name="generateHtmlReport">Whether to save a self-contained HTML report in the working directory. Report-writing failures are logged without discarding the calculated result.</param>
    /// <param name="validateMeasurementData">Whether to verify each persisted measurement segment has its expected byte length. If false, whole-record count mismatches are accepted and results may be inaccurate; structural and I/O checks still apply.</param>
    /// <param name="cancellationToken">Token used to cancel scheduling and processing. It is not passed to scenario handlers; capture it in a handler or context if needed.</param>
    /// <returns>A task that returns the individual step results after processing and cleanup.</returns>
    /// <remarks>
    /// Only workers from the first step are scheduled to participate in warm-up. During measurement,
    /// additional worker groups are scheduled to activate at each step and remain eligible to run.
    /// Blocking or synchronously completing handlers may delay activation beyond the intended step
    /// or prevent activation altogether before the measurement window ends.
    /// Any remaining workers or seconds are assigned to the final step.
    /// Operations are attributed to their starting step; completions at or after its end are reported in its completion tail.
    /// Workers execute scenarios concurrently using multithreaded and asynchronous execution.
    /// Prefer asynchronous, non-blocking handlers. CPU-bound or blocking handlers, including
    /// handlers that repeatedly complete synchronously, can monopolize ThreadPool threads
    /// and delay or prevent other workers from starting within the measurement window.
    /// Worker counts in results and reports describe configured load, not observed concurrency.
    /// Actual concurrency may be lower without an explicit warning.
    /// Only one load test session may run at a time on the same machine.
    /// Await all operations started within a scenario.
    /// Warm-up executions are not recorded. Handler exceptions during measurement are recorded as failures without stopping the session.
    /// Cancellation does not return partial results.
    /// Temporary measurement files are removed on a best-effort basis.
    /// </remarks>
    /// <exception cref="ArgumentNullException">A required array or scenario entry is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A worker count, scenario count, step count, or duration is outside its supported range.</exception>
    /// <exception cref="ArgumentException">No scenarios are supplied, a step is shorter than five seconds, or the working directory is empty or whitespace, or path normalization rejects the argument.</exception>
    /// <exception cref="System.Data.DuplicateNameException">Scenario names are duplicated.</exception>
    /// <exception cref="System.IO.IOException">An I/O error prevents preparing the working directory (including paths rejected by the file system), or storing or reading measurements.</exception>
    /// <exception cref="System.IO.InvalidDataException">A measurement segment is structurally invalid, or its length differs from the expected length when validation is enabled.</exception>
    /// <exception cref="UnauthorizedAccessException">The working directory or measurement files cannot be accessed due to insufficient permissions.</exception>
    /// <exception cref="InvalidOperationException">Another load test is already running.</exception>
    /// <exception cref="OperationCanceledException">The run is canceled.</exception>
    public static async Task<SteppedLoadTestResult> RunSteppedLoadAsync<TWorkerContext>(
        TWorkerContext[] workerContexts,
        int warmupInSeconds,
        int durationInSeconds,
        int stepCount,
        TestScenario<TWorkerContext>[] scenarios,
        string workingDirectory = null,
        bool consoleOutput = true,
        bool generateHtmlReport = true,
        bool validateMeasurementData = true,
        CancellationToken cancellationToken = default)
    {
        LoadTestContext<TWorkerContext>.ValidateParams(workerContexts, warmupInSeconds, durationInSeconds,
            scenarios, workingDirectory, stepCount);

        GlobalState.CaptureState();

        LoadTestContext<TWorkerContext> ctx = null;

        try
        {
            ctx = new LoadTestContext<TWorkerContext>(workerContexts, warmupInSeconds, durationInSeconds,
                scenarios, workingDirectory, consoleOutput, generateHtmlReport, cancellationToken,
                validateMeasurementData);

            ctx.InitializeAndStartApp(stepCount);

            ctx.StartMonitoringGC();

            ctx.CalibrateTimestamps();
            long measurementStartTimestamp = ctx.MeasurementStartTimestamp;
            long measurementEndTimestamp = ctx.MeasurementEndTimestamp;

            ctx.StartProgressMonitor();

            int[] delays = LoadTestContext<TWorkerContext>.BuildWorkerActivationOffsets(
                workerContexts.Length, stepCount, durationInSeconds);

            ParallelOptions options = new()
            {
                MaxDegreeOfParallelism = workerContexts.Length,
                CancellationToken = cancellationToken,
            };

            /*
             * Execute independent workers concurrently, progressively activating
             * worker groups according to the configured load steps.
             * Each worker maintains its own context and scenario schedule iterator.
             */
            await Parallel.ForAsync<int>(0, workerContexts.Length, options, async (i, ct) =>
            {
                TWorkerContext context = workerContexts[i];
                var iterator = ctx.ScenarioSchedule.GetIterator();

                if (delays[i] == 0)
                {
                    // Warm-up runs without a bound collector, so nested calls are not measured.
                    while (!ct.IsCancellationRequested)
                    {
                        if (Stopwatch.GetTimestamp() >= measurementStartTimestamp)
                            break;

                        TestScenario<TWorkerContext> scenario = iterator.Next();
                        await scenario.ExecuteSafeAsync(context);
                    }
                }

                // Distribute workers across the bounded collector pool. AsyncLocal
                // lets nested measured calls use the same collector across awaits.
                MetricsCollector currentCollector = ctx.Collectors[i % GlobalState.MaxCollectors];
                MetricsCollector.Current.Value = currentCollector;

                // Anchor activation to the common measurement clock, not the end of
                // this worker's warm-up, which may have overrun the boundary.
                long activationTimestamp = measurementStartTimestamp + delays[i] * Stopwatch.Frequency;
                long remainingTicks = activationTimestamp - Stopwatch.GetTimestamp();

                if (remainingTicks > 0)
                {
                    await Task.Delay(
                        TimeSpan.FromSeconds((double)remainingTicks / Stopwatch.Frequency),
                        ct);
                }

                // A timer may wake early; never activate before the step boundary.
                while (Stopwatch.GetTimestamp() < activationTimestamp)
                    await Task.Delay(1);

                /*
                 * Main measurement loop. Each worker continuously executes weighted
                 * scenarios sequentially until the measurement window closes
                 * or cancellation is requested.
                 * Operations already in progress are allowed to complete.
                 */
                while (!ct.IsCancellationRequested)
                {
                    if (Stopwatch.GetTimestamp() >= measurementEndTimestamp)
                        break;

                    TestScenario<TWorkerContext> scenario = iterator.Next();
                    await scenario.ExecuteMeasuredAsync(context, currentCollector, measurementEndTimestamp);
                }
            });

            // All in-flight scenarios have finished. The metrics processor
            // separates late completions from normal statistics.
            await ctx.ProgressMonitor.CompleteAsync();

            ctx.ProgressMonitor = null; // CompleteAsync already disposed its timer.

            ctx.AddWarningsIfExists();

            await ctx.CompleteCollectors();

            SteppedLoadTestResult result = await ctx.CompileSteppedLoadTestResult(stepCount);
            ctx.WriteResultIntoConsole(result);
            ctx.SaveReportResult(result);
            return result;
        }
        catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested
            && ex.CancellationToken == cancellationToken)
        {
            throw;
        }
        catch (Exception ex)
        {
            if (ctx != null)
                DiagnosticLogger.Write(ex, GlobalState.PathToFolder ?? workingDirectory);
            throw;
        }
        finally
        {
            try
            {
                if (ctx != null)
                    await ctx.CleanUp();
            }
            finally
            {
                GlobalState.ReleaseState();
            }
        }
    }

    // Event invocation and subscriber isolation belong to LoadTestProgressMonitor.
    internal static EventHandler<LoadTestProgressEventArgs> GetProgressChangedSubscribers() => ProgressChanged;
}
