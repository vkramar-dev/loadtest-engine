using LoadTestEngine.Utilities;

namespace LoadTestEngine.Tests;

// A scenario execution as a worker performs it, without the runner and without timing windows.
public class ScenarioExecutionTests
{
    [Fact]
    public async Task Scenario_latency_is_measured_around_the_handler()
    {
        using var run = new TestRun();
        long inner = 0;
        var scenario = new TestScenario<int>("timed", 1, async _ =>
        {
            long started = Stopwatch.GetTimestamp();
            await Task.Delay(2);
            inner = Stopwatch.GetTimestamp() - started;
        });

        long before = Stopwatch.GetTimestamp();
        await scenario.ExecuteMeasuredAsync(0, run.Collector, long.MaxValue);
        long outer = Stopwatch.GetTimestamp() - before;

        var result = await run.ReadAsync(scenario);
        Assert.Equal(1L, result.Overall.SuccessCount);
        double recorded = result.Overall.Latency.MeanNanoseconds.Value;
        Assert.InRange(recorded, inner * 1e9 / Stopwatch.Frequency, outer * 1e9 / Stopwatch.Frequency);
    }

    [Fact]
    public async Task Same_call_name_combines_success_and_failure_across_two_scenarios()
    {
        using var run = new TestRun();
        const string call = "shared-call";
        var successful = new TestScenario<int>("successful", 1,
            async _ => await MeasuredCall.RunAsync(call, () => Task.CompletedTask));
        var failing = new TestScenario<int>("failing", 1,
            async _ => await MeasuredCall.RunAsync(call, () => throw new ApplicationException()));

        await successful.ExecuteMeasuredAsync(0, run.Collector, long.MaxValue);
        await failing.ExecuteMeasuredAsync(0, run.Collector, long.MaxValue);
        var result = await run.ReadAsync(successful, failing);
        var stats = Assert.Single(result.MeasuredCalls, c => c.Name == call).Statistics;
        Assert.Equal(2L, stats.TotalCount);
        Assert.Equal(1L, stats.FailedCount);
        Assert.Equal(1L, stats.SuccessCount);
        Assert.Equal(2L, result.Overall.TotalCount);
        Assert.Equal(1L, result.Overall.SuccessCount);
        Assert.Equal(1L, result.Overall.FailedCount);
        Assert.Equal(50d, result.Overall.FailureRate);
        Assert.Equal(typeof(ApplicationException).FullName, Assert.Single(result.Overall.Errors).ExceptionType);
        Assert.Equal(1L, Assert.Single(result.Scenarios, s => s.Name == successful.Name).Statistics.SuccessCount);
        Assert.Equal(1L, Assert.Single(result.Scenarios, s => s.Name == failing.Name).Statistics.FailedCount);
    }

    [Fact]
    public async Task Scenario_can_handle_call_exception_and_finish_successfully()
    {
        using var run = new TestRun();
        var scenario = new TestScenario<int>("recovered", 1, async _ =>
        {
            try
            {
                await MeasuredCall.RunAsync("recoverable", () => throw new ApplicationException());
            }
            catch (ApplicationException) { }
        });

        await scenario.ExecuteMeasuredAsync(0, run.Collector, long.MaxValue);
        var result = await run.ReadAsync(scenario);
        Assert.Equal(1L, result.Overall.SuccessCount);
        Assert.Empty(result.Overall.Errors);
        Assert.Equal(1L, Assert.Single(result.MeasuredCalls, c => c.Name == "recoverable").Statistics.FailedCount);
    }

    [Fact]
    public async Task Exception_types_with_the_same_simple_name_stay_distinct()
    {
        using var run = new TestRun();
        int n = 0;
        // Throws synchronously, before a Task is returned.
        var scenario = new TestScenario<int>("mixed", 1, _ => (++n % 3) switch
        {
            0 => throw new LtfProbeA.SharedNameException(),
            1 => throw new LtfProbeB.SharedNameException(),
            _ => Task.CompletedTask
        });

        for (int i = 0; i < 6; ++i)
            await scenario.ExecuteMeasuredAsync(0, run.Collector, long.MaxValue);

        var result = await run.ReadAsync(scenario);
        Assert.Equal(2L, result.Overall.SuccessCount);
        Assert.Equal(
            [(typeof(LtfProbeA.SharedNameException).FullName, 2L), (typeof(LtfProbeB.SharedNameException).FullName, 2L)],
            result.Overall.Errors.Select(e => (e.ExceptionType, e.Count)).OrderBy(e => e.ExceptionType).ToArray());
    }

    [Fact]
    public async Task Measured_calls_follow_the_scenario_across_await_task_run_and_new_threads()
    {
        using var run = new TestRun();
        var scenario = new TestScenario<int>("flow", 1, async _ =>
        {
            await Task.Yield();
            await MeasuredCall.RunAsync("after-yield", () => Task.CompletedTask);
            await Task.Delay(1).ConfigureAwait(false);
            await MeasuredCall.RunAsync("after-configure-await", () => Task.CompletedTask);
            await Task.Run(async () => await MeasuredCall.RunAsync("inside-task-run", () => Task.CompletedTask));
            var thread = new Thread(() =>
                MeasuredCall.RunAsync("on-new-thread", () => Task.CompletedTask).AsTask().GetAwaiter().GetResult());
            thread.Start();
            thread.Join();
        });

        await scenario.ExecuteMeasuredAsync(0, run.Collector, long.MaxValue);
        await scenario.ExecuteMeasuredAsync(0, run.Collector, long.MaxValue);

        var result = await run.ReadAsync(scenario);
        Assert.Equal(2L, result.Overall.SuccessCount);
        Assert.Equal(["after-configure-await", "after-yield", "inside-task-run", "on-new-thread"],
            result.MeasuredCalls.Select(c => c.Name).Order().ToArray());
        Assert.All(result.MeasuredCalls, c => Assert.Equal(2L, c.Statistics.SuccessCount));
    }
}
