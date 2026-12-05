using LoadTestEngine.Measurements;
using LoadTestEngine.Metrics;
using LoadTestEngine.Notifications;
using LoadTestEngine.Reports;
using System.Text.Json;

namespace LoadTestEngine.Tests;

public class SteppedReportTests
{
    [Fact]
    public void Stepped_report_maps_every_step_and_escapes_user_text()
    {
        const string scenario = "<script>scenario</script>";
        const string call = "inner<&>";
        static LoadTestStepResult Step(int number, int workers, long count, long tail, long calls) => new()
        {
            StepNumber = number,
            WorkerCount = workers,
            MeasurementDuration = TimeSpan.FromSeconds(5),
            OverallStatistics = new ExecutionStatistics
            {
                TotalCount = count, SuccessCount = count,
                Throughput = new ThroughputStatistics { Mean = count / 5d },
                Timeline = [new SecondStatistics { Second = 1, SuccessCount = count - 1 },
                    new SecondStatistics { Second = 2, SuccessCount = 1 }]
            },
            CompletionTail = new CompletionTailStatistics { TotalCount = tail, SuccessCount = tail },
            Scenarios = [new ScenarioResult { Name = scenario, Weight = 4 }],
            MeasuredCalls = [new MeasuredCallResult
            {
                Name = call,
                Statistics = new ExecutionStatistics { TotalCount = calls, SuccessCount = calls }
            }]
        };
        var result = new SteppedLoadTestResult
        {
            StepCount = 2, WorkerCount = 4,
            Steps = [Step(1, 2, 10, 1, 7), Step(2, 4, 25, 3, 19)]
        };

        string html = HtmlReportGenerator.Generate(result);
        Assert.DoesNotContain(scenario, html);
        Assert.Contains("chip('Steps',count(data.stepCount))", html);
        using var json = IndependentSupport.ReadReportJson(html);
        Assert.Equal(2, json.RootElement.GetProperty("stepCount").GetInt32());
        var steps = json.RootElement.GetProperty("steps");
        Assert.Equal(2, steps.GetArrayLength());
        for (int i = 0; i < 2; ++i)
        {
            var actual = result.Steps[i];
            var item = steps[i];
            Assert.Equal(actual.WorkerCount, item.GetProperty("workers").GetInt32());
            Assert.Equal(5d, item.GetProperty("measurementSeconds").GetDouble());
            Assert.Equal(actual.OverallStatistics.TotalCount, item.GetProperty("overall").GetProperty("count").GetInt64());
            Assert.Equal(actual.OverallStatistics.Throughput.Mean, item.GetProperty("overall").GetProperty("meanRps").GetDouble());
            Assert.Equal(actual.CompletionTail.TotalCount, item.GetProperty("tail").GetProperty("count").GetInt64());
            Assert.Equal(scenario, item.GetProperty("scenarios")[0].GetProperty("name").GetString());
            Assert.Equal(4, item.GetProperty("scenarios")[0].GetProperty("weight").GetInt32());
            Assert.Equal(call, item.GetProperty("calls")[0].GetProperty("name").GetString());
            Assert.Equal(actual.MeasuredCalls[0].Statistics.TotalCount,
                item.GetProperty("calls")[0].GetProperty("stats").GetProperty("count").GetInt64());
            Assert.Equal(actual.OverallStatistics.TotalCount,
                item.GetProperty("timeline").EnumerateArray().Sum(p => p.GetProperty("count").GetInt64()));
        }
    }

    [Fact]
    public async Task Stepped_processing_progress_counts_every_record()
    {
        using var run = new TestRun();
        var scenario = new TestScenario<int>("progress", 1, _ => Task.CompletedTask);
        long second = Stopwatch.Frequency;
        void Add(long start, long elapsed)
        {
            var sample = new Measurement(scenario.Id, run.Start + start, elapsed);
            run.Collector.AddMeasurement(ref sample);
        }

        Add(0, 1);
        Add(second, 1);
        Add(2 * second, 1);
        Add(6 * second, 1);         // second step
        Add(9 * second, 2 * second); // completion tail of the second step
        run.Collector.Complete();
        long total = run.Collector.CompletedMeasurementCount;

        TextWriter previous = Console.Out;
        using var output = new StringWriter();
        LoadTestStepResult[] steps;
        Console.SetOut(output);
        try
        {
            var progress = new ConsoleStageProgress("Processing", total);
            steps = await MetricsProcessor.ProcessSteppedAsync([run.Collector], [scenario], run.Start,
                run.Start + 10 * second, 10, 2, 2, DateTimeOffset.UtcNow, CancellationToken.None, progress);
            await progress.CompleteAsync();
        }
        finally { Console.SetOut(previous); }

        Assert.Equal(5L, total);
        Assert.Equal([3L, 1L], steps.Select(step => step.OverallStatistics.TotalCount).ToArray());
        Assert.Equal([0L, 1L], steps.Select(step => step.CompletionTail.TotalCount).ToArray());
        Assert.Contains("[Processing ]", output.ToString());
        Assert.Contains($"{total:N0} / {total:N0} ({100.0:F2}%)", output.ToString());
    }

    [Fact]
    public void Empty_windows_and_full_second_timeline_buckets_are_preserved()
    {
        var result = new SteppedLoadTestResult
        {
            Steps = [new LoadTestStepResult
            {
                StepNumber = 1,
                MeasurementDuration = TimeSpan.FromSeconds(5),
                OverallStatistics = new ExecutionStatistics
                {
                    TotalCount = 8,
                    Timeline = Enumerable.Range(1, 5).Select(i => new SecondStatistics
                    {
                        Second = i, SuccessCount = i == 5 ? 8 : 0
                    }).ToArray()
                }
            }, new LoadTestStepResult { StepNumber = 2 }]
        };
        using var json = IndependentSupport.ReadReportJson(HtmlReportGenerator.Generate(result));
        var steps = json.RootElement.GetProperty("steps");
        var lastBucket = steps[0].GetProperty("timeline")[4];
        Assert.Equal(5d, lastBucket.GetProperty("to").GetDouble());
        Assert.Equal(8d, lastBucket.GetProperty("rps").GetDouble());
        Assert.Equal(JsonValueKind.Null, steps[1].GetProperty("overall").GetProperty("latency").GetProperty("p95Ns").ValueKind);
    }

    [Fact]
    public void Stepped_errors_keep_operation_kind_and_phase()
    {
        var error = new ErrorStatistics { ExceptionType = "TimeoutException", Count = 2 };
        var result = new SteppedLoadTestResult
        {
            Steps = [new LoadTestStepResult
            {
                Scenarios = [new ScenarioResult { Name = "same", Statistics = new ExecutionStatistics { Errors = [error] } }],
                MeasuredCalls = [new MeasuredCallResult { Name = "same", CompletionTail = new CompletionTailStatistics { Errors = [error] } }]
            }]
        };
        using var json = IndependentSupport.ReadReportJson(HtmlReportGenerator.Generate(result));
        var errors = json.RootElement.GetProperty("steps")[0].GetProperty("errors");
        Assert.Equal(2, errors.GetArrayLength());
        Assert.Equal("Scenario", errors[0].GetProperty("kind").GetString());
        Assert.Equal("Measurement", errors[0].GetProperty("phase").GetString());
        Assert.Equal("Measured call", errors[1].GetProperty("kind").GetString());
        Assert.Equal("Completion tail", errors[1].GetProperty("phase").GetString());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Stepped_report_failure_is_logged_only_when_enabled(bool enabled)
    {
        DirectoryInfo directory = Directory.CreateTempSubdirectory("lte-stepped-report-error-");
        GlobalState.CaptureState();
        try
        {
            GlobalState.SetPathToFolder(directory.FullName);
            var context = new LoadTestContext<int>([0], 0, 5,
                [new TestScenario<int>("error", 1, _ => Task.CompletedTask)],
                directory.FullName, false, enabled, default);
            context.SaveReportResult(new SteppedLoadTestResult
            {
                Steps = [new LoadTestStepResult { OverallStatistics = new ExecutionStatistics { FailureRate = double.NaN } }]
            });
            Assert.Empty(directory.GetFiles("*.html"));
            if (enabled) Assert.Single(directory.GetFiles("log_*.txt"));
            else Assert.Empty(directory.GetFiles("log_*.txt"));
        }
        finally
        {
            GlobalState.ReleaseState();
            directory.Delete(recursive: true);
        }
    }
}
