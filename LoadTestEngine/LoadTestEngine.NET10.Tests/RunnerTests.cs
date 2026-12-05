using System.Text.Json;
using LoadTestEngine.Measurements;
using LoadTestEngine.Notifications;

namespace LoadTestEngine.Tests;

// End-to-end runs through the public API. Components are tested directly elsewhere;
// these two runs verify that the runner wires them together. A run takes at least its
// warm-up plus measurement time, so each run checks every observable contract it can.
public class RunnerTests
{
    private sealed class Worker
    {
        public int WarmupExecutions;
        public int MeasuredExecutions;
        public int MeasuredA;
        public int MeasuredB;
    }

    [Fact]
    public async Task Constant_run_counts_every_measured_execution_and_reports_it_consistently()
    {
        DirectoryInfo directory = IndependentSupport.Temp("constant-run");
        Worker[] workers = [new(), new(), new(), new()];
        int measuredA = 0, measuredB = 0, failedB = 0, calls = 0;
        TestScenario<Worker>[] scenarios =
        [
            new("A", 3, async worker =>
            {
                if (!Count(worker))
                {
                    await Task.Delay(1);
                    return;
                }

                Interlocked.Increment(ref measuredA);
                Interlocked.Increment(ref worker.MeasuredA);
                await MeasuredCall.RunAsync("call", () => Task.Delay(1));
                Interlocked.Increment(ref calls);
            }),
            new("B", 1, worker =>
            {
                if (!Count(worker))
                    return Task.CompletedTask;

                Interlocked.Increment(ref worker.MeasuredB);
                // Blocks its thread and completes synchronously; every third execution fails.
                Thread.Sleep(1);
                if (Interlocked.Increment(ref measuredB) % 3 == 0)
                {
                    Interlocked.Increment(ref failedB);
                    throw new InvalidOperationException();
                }
                return Task.CompletedTask;
            })
        ];

        LoadTestProgressEventArgs final = null;
        EventHandler<LoadTestProgressEventArgs> progress = (_, e) =>
        {
            if (e.Phase == LoadTestPhase.Completed)
                final = e;
        };
        TextWriter console = Console.Out;
        using var output = new StringWriter();
        LoadTestRunner.ProgressChanged += progress;
        Console.SetOut(output);
        try
        {
            var result = await LoadTestRunner.RunLoadAsync(workers, 1, 1, scenarios, directory.FullName);
            Console.SetOut(console);

            // Warm-up runs on every worker but is never recorded.
            Assert.All(workers, worker => Assert.True(worker.WarmupExecutions > 0 && worker.MeasuredExecutions > 0));
            // Each worker runs its own 3:1 cycle; any contiguous part of it stays within one cycle of the ratio.
            Assert.All(workers, worker =>
            {
                Assert.Equal(worker.MeasuredExecutions, worker.MeasuredA + worker.MeasuredB);
                Assert.InRange(worker.MeasuredA - 3 * worker.MeasuredB, -3, 3);
            });
            ScenarioResult a = Assert.Single(result.Scenarios, s => s.Name == "A");
            ScenarioResult b = Assert.Single(result.Scenarios, s => s.Name == "B");
            Assert.Equal(measuredA, IndependentSupport.Accounted(a));
            Assert.Equal(measuredB, IndependentSupport.Accounted(b));
            Assert.Equal(failedB, b.Statistics.FailedCount + b.CompletionTail.FailedCount);
            Assert.Equal(measuredA + measuredB, IndependentSupport.Accounted(result.OverallStatistics, result.CompletionTail));
            Assert.All(result.OverallStatistics.Errors.Concat(result.CompletionTail.Errors),
                error => Assert.Equal(typeof(InvalidOperationException).FullName, error.ExceptionType));
            Assert.Equal(measuredA, calls);
            Assert.Equal(calls, IndependentSupport.Accounted(Assert.Single(result.MeasuredCalls)));
            Assert.Equal(result.OverallStatistics.TotalCount, result.OverallStatistics.Timeline.Sum(s => s.TotalCount));
            Assert.Equal(workers.Length, result.WorkerCount);

            // Progress, console and HTML report describe the same result.
            Assert.NotNull(final);
            Assert.Equal(result.OverallStatistics.TotalCount, final.Completed);
            Assert.Equal(result.OverallStatistics.FailedCount, final.Failed);
            Assert.Equal(result.OverallStatistics.Throughput.Mean, final.Rps, 6);
            long records = IndependentSupport.Accounted(result.OverallStatistics, result.CompletionTail) + calls;
            string text = output.ToString();
            Assert.Contains($"{records:N0} / {records:N0} ({100.0:F2}%)", text);
            Assert.Contains("ERRORS BY SCENARIO", text);
            using JsonDocument report = IndependentSupport.ReadReportData(
                Assert.Single(directory.GetFiles("loadtest_report_*.html")).FullName);
            Assert.Equal(result.OverallStatistics.TotalCount,
                report.RootElement.GetProperty("overall").GetProperty("count").GetInt64());
            Assert.Equal(2, report.RootElement.GetProperty("scenarios").GetArrayLength());
            var callJson = Assert.Single(report.RootElement.GetProperty("calls").EnumerateArray());
            Assert.Equal("call", callJson.GetProperty("name").GetString());
            Assert.Equal(Assert.Single(result.MeasuredCalls).Statistics.TotalCount,
                callJson.GetProperty("stats").GetProperty("count").GetInt64());

            Assert.Empty(directory.GetFiles("log_*.txt"));
            IndependentSupport.AssertNoMeasurementFiles(directory.FullName);
        }
        finally
        {
            Console.SetOut(console);
            LoadTestRunner.ProgressChanged -= progress;
            directory.Delete(recursive: true);
        }
    }

    [Fact(Timeout = 60_000)]
    public async Task Stepped_run_activates_later_workers_at_the_step_boundary_and_isolates_output_failures()
    {
        const string scenarioName = "<script>step</script>";
        DirectoryInfo directory = IndependentSupport.Temp("stepped-run");
        var warmup = new int[4];
        var measured = new int[4];
        var scenario = new TestScenario<int>(scenarioName, 1, async worker =>
        {
            if (MetricsCollector.Current.Value == null)
            {
                Interlocked.Increment(ref warmup[worker]);
                await Task.Delay(1);
                return;
            }

            Interlocked.Increment(ref measured[worker]);
            if (worker < 2)
                await MeasuredCall.RunAsync("first-step-call", () => Task.Delay(1));
            else
                await MeasuredCall.RunAsync("later-step-call", () => Task.Delay(1));
        });

        // Console output is enabled, but every console write and progress subscriber fails.
        EventHandler<LoadTestProgressEventArgs> failingSubscriber = (_, _) => throw new InvalidOperationException();
        TextWriter console = Console.Out;
        LoadTestRunner.ProgressChanged += failingSubscriber;
        Console.SetOut(new ThrowingTextWriter());
        try
        {
            var result = await LoadTestRunner.RunSteppedLoadAsync([0, 1, 2, 3], 1, 10, 2, [scenario],
                directory.FullName, consoleOutput: true);
            Console.SetOut(console);

            Assert.Equal([2, 4], result.Steps.Select(step => step.WorkerCount).ToArray());
            Assert.All(result.Steps, step => Assert.Equal(TimeSpan.FromSeconds(5), step.MeasurementDuration));
            // Only the first group warms up; a later worker never starts before its step.
            Assert.All(warmup[..2], count => Assert.True(count > 0));
            Assert.Equal([0, 0], warmup[2..]);
            Assert.Equal(0L, result.Steps[0].MeasuredCalls
                .Where(call => call.Name == "later-step-call").Sum(IndependentSupport.Accounted));
            Assert.True(IndependentSupport.Accounted(
                Assert.Single(result.Steps[1].MeasuredCalls, call => call.Name == "later-step-call")) > 0);

            long scenarios = result.Steps.Sum(step => step.OverallStatistics.TotalCount + step.CompletionTail.TotalCount);
            long calls = result.Steps.Sum(step => step.MeasuredCalls.Sum(IndependentSupport.Accounted));
            Assert.Equal(measured.Sum(), scenarios);
            Assert.Equal(measured.Sum(), calls);
            Assert.All(result.Steps, step =>
                Assert.Equal(step.OverallStatistics.TotalCount, step.OverallStatistics.Timeline.Sum(s => s.TotalCount)));

            // The report is still written, escapes user text and matches the result.
            string html = Assert.Single(directory.GetFiles("loadtest_report_*.html")).FullName;
            Assert.DoesNotContain(scenarioName, File.ReadAllText(html));
            using JsonDocument report = IndependentSupport.ReadReportData(html);
            JsonElement steps = report.RootElement.GetProperty("steps");
            Assert.Equal(2, steps.GetArrayLength());
            for (int i = 0; i < 2; ++i)
            {
                Assert.Equal(result.Steps[i].WorkerCount, steps[i].GetProperty("workers").GetInt32());
                Assert.Equal(result.Steps[i].OverallStatistics.TotalCount,
                    steps[i].GetProperty("overall").GetProperty("count").GetInt64());
                Assert.Equal(scenarioName, steps[i].GetProperty("scenarios")[0].GetProperty("name").GetString());
            }

            // Output failures are logged instead of being hidden or failing the run.
            Assert.NotEmpty(directory.GetFiles("log_*.txt"));
            IndependentSupport.AssertNoMeasurementFiles(directory.FullName);
        }
        finally
        {
            Console.SetOut(console);
            LoadTestRunner.ProgressChanged -= failingSubscriber;
            directory.Delete(recursive: true);
        }
    }

    // Returns true for a measured execution; warm-up executions run without a collector.
    private static bool Count(Worker worker)
    {
        if (MetricsCollector.Current.Value == null)
        {
            Interlocked.Increment(ref worker.WarmupExecutions);
            return false;
        }

        Interlocked.Increment(ref worker.MeasuredExecutions);
        return true;
    }
}
