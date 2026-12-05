using System.Globalization;
using LoadTestEngine.Utilities;

namespace LoadTestEngine.Tests;

public class DiagnosticLogRetentionTests
{
    [Fact]
    public async Task Runner_deletes_only_expired_diagnostic_logs_at_startup()
    {
        DirectoryInfo directory = Directory.CreateTempSubdirectory("lte-log-retention-");
        try
        {
            DateTime now = DateTime.UtcNow;
            string expired = CreateLog(directory.FullName, now.AddDays(-31));
            string recent = CreateLog(directory.FullName, now.AddDays(-29));
            string unrelated = Path.Combine(directory.FullName, "log_custom.txt");
            string report = Path.Combine(directory.FullName, "report.html");
            string invalidName = Path.Combine(directory.FullName,
                "log_20260101_120000_0000000_" + new string('z', 32) + ".txt");
            foreach (string path in new[] { unrelated, report, invalidName })
            {
                File.WriteAllText(path, "Keep this file.");
                File.SetLastWriteTimeUtc(path, now.AddDays(-60));
            }

            DirectoryInfo nested = directory.CreateSubdirectory("nested");
            string nestedLog = CreateLog(nested.FullName, now.AddDays(-60));
            bool expiredLogSeen = false;

            var result = await LoadTestRunner.RunLoadAsync(1, 0, 1, _ =>
            {
                expiredLogSeen |= File.Exists(expired);
                return Task.Delay(10);
            }, workingDirectory: directory.FullName, consoleOutput: false,
                generateHtmlReport: false);

            Assert.True(result.OverallStatistics.TotalCount + result.CompletionTail.TotalCount > 0);
            Assert.False(expiredLogSeen);
            Assert.False(File.Exists(expired));
            Assert.True(File.Exists(recent));
            Assert.True(File.Exists(unrelated));
            Assert.True(File.Exists(report));
            Assert.True(File.Exists(invalidName));
            Assert.True(File.Exists(nestedLog));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task Runner_deletes_expired_logs_from_fallback_directory_at_startup()
    {
        DirectoryInfo directory = Directory.CreateTempSubdirectory("lte-log-fallback-");
        string expired = null;
        string recent = null;
        try
        {
            string fallbackDirectory = DiagnosticLogger.DefaultDirectory;
            Directory.CreateDirectory(fallbackDirectory);
            DateTime now = DateTime.UtcNow;
            expired = CreateLog(fallbackDirectory, now.AddDays(-31));
            recent = CreateLog(fallbackDirectory, now.AddDays(-29));
            bool expiredLogSeen = false;

            var result = await LoadTestRunner.RunLoadAsync(1, 0, 1, _ =>
            {
                expiredLogSeen |= File.Exists(expired);
                return Task.Delay(10);
            }, workingDirectory: directory.FullName, consoleOutput: false,
                generateHtmlReport: false);

            Assert.True(result.OverallStatistics.TotalCount + result.CompletionTail.TotalCount > 0);
            Assert.False(expiredLogSeen);
            Assert.False(File.Exists(expired));
            Assert.True(File.Exists(recent));
        }
        finally
        {
            if (expired != null)
                File.Delete(expired);
            if (recent != null)
                File.Delete(recent);
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void Cleanup_of_missing_directory_does_not_throw()
    {
        DirectoryInfo directory = Directory.CreateTempSubdirectory("lte-log-missing-");
        directory.Delete();
        DiagnosticLogger.DeleteExpiredLogs(directory.FullName);
    }

    private static string CreateLog(string directory, DateTime lastWriteTimeUtc)
    {
        string name = "log_" + lastWriteTimeUtc.ToString("yyyyMMdd_HHmmss_fffffff",
            CultureInfo.InvariantCulture) + $"_{Guid.NewGuid():N}.txt";
        string path = Path.Combine(directory, name);
        File.WriteAllText(path, "Diagnostic log.");
        File.SetLastWriteTimeUtc(path, lastWriteTimeUtc);
        return path;
    }
}
