using LoadTestEngine.Notifications;

namespace LoadTestEngine;

/// <summary>Runs constant and stepped load tests and collects performance measurements.</summary>
public static class LoadTestRunner
{
    /// <summary>Reports warm-up and measurement progress, independently of console output.</summary>
    /// <remarks>
    /// Notifications are normally sampled once per second, with a final notification after workers finish but before metrics processing and report generation.
    /// Handlers run synchronously on the notifying thread; keep them short and unsubscribe when no longer needed. Subscriber exceptions are isolated and logged.
    /// The sender is null. A completed notification does not indicate that report generation or cleanup has finished.
    /// </remarks>
    public static event EventHandler<LoadTestProgressEventArgs> ProgressChanged;

    /// <summary>Runs a constant load test with a single scenario and integer worker identifiers.</summary>
    /// <param name="workerCount">Number of configured workers, from 1 to 3,000,000.</param>
    /// <param name="warmupInSeconds">Warm-up duration in seconds, from 0 to 3600. Warm-up executions are not recorded.</param>
    /// <param name="durationInSeconds">Measurement duration in seconds, from 1 to 86400.</param>
    /// <param name="scenario">Asynchronous handler receiving a zero-based worker identifier.</param>
    /// <param name="workingDirectory">Dedicated directory for temporary measurements, reports, and diagnostic logs. If null, uses LoadTest_Engine under the local application data directory. Existing files matching load_test_*_*.bin are deleted at startup; do not store unrelated files with these names here.</param>
    /// <param name="consoleOutput">Whether to write progress and results to the console.</param>
    /// <param name="generateHtmlReport">Whether to save a self-contained HTML report in the working directory. Report-writing failures are logged without discarding the calculated result.</param>
    /// <param name="cancellationToken">Token used to cancel scheduling and processing. It is not passed to scenario handlers; capture it in a handler or context if needed.</param>
    /// <returns>A task that returns the test results after processing and cleanup.</returns>
    /// <remarks>Each worker repeatedly invokes the handler. See the generic overload for measurement and execution semantics.</remarks>
    /// <exception cref="ArgumentNullException">The scenario handler is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The worker count or a duration is outside its supported range.</exception>
    /// <exception cref="ArgumentException">The working directory is invalid.</exception>
    /// <exception cref="InvalidOperationException">Another load test is already running.</exception>
    /// <exception cref="OperationCanceledException">The run is canceled.</exception>
    public static Task<LoadTestResult> RunAsync(
        int workerCount,
        int warmupInSeconds,
        int durationInSeconds,
        TestHandler<int> scenario,
        string workingDirectory = null,
        bool consoleOutput = true,
        bool generateHtmlReport = true,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(workerCount, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(workerCount, GlobalState.MaxWorkers);

        return LoadTestRunner.RunAsync(
            Enumerable.Range(0, workerCount).ToArray(),
            warmupInSeconds,
            durationInSeconds,
            new TestScenario<int>[] { new TestScenario<int>("Test Scenario", 1, scenario) },
            workingDirectory,
            consoleOutput,
            generateHtmlReport,
            cancellationToken);
    }

    /// <summary>Runs a constant load test with weighted scenarios and individual worker contexts.</summary>
    /// <typeparam name="T">The type of the individual worker context.</typeparam>
    /// <param name="workerContexts">One context per configured worker, with 1 to 3,000,000 entries. Each worker receives its own array entry for every scenario execution.</param>
    /// <param name="warmupInSeconds">Warm-up duration in seconds, from 0 to 3600. Warm-up executions are not recorded.</param>
    /// <param name="durationInSeconds">Measurement duration in seconds, from 1 to 86400.</param>
    /// <param name="scenarios">Between 1 and 100 non-null scenarios with unique names. Relative weights determine the repeated execution schedule of each worker.</param>
    /// <param name="workingDirectory">Dedicated directory for temporary measurements, reports, and diagnostic logs. If null, uses LoadTest_Engine under the local application data directory. Existing files matching load_test_*_*.bin are deleted at startup; do not store unrelated files with these names here.</param>
    /// <param name="consoleOutput">Whether to write progress and results to the console.</param>
    /// <param name="generateHtmlReport">Whether to save a self-contained HTML report in the working directory. Report-writing failures are logged without discarding the calculated result.</param>
    /// <param name="cancellationToken">Token used to cancel scheduling and processing. It is not passed to scenario handlers; capture it in a handler or context if needed.</param>
    /// <returns>A task that returns the aggregated constant load results after processing and cleanup.</returns>
    /// <remarks>
    /// Workers execute scenarios sequentially within each worker; actual concurrency depends on runtime scheduling and the workload.
    /// Only one load test may run at a time; a machine-wide named mutex also prevents simultaneous runs by other instances of the engine.
    /// Do not modify the supplied arrays during a run. Await all work started by a scenario, including measured calls; detached work is not supported.
    /// Warm-up failures are not recorded. During measurement, handler exceptions are counted as failures and do not by themselves stop the test.
    /// Operations completing at or after the measurement boundary are reported separately in the completion tail. Cancellation does not return a partial result.
    /// Temporary measurement files are also removed during cleanup on a best-effort basis.
    /// </remarks>
    /// <exception cref="ArgumentNullException">A required array or scenario entry is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A worker count, scenario count, or duration is outside its supported range.</exception>
    /// <exception cref="ArgumentException">No scenarios are supplied, or the working directory is invalid.</exception>
    /// <exception cref="System.Data.DuplicateNameException">Scenario names are duplicated.</exception>
    /// <exception cref="InvalidOperationException">Another load test is already running.</exception>
    /// <exception cref="OperationCanceledException">The run is canceled.</exception>
    public static async Task<LoadTestResult> RunAsync<T>(
        T[] workerContexts,
        int warmupInSeconds,
        int durationInSeconds,
        TestScenario<T>[] scenarios,
        string workingDirectory = null,
        bool consoleOutput = true,
        bool generateHtmlReport = true,
        CancellationToken cancellationToken = default)
    {
        GlobalState.CaptureState();
        
        LoadTestContext<T> ctx = null;

        try
        {
            ctx = new LoadTestContext<T>(workerContexts, warmupInSeconds, durationInSeconds,
                scenarios, workingDirectory, consoleOutput, generateHtmlReport, cancellationToken);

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

            await Parallel.ForAsync<int>(0, workerContexts.Length, options, async (i, ct) =>
            {
                T context = workerContexts[i];
                var iterator = ctx.ScenarioSchedule.GetIterator();

                while (!ct.IsCancellationRequested)
                {
                    if (Stopwatch.GetTimestamp() >= measurementStartTimestamp)
                        break;

                    TestScenario<T> scenario = iterator.Next();
                    await scenario.ExecuteSafeAsync(context);
                }

                MetricsCollector currentCollector = ctx.Collectors[i % GlobalState.MaxCollectors];
                MetricsCollector.Current.Value = currentCollector;

                while (!ct.IsCancellationRequested)
                {
                    if (Stopwatch.GetTimestamp() >= measurementEndTimestamp)
                        break;

                    TestScenario<T> scenario = iterator.Next();
                    await scenario.ExecuteMeasuredAsync(context, currentCollector, measurementEndTimestamp);
                }
            });

            // Workers are finished. A completion after the configured measurement
            // end is stored in CompletionTail, not the normal statistics.
            await ctx.ProgressMonitor.CompleteAsync();

            ctx.ProgressMonitor = null; // CompleteAsync already disposed its timer.

            ctx.AddWarningsIfExists();

            await ctx.CompleteCollectors();

            LoadTestResult result = await ctx.CompileLoadTestResult();

            ctx.WriteResultIntoConsole();

            ctx.SaveReportResult(result);

            return result;
        }
        catch (Exception ex)
        {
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
    /// <typeparam name="T">The type of the individual worker context.</typeparam>
    /// <param name="workerContexts">One context per configured worker, with 1 to 3,000,000 entries. Each worker receives its own array entry for every scenario execution.</param>
    /// <param name="warmupInSeconds">Warm-up duration in seconds, from 0 to 3600. Warm-up executions are not recorded.</param>
    /// <param name="durationInSeconds">Measurement duration in seconds, from 1 to 86400.</param>
    /// <param name="stepCount">Number of load steps, from 2 to 20, not exceeding the worker count. Each step must last at least five seconds.</param>
    /// <param name="scenarios">Between 1 and 100 non-null scenarios with unique names. Relative weights determine the repeated execution schedule of each worker.</param>
    /// <param name="workingDirectory">Dedicated directory for temporary measurements, reports, and diagnostic logs. If null, uses LoadTest_Engine under the local application data directory. Existing files matching load_test_*_*.bin are deleted at startup; do not store unrelated files with these names here.</param>
    /// <param name="consoleOutput">Whether to write progress and results to the console.</param>
    /// <param name="generateHtmlReport">Whether to save a self-contained HTML report in the working directory. Report-writing failures are logged without discarding the calculated result.</param>
    /// <param name="cancellationToken">Token used to cancel scheduling and processing. It is not passed to scenario handlers; capture it in a handler or context if needed.</param>
    /// <returns>A task that returns the individual step results after processing and cleanup.</returns>
    /// <remarks>
    /// All scheduled workers can execute during the initial warm-up. During measurement, additional groups activate at each step boundary; previously activated workers remain active.
    /// Worker counts and whole seconds are divided evenly using integer division; any remainder is assigned to the final step.
    /// No stabilization interval is excluded. Each recorded operation is assigned to the step in which it starts (the final step also includes later starts of measured calls).
    /// Operations completing at or after that step's end are included in its completion tail rather than its normal statistics.
    /// Workers execute scenarios sequentially within each worker; actual concurrency depends on runtime scheduling and the workload.
    /// Only one load test may run at a time; a machine-wide named mutex also prevents simultaneous runs by other instances of the engine.
    /// Do not modify the supplied arrays during a run. Await all work started by a scenario, including measured calls; detached work is not supported.
    /// Warm-up failures are not recorded. During measurement, handler exceptions are counted as failures and do not by themselves stop the test.
    /// Cancellation does not return a partial result.
    /// Temporary measurement files are also removed during cleanup on a best-effort basis.
    /// </remarks>
    /// <exception cref="ArgumentNullException">A required array or scenario entry is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A worker count, scenario count, step count, or duration is outside its supported range.</exception>
    /// <exception cref="ArgumentException">No scenarios are supplied, a step is shorter than five seconds, or the working directory is invalid.</exception>
    /// <exception cref="System.Data.DuplicateNameException">Scenario names are duplicated.</exception>
    /// <exception cref="InvalidOperationException">Another load test is already running.</exception>
    /// <exception cref="OperationCanceledException">The run is canceled.</exception>
    public static async Task<SteppedLoadTestResult> RunSteppedLoadAsync<T>(
        T[] workerContexts,
        int warmupInSeconds,
        int durationInSeconds,
        int stepCount,
        TestScenario<T>[] scenarios,
        string workingDirectory = null,
        bool consoleOutput = true,
        bool generateHtmlReport = true,
        CancellationToken cancellationToken = default)
    {
        GlobalState.CaptureState();

        LoadTestContext<T> ctx = null;

        try
        {
            ctx = new LoadTestContext<T>(workerContexts, warmupInSeconds, durationInSeconds,
                scenarios, workingDirectory, consoleOutput, generateHtmlReport, cancellationToken);

            ctx.InitializeAndStartApp(stepCount);

            ctx.StartMonitoringGC();

            ctx.CalibrateTimestamps();
            long measurementStartTimestamp = ctx.MeasurementStartTimestamp;
            long measurementEndTimestamp = ctx.MeasurementEndTimestamp;

            ctx.StartProgressMonitor();

            int[] delays = LoadTestContext<T>.BuildWorkerActivationOffsets(
                workerContexts.Length, stepCount, durationInSeconds);

            ParallelOptions options = new()
            {
                MaxDegreeOfParallelism = workerContexts.Length,
                CancellationToken = cancellationToken,
            };

            await Parallel.ForAsync<int>(0, workerContexts.Length, options, async (i, ct) =>
            {
                T context = workerContexts[i];
                var iterator = ctx.ScenarioSchedule.GetIterator();

                while (!ct.IsCancellationRequested)
                {
                    if (Stopwatch.GetTimestamp() >= measurementStartTimestamp)
                        break;

                    TestScenario<T> scenario = iterator.Next();
                    await scenario.ExecuteSafeAsync(context);
                }

                MetricsCollector currentCollector = ctx.Collectors[i % GlobalState.MaxCollectors];
                MetricsCollector.Current.Value = currentCollector;

                long activationTimestamp = measurementStartTimestamp + delays[i] * Stopwatch.Frequency;
                long remainingTicks = activationTimestamp - Stopwatch.GetTimestamp();

                if (remainingTicks > 0)
                {
                    await Task.Delay(
                        TimeSpan.FromSeconds((double)remainingTicks / Stopwatch.Frequency),
                        ct);
                }

                while (!ct.IsCancellationRequested)
                {
                    if (Stopwatch.GetTimestamp() >= measurementEndTimestamp)
                        break;

                    TestScenario<T> scenario = iterator.Next();
                    await scenario.ExecuteMeasuredAsync(context, currentCollector, measurementEndTimestamp);
                }
            });

            // Workers are finished. A completion after the configured measurement
            // end is stored in CompletionTail, not the normal statistics.
            await ctx.ProgressMonitor.CompleteAsync();

            ctx.ProgressMonitor = null; // CompleteAsync already disposed its timer.

            ctx.AddWarningsIfExists();

            await ctx.CompleteCollectors();

            SteppedLoadTestResult result = await ctx.CompileSteppedLoadTestResult(stepCount);
            ctx.WriteResultIntoConsole(result);
            ctx.SaveReportResult(result);
            return result;
        }
        catch (Exception ex)
        {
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
