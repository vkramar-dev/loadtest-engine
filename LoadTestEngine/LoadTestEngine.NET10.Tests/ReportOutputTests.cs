using LoadTestEngine.Results;
using System.Globalization;

namespace LoadTestEngine.Tests;

public class ReportOutputTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Runner_can_disable_html_report(bool useSimpleOverload)
    {
        DirectoryInfo directory = Directory.CreateTempSubdirectory("lte-no-report-");
        try
        {
            TestHandler<int> handler = _ => Task.Delay(5);
            LoadTestResult result = useSimpleOverload
                ? await LoadTestRunner.RunLoadAsync(1, 0, 1, handler,
                    workingDirectory: directory.FullName, consoleOutput: false,
                    generateHtmlReport: false)
                : await LoadTestRunner.RunLoadAsync(new[] { 0 }, 0, 1,
                    [new TestScenario<int>("no-report", 1, handler)],
                    workingDirectory: directory.FullName, consoleOutput: false,
                    generateHtmlReport: false);

            Assert.True(result.OverallStatistics.TotalCount + result.CompletionTail.TotalCount > 0);
            Assert.Equal(0L, result.OverallStatistics.FailedCount + result.CompletionTail.FailedCount);
            Assert.Empty(directory.GetFiles("*.html"));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData("th-TH", false)]
    [InlineData("th-TH", true)]
    [InlineData("ar-SA", false)]
    [InlineData("ar-SA", true)]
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
