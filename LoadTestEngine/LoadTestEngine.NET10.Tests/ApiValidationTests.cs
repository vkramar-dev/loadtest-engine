using System.Data;

namespace LoadTestEngine.Tests;

public class ApiValidationTests
{
    // One case per documented limit. Rejection must happen before the run lock is
    // taken and before the working directory is created.
    [Theory]
    [InlineData("contexts null", typeof(ArgumentNullException), "workerContexts")]
    [InlineData("contexts empty", typeof(ArgumentOutOfRangeException), "workerContexts")]
    [InlineData("contexts above 3,000,000", typeof(ArgumentOutOfRangeException), "workerContexts")]
    [InlineData("worker count 0", typeof(ArgumentOutOfRangeException), "workerCount")]
    [InlineData("worker count above 3,000,000", typeof(ArgumentOutOfRangeException), "workerCount")]
    [InlineData("handler null", typeof(ArgumentNullException), null)]
    [InlineData("warm-up -1", typeof(ArgumentOutOfRangeException), "warmupInSeconds")]
    [InlineData("warm-up 3601", typeof(ArgumentOutOfRangeException), "warmupInSeconds")]
    [InlineData("duration 0", typeof(ArgumentOutOfRangeException), "durationInSeconds")]
    [InlineData("duration 86401", typeof(ArgumentOutOfRangeException), "durationInSeconds")]
    [InlineData("scenarios null", typeof(ArgumentNullException), "scenarios")]
    [InlineData("scenarios empty", typeof(ArgumentException), "scenarios")]
    [InlineData("scenarios above 100", typeof(ArgumentOutOfRangeException), "scenarios")]
    [InlineData("scenario entry null", typeof(ArgumentNullException), "scenarios")]
    [InlineData("duplicate scenario names", typeof(DuplicateNameException), null)]
    [InlineData("working directory empty", typeof(ArgumentException), "workingDirectory")]
    [InlineData("working directory whitespace", typeof(ArgumentException), "workingDirectory")]
    [InlineData("step count 1", typeof(ArgumentOutOfRangeException), "stepCount")]
    [InlineData("step count 21", typeof(ArgumentOutOfRangeException), "stepCount")]
    [InlineData("step count above worker count", typeof(ArgumentOutOfRangeException), "stepCount")]
    [InlineData("step shorter than 5 s", typeof(ArgumentException), "durationInSeconds")]
    public async Task Invalid_arguments_are_rejected_without_side_effects(string argument, Type expected, string paramName)
    {
        DirectoryInfo directory = IndependentSupport.Temp("validation");
        string work = Path.Combine(directory.FullName, "work");
        try
        {
            Exception error = await Record.ExceptionAsync(() => Run(argument, work));

            Assert.IsType(expected, error);
            if (paramName != null)
                Assert.Equal(paramName, ((ArgumentException)error).ParamName);
            Assert.False(Directory.Exists(work));
            IndependentSupport.AssertRunLockIsFree();
        }
        finally { directory.Delete(true); }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Invalid_arguments_are_rejected_before_capturing_global_state(bool stepped)
    {
        DirectoryInfo directory = IndependentSupport.Temp("validation-order");
        string workingDirectory = Path.Combine(directory.FullName, "work");
        // Startup would delete both files; a rejected call must not get that far.
        Directory.CreateDirectory(workingDirectory);
        string leftover = Path.Combine(workingDirectory, "load_test_0_0.bin");
        string expiredLog = Path.Combine(workingDirectory, $"log_20200101_000000_0000000_{Guid.NewGuid():N}.txt");
        File.WriteAllText(leftover, "");
        File.WriteAllText(expiredLog, "");
        File.SetLastWriteTimeUtc(expiredLog, DateTime.UtcNow.AddDays(-60));
        try
        {
            // Simulates a session that is already running.
            GlobalState.CaptureState();
            try
            {
                Task Run(int duration) => stepped
                    ? LoadTestRunner.RunSteppedLoadAsync([0, 1], 0, duration, 2, [Scenario()],
                        workingDirectory, consoleOutput: false, generateHtmlReport: false)
                    : LoadTestRunner.RunLoadAsync([0, 1], 0, duration, [Scenario()],
                        workingDirectory, consoleOutput: false, generateHtmlReport: false);

                var error = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => Run(0));
                Assert.Equal("durationInSeconds", error.ParamName);
                await Assert.ThrowsAsync<InvalidOperationException>(() => Run(10));
                // The rejected run must not release the lock owned by the running session.
                Assert.Throws<InvalidOperationException>(() => GlobalState.CaptureState());
                Assert.Equal([leftover, expiredLog],
                    Directory.GetFiles(workingDirectory).Order(StringComparer.Ordinal).ToArray());
            }
            finally { GlobalState.ReleaseState(); }
        }
        finally { directory.Delete(true); }
    }

    [Fact]
    public void Scenario_names_are_unique_case_sensitively()
    {
        LoadTestContext<int>.ValidateParams([0], 0, 1,
            [new("Alpha", 1, _ => Task.CompletedTask), new("alpha", 1, _ => Task.CompletedTask)], null, null);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(101)]
    public void Scenario_weight_outside_1_to_100_is_rejected(int weight)
    {
        var error = Assert.Throws<ArgumentOutOfRangeException>(() =>
            new TestScenario<int>("w", weight, _ => Task.CompletedTask));
        Assert.Equal("weight", error.ParamName);
        Assert.Equal(100, new TestScenario<int>("w", 100, _ => Task.CompletedTask).Weight);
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

    private static Task Run(string argument, string work)
    {
        TestScenario<int>[] one = [Scenario()];
        return argument switch
        {
            "contexts null" => Constant(null, 0, 1, one, work),
            "contexts empty" => Constant([], 0, 1, one, work),
            "contexts above 3,000,000" => Constant(new int[3_000_001], 0, 1, one, work),
            "worker count 0" => LoadTestRunner.RunLoadAsync(0, 0, 1, _ => Task.CompletedTask, work, false, false),
            "worker count above 3,000,000" => LoadTestRunner.RunLoadAsync(3_000_001, 0, 1, _ => Task.CompletedTask, work, false, false),
            "handler null" => LoadTestRunner.RunLoadAsync(1, 0, 1, null, work, false, false),
            "warm-up -1" => Constant([0], -1, 1, one, work),
            "warm-up 3601" => Constant([0], 3_601, 1, one, work),
            "duration 0" => Constant([0], 0, 0, one, work),
            "duration 86401" => Constant([0], 0, 86_401, one, work),
            "scenarios null" => Constant([0], 0, 1, null, work),
            "scenarios empty" => Constant([0], 0, 1, [], work),
            "scenarios above 100" => Constant([0], 0, 1, Enumerable.Range(0, 101)
                .Select(i => new TestScenario<int>("s" + i, 1, _ => Task.CompletedTask)).ToArray(), work),
            "scenario entry null" => Constant([0], 0, 1, [null], work),
            "duplicate scenario names" => Constant([0], 0, 1,
                [new("Same", 1, _ => Task.CompletedTask), new("Same", 2, _ => Task.CompletedTask)], work),
            "working directory empty" => Constant([0], 0, 1, one, ""),
            "working directory whitespace" => Constant([0], 0, 1, one, "   "),
            "step count 1" => Stepped(4, 10, 1, work),
            "step count 21" => Stepped(21, 200, 21, work),
            "step count above worker count" => Stepped(2, 15, 3, work),
            "step shorter than 5 s" => Stepped(2, 9, 2, work),
            _ => throw new ArgumentOutOfRangeException(nameof(argument))
        };

        static Task Constant(int[] contexts, int warmup, int duration, TestScenario<int>[] scenarios, string directory) =>
            LoadTestRunner.RunLoadAsync(contexts, warmup, duration, scenarios, directory, false, false);

        static Task Stepped(int workers, int duration, int steps, string directory) =>
            LoadTestRunner.RunSteppedLoadAsync(Enumerable.Range(0, workers).ToArray(), 0, duration, steps,
                [Scenario()], directory, false, false);
    }

    private static TestScenario<int> Scenario() => new("valid", 1, _ => Task.CompletedTask);
}
