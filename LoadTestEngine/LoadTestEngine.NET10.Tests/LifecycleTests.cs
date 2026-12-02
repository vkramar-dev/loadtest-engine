namespace LoadTestEngine.Tests;

public class LifecycleTests
{
    public enum CancelAt { BeforeStart, WarmUp, Measurement }

    [Theory(Timeout = 20_000)]
    [InlineData(false, CancelAt.BeforeStart)]
    [InlineData(false, CancelAt.WarmUp)]
    [InlineData(false, CancelAt.Measurement)]
    [InlineData(true, CancelAt.BeforeStart)]
    [InlineData(true, CancelAt.WarmUp)]
    [InlineData(true, CancelAt.Measurement)] // the second worker is still waiting for its step
    public async Task Cancellation_releases_the_engine_without_diagnostic_logs(bool stepped, CancelAt cancelAt)
    {
        DirectoryInfo directory = IndependentSupport.Temp("cancel");
        using var cts = new CancellationTokenSource();
        if (cancelAt == CancelAt.BeforeStart)
            cts.Cancel();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var scenario = new TestScenario<int>("cancel", 1, _ =>
        {
            started.TrySetResult();
            return Task.Delay(10);
        });
        int warmup = cancelAt == CancelAt.WarmUp ? 10 : 0;
        Task running = stepped
            ? LoadTestRunner.RunSteppedLoadAsync([0, 1], warmup, 10, 2, [scenario],
                directory.FullName, consoleOutput: false, generateHtmlReport: false, cancellationToken: cts.Token)
            : LoadTestRunner.RunLoadAsync([0, 1], warmup, 10, [scenario],
                directory.FullName, consoleOutput: false, generateHtmlReport: false, cancellationToken: cts.Token);
        try
        {
            if (cancelAt != CancelAt.BeforeStart)
            {
                await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
                cts.Cancel();
            }

            Assert.IsAssignableFrom<OperationCanceledException>(await Record.ExceptionAsync(() => running));
            Assert.Empty(directory.EnumerateFiles("log_*.txt"));
            IndependentSupport.AssertNoMeasurementFiles(directory.FullName);
            IndependentSupport.AssertRunLockIsFree();
        }
        finally
        {
            cts.Cancel();
            await Record.ExceptionAsync(() => running);
            directory.Delete(true);
        }
    }

    [Fact]
    public void Run_lock_and_scenario_ids_are_shared_between_context_types()
    {
        var first = new TestScenario<int>("int", 1, _ => Task.CompletedTask);
        var second = new TestScenario<string>("string", 1, _ => Task.CompletedTask);
        Assert.NotEqual(first.Id, second.Id);

        GlobalState.CaptureState();
        try
        {
            Assert.Throws<InvalidOperationException>(() => GlobalState.CaptureState());
        }
        finally
        {
            GlobalState.ReleaseState();
        }
    }

    [Fact]
    public async Task Null_working_directory_uses_local_application_data()
    {
        string expected = Path.GetFullPath(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "loadtest_engine"));
        string actual = null;

        await IndependentSupport.StartSessionAsync(null, _ => actual = GlobalState.PathToFolder);

        Assert.Equal(expected, actual);
    }

    [Fact]
    public async Task Relative_working_directory_is_resolved_once_at_startup()
    {
        string previous = Directory.GetCurrentDirectory();
        string root = IndependentSupport.Temp("cwd").FullName;
        string other = Directory.CreateDirectory(Path.Combine(root, "other")).FullName;
        string expected = Path.Combine(root, "relative-run");
        try
        {
            Directory.SetCurrentDirectory(root);
            await IndependentSupport.StartSessionAsync("relative-run", context =>
            {
                Assert.Equal(expected, GlobalState.PathToFolder);

                // A later current-directory change must not move measurement files.
                Directory.SetCurrentDirectory(other);
                var sample = new Measurements.Measurement(1, 0, 0);
                context.Collectors[0].AddMeasurement(ref sample);
                context.Collectors[0].Complete();
                Assert.Equal(Path.Combine(expected, "load_test_0_0.bin"),
                    Assert.Single(context.Collectors[0].GetCompletedSegmentFiles()));
                Assert.True(File.Exists(Path.Combine(expected, "load_test_0_0.bin")));
            });

            Assert.False(Directory.Exists(Path.Combine(other, "relative-run")));
            IndependentSupport.AssertNoMeasurementFiles(expected);
        }
        finally
        {
            Directory.SetCurrentDirectory(previous);
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public async Task Startup_removes_measurement_files_left_by_an_interrupted_session()
    {
        DirectoryInfo directory = IndependentSupport.Temp("stale");
        try
        {
            string stale = Path.Combine(directory.FullName, "load_test_3_7.bin");
            string unrelated = Path.Combine(directory.FullName, "load_test.bin");
            File.WriteAllBytes(stale, new byte[24]);
            File.WriteAllBytes(unrelated, new byte[24]);
            bool staleSeen = true;

            await IndependentSupport.StartSessionAsync(directory.FullName, _ => staleSeen = File.Exists(stale));

            Assert.False(staleSeen);
            Assert.True(File.Exists(unrelated));
        }
        finally { directory.Delete(true); }
    }
}
