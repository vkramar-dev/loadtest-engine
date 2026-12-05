using System.Data;

namespace LoadTestEngine.Tests;

public class ApiValidationTests
{
    [Fact]
    public async Task Null_context_array_is_rejected_and_releases_the_run_lock()
    {
        await IndependentSupport.RejectAndRelease<ArgumentNullException>(() =>
            LoadTestRunner.RunLoadAsync<int>(null, 0, 1, [Scenario()], consoleOutput: false, generateHtmlReport: false));
    }

    [Fact]
    public async Task Empty_context_array_is_rejected_and_releases_the_run_lock()
    {
        await IndependentSupport.RejectAndRelease<ArgumentOutOfRangeException>(() =>
            LoadTestRunner.RunLoadAsync(Array.Empty<int>(), 0, 1, [Scenario()], consoleOutput: false, generateHtmlReport: false));
    }

    [Fact]
    public async Task Worker_count_above_three_million_is_rejected()
    {
        var dir = IndependentSupport.Temp("workers");
        try
        {
            await IndependentSupport.RejectAndRelease<ArgumentOutOfRangeException>(() =>
                LoadTestRunner.RunLoadAsync(new int[3_000_001], 0, 1, [Scenario()],
                    dir.FullName, consoleOutput: false, generateHtmlReport: false));
        }
        finally { dir.Delete(true); }
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(3_601)]
    public async Task Warmup_outside_zero_to_one_hour_is_rejected(int warmup)
    {
        await IndependentSupport.RejectAndRelease<ArgumentOutOfRangeException>(() =>
            LoadTestRunner.RunLoadAsync([0], warmup, 1, [Scenario()], consoleOutput: false, generateHtmlReport: false));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(86_401)]
    public async Task Duration_outside_one_second_to_one_day_is_rejected(int duration)
    {
        await IndependentSupport.RejectAndRelease<ArgumentOutOfRangeException>(() =>
            LoadTestRunner.RunLoadAsync([0], 0, duration, [Scenario()], consoleOutput: false, generateHtmlReport: false));
    }

    [Fact]
    public async Task Null_scenario_array_is_rejected()
    {
        await IndependentSupport.RejectAndRelease<ArgumentNullException>(() =>
            LoadTestRunner.RunLoadAsync<int>([0], 0, 1, null, consoleOutput: false, generateHtmlReport: false));
    }

    [Fact]
    public async Task Empty_scenario_array_is_rejected()
    {
        await IndependentSupport.RejectAndRelease<ArgumentException>(() =>
            LoadTestRunner.RunLoadAsync([0], 0, 1, Array.Empty<TestScenario<int>>(),
                consoleOutput: false, generateHtmlReport: false));
    }

    [Fact]
    public async Task Null_scenario_element_is_rejected()
    {
        await IndependentSupport.RejectAndRelease<ArgumentNullException>(() =>
            LoadTestRunner.RunLoadAsync([0], 0, 1, new TestScenario<int>[] { null },
                consoleOutput: false, generateHtmlReport: false));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task More_than_100_scenarios_is_rejected_without_storage_side_effects(
        bool stepped, bool existingDirectory)
    {
        TestScenario<int>[] scenarios = Enumerable.Range(0, 101)
            .Select(i => new TestScenario<int>("s" + i, 1, _ => Task.CompletedTask))
            .ToArray();
        var dir = IndependentSupport.Temp("scenario-count");
        string workingDirectory = Path.Combine(dir.FullName, "work");
        try
        {
            if (existingDirectory)
                Directory.CreateDirectory(workingDirectory);

            Task Run() => stepped
                ? (Task)LoadTestRunner.RunSteppedLoadAsync([0, 1], 0, 10, 2, scenarios,
                    workingDirectory, consoleOutput: false, generateHtmlReport: false)
                : LoadTestRunner.RunLoadAsync([0, 1], 0, 10, scenarios,
                    workingDirectory, consoleOutput: false, generateHtmlReport: false);

            var error = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(Run);
            Assert.Equal("scenarios", error.ParamName);
            Assert.Equal(existingDirectory, Directory.Exists(workingDirectory));
            if (existingDirectory)
                Assert.Empty(Directory.EnumerateFileSystemEntries(workingDirectory));

            GlobalState.CaptureState();
            GlobalState.ReleaseState();
        }
        catch
        {
            IndependentSupport.ReleaseIfStuck();
            throw;
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public async Task Duplicate_scenario_names_are_rejected()
    {
        TestScenario<int>[] scenarios =
        [
            new("Same", 1, _ => Task.CompletedTask),
            new("Same", 2, _ => Task.CompletedTask)
        ];
        await IndependentSupport.RejectAndRelease<DuplicateNameException>(() =>
            LoadTestRunner.RunLoadAsync([0], 0, 1, scenarios, consoleOutput: false, generateHtmlReport: false));
    }

    [Fact]
    public async Task Scenario_names_are_case_sensitive()
    {
        var dir = IndependentSupport.Temp("case");
        try
        {
            TestScenario<int>[] scenarios =
            [
                new("Alpha", 1, _ => Task.CompletedTask),
                new("alpha", 1, _ => Task.CompletedTask)
            ];
            var result = await LoadTestRunner.RunLoadAsync([0], 0, 1, scenarios,
                dir.FullName, consoleOutput: false, generateHtmlReport: false);
            Assert.Equal(2, result.Scenarios.Count);
            Assert.True(IndependentSupport.Accounted(result.OverallStatistics, result.CompletionTail) > 0);
        }
        finally { dir.Delete(true); }
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Blank_working_directory_is_rejected(string directory)
    {
        await IndependentSupport.RejectAndRelease<ArgumentException>(() =>
            LoadTestRunner.RunLoadAsync([0], 0, 1, [Scenario()], directory, consoleOutput: false, generateHtmlReport: false));
    }

    [Fact]
    public async Task Simple_overload_rejects_a_non_positive_worker_count()
    {
        await IndependentSupport.RejectAndRelease<ArgumentOutOfRangeException>(() =>
            LoadTestRunner.RunLoadAsync(0, 0, 1, _ => Task.CompletedTask, consoleOutput: false, generateHtmlReport: false));
        await IndependentSupport.RejectAndRelease<ArgumentOutOfRangeException>(() =>
            LoadTestRunner.RunLoadAsync(-3, 0, 1, _ => Task.CompletedTask, consoleOutput: false, generateHtmlReport: false));
    }

    [Fact]
    public async Task Simple_overload_rejects_a_null_handler_without_sticking_the_lock()
    {
        await IndependentSupport.RejectAndRelease<ArgumentNullException>(() =>
            LoadTestRunner.RunLoadAsync(1, 0, 1, null, consoleOutput: false, generateHtmlReport: false));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-4)]
    [InlineData(101)]
    public void Scenario_weight_outside_1_to_100_is_rejected(int weight)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new TestScenario<int>("w", weight, _ => Task.CompletedTask));
    }

    [Fact]
    public void Scenario_name_limits_are_enforced_at_construction()
    {
        Assert.Throws<ArgumentNullException>(() => new TestScenario<int>(null, 1, _ => Task.CompletedTask));
        Assert.Throws<ArgumentException>(() => new TestScenario<int>("", 1, _ => Task.CompletedTask));
        Assert.Throws<ArgumentNullException>(() => new TestScenario<int>("ok", 1, null));

        var tooLong = Assert.Throws<ArgumentOutOfRangeException>(() =>
            new TestScenario<int>(new string('n', 101), 1, _ => Task.CompletedTask));
        Assert.Equal("name", tooLong.ParamName);

        var accepted = new TestScenario<int>(new string('n', 100), 1, _ => Task.CompletedTask);
        Assert.Equal(100, accepted.Name.Length);
    }

    [Theory]
    [InlineData(1, 10, 4)]
    [InlineData(21, 10, 4)]
    [InlineData(3, 10, 2)]
    public async Task Stepped_configuration_rejects_invalid_step_counts(int steps, int duration, int workers)
    {
        int[] contexts = Enumerable.Range(0, workers).ToArray();
        await IndependentSupport.RejectAndRelease<ArgumentOutOfRangeException>(() =>
            LoadTestRunner.RunSteppedLoadAsync(contexts, 0, duration, steps, [Scenario()],
                consoleOutput: false, generateHtmlReport: false));
    }

    [Fact]
    public async Task Stepped_configuration_rejects_a_step_shorter_than_five_seconds()
    {
        await IndependentSupport.RejectAndRelease<ArgumentException>(() =>
            LoadTestRunner.RunSteppedLoadAsync([0, 1], 0, 9, 2, [Scenario()],
                consoleOutput: false, generateHtmlReport: false));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Already_cancelled_token_does_not_stick_the_run_lock(bool stepped)
    {
        var dir = IndependentSupport.Temp("precancel");
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        try
        {
            Task Run() => stepped
                ? (Task)LoadTestRunner.RunSteppedLoadAsync([0, 1], 0, 10, 2, [Scenario()],
                    dir.FullName, consoleOutput: false, generateHtmlReport: false, cancellationToken: cts.Token)
                : LoadTestRunner.RunLoadAsync([0], 0, 1, [Scenario()],
                    dir.FullName, consoleOutput: false, generateHtmlReport: false, cancellationToken: cts.Token);

            Exception error = await Record.ExceptionAsync(Run);
            Assert.IsAssignableFrom<OperationCanceledException>(error);
            Assert.Empty(dir.EnumerateFiles("log_*.txt"));
            GlobalState.CaptureState();
            GlobalState.ReleaseState();
            IndependentSupport.AssertNoMeasurementFiles(dir.FullName);
        }
        catch
        {
            IndependentSupport.ReleaseIfStuck();
            throw;
        }
        finally { dir.Delete(true); }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Invalid_arguments_are_rejected_before_capturing_global_state(bool stepped)
    {
        var dir = IndependentSupport.Temp("validation-order");
        string workingDirectory = Path.Combine(dir.FullName, "work");
        try
        {
            GlobalState.CaptureState();
            try
            {
                Task Run(int duration) => stepped
                    ? (Task)LoadTestRunner.RunSteppedLoadAsync([0, 1], 0, duration, 2, [Scenario()],
                        workingDirectory, consoleOutput: false, generateHtmlReport: false)
                    : LoadTestRunner.RunLoadAsync([0, 1], 0, duration, [Scenario()],
                        workingDirectory, consoleOutput: false, generateHtmlReport: false);

                var error = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => Run(0));
                Assert.Equal("durationInSeconds", error.ParamName);
                await Assert.ThrowsAsync<InvalidOperationException>(() => Run(10));
                Assert.False(Directory.Exists(workingDirectory));
            }
            finally { GlobalState.ReleaseState(); }
        }
        finally { dir.Delete(true); }
    }

    private static TestScenario<int> Scenario() => new("valid", 1, _ => Task.CompletedTask);
}
