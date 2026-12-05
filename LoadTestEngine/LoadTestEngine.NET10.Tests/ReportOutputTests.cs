using LoadTestEngine.Results;
using System.Globalization;

namespace LoadTestEngine.Tests;

public class ReportOutputTests
{
    // The only end-to-end run of the single-handler overload; it numbers workers 0..n-1.
    [Fact]
    public async Task Single_handler_overload_runs_without_writing_a_disabled_report()
    {
        DirectoryInfo directory = IndependentSupport.Temp("no-report");
        var received = new int[2];
        TextWriter console = Console.Out;
        using var output = new StringWriter();
        Console.SetOut(output);
        try
        {
            LoadTestResult result = await LoadTestRunner.RunLoadAsync(2, 0, 1, worker =>
            {
                Interlocked.Increment(ref received[worker]);
                return Task.Delay(5);
            }, workingDirectory: directory.FullName, consoleOutput: false, generateHtmlReport: false);
            Console.SetOut(console);

            Assert.Empty(output.ToString());
            Assert.All(received, count => Assert.True(count > 0));
            Assert.Equal(2, result.WorkerCount);
            Assert.Equal("Test Scenario", Assert.Single(result.Scenarios).Name);
            Assert.Equal(received.Sum(), IndependentSupport.Accounted(result.OverallStatistics, result.CompletionTail));
            Assert.Equal(0L, result.OverallStatistics.FailedCount + result.CompletionTail.FailedCount);
            Assert.Empty(directory.GetFiles("*.html"));
            IndependentSupport.AssertNoMeasurementFiles(directory.FullName);
        }
        finally
        {
            Console.SetOut(console);
            directory.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Disabled_report_writes_no_file(bool stepped)
    {
        DirectoryInfo directory = Directory.CreateTempSubdirectory("lte-report-disabled-");
        GlobalState.CaptureState();
        try
        {
            GlobalState.SetPathToFolder(directory.FullName);
            var context = new LoadTestContext<int>([0], 0, 10,
                [new TestScenario<int>("disabled", 1, _ => Task.CompletedTask)],
                directory.FullName, false, false, default);

            if (stepped)
                context.SaveReportResult(new SteppedLoadTestResult());
            else
                context.SaveReportResult(new LoadTestResult());

            Assert.Empty(directory.GetFiles());
        }
        finally
        {
            GlobalState.ReleaseState();
            directory.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData("th-TH", false)]
    [InlineData("ar-SA", false)]
    [InlineData("fa-IR", false)]
    [InlineData("fa-IR", true)]
    public void Report_filename_uses_invariant_utc_date(string cultureName, bool stepped)
    {
        DirectoryInfo directory = Directory.CreateTempSubdirectory("lte-report-culture-");
        CultureInfo previousCulture = CultureInfo.CurrentCulture;
        GlobalState.CaptureState();
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
            GlobalState.SetPathToFolder(directory.FullName);
            var context = new LoadTestContext<int>([0], 0, 10,
                [new TestScenario<int>("culture", 1, _ => Task.CompletedTask)],
                directory.FullName, false, true, default);

            DateTime before = DateTime.UtcNow;
            if (stepped)
                context.SaveReportResult(new SteppedLoadTestResult());
            else
                context.SaveReportResult(new LoadTestResult());
            DateTime after = DateTime.UtcNow;

            string name = Assert.Single(directory.GetFiles("*.html")).Name;
            Assert.True(DateTime.TryParseExact(name,
                "'loadtest_report_'yyyy-MM-dd_HH-mm-ss'_UTC.html'",
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                out DateTime timestamp), $"Unexpected report filename: {name}");
            // The filename has second precision, so allow truncation of the fractional second.
            Assert.InRange(timestamp, before.AddSeconds(-1), after);
        }
        finally
        {
            CultureInfo.CurrentCulture = previousCulture;
            GlobalState.ReleaseState();
            directory.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Report_generation_failure_is_isolated_and_logged_only_when_enabled(bool generateHtmlReport)
    {
        DirectoryInfo directory = Directory.CreateTempSubdirectory("lte-report-error-");
        GlobalState.CaptureState();
        try
        {
            GlobalState.SetPathToFolder(directory.FullName);
            var context = new LoadTestContext<int>([0], 0, 1,
                [new TestScenario<int>("report-error", 1, _ => Task.CompletedTask)],
                directory.FullName, false, generateHtmlReport, default);

            // JSON serialization rejects non-finite numbers. This injects a
            // deterministic report generation failure without running a workload.
            var result = new LoadTestResult
            {
                OverallStatistics = new ExecutionStatistics { FailureRate = double.NaN }
            };

            context.SaveReportResult(result);

            Assert.Empty(directory.GetFiles("*.html"));
            if (generateHtmlReport)
                Assert.Single(directory.GetFiles("log_*.txt"));
            else
                Assert.Empty(directory.GetFiles("log_*.txt"));
        }
        finally
        {
            GlobalState.ReleaseState();
            directory.Delete(recursive: true);
        }
    }
}
