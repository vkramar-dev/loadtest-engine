using System.Globalization;
using LoadTestEngine.Utilities;

namespace LoadTestEngine.Tests;

public class DiagnosticLogRetentionTests
{
    [Fact]
    public async Task Startup_deletes_only_expired_diagnostic_logs_from_working_and_fallback_directories()
    {
        DirectoryInfo directory = Directory.CreateTempSubdirectory("lte-log-retention-");
        string fallbackDirectory = DiagnosticLogger.DefaultDirectory;
        Directory.CreateDirectory(fallbackDirectory);
        DateTime now = DateTime.UtcNow;
        string fallbackExpired = CreateLog(fallbackDirectory, now.AddDays(-31));
        string fallbackRecent = CreateLog(fallbackDirectory, now.AddDays(-29));
        try
        {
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

            // Checked while the session is still running: cleanup happens at startup.
            await IndependentSupport.StartSessionAsync(directory.FullName, _ =>
            {
                Assert.False(File.Exists(expired));
                Assert.False(File.Exists(fallbackExpired));
            });

            Assert.True(File.Exists(recent));
            Assert.True(File.Exists(unrelated));
            Assert.True(File.Exists(report));
            Assert.True(File.Exists(invalidName));
            Assert.True(File.Exists(nestedLog));
            Assert.True(File.Exists(fallbackRecent));
        }
        finally
        {
            File.Delete(fallbackExpired);
            File.Delete(fallbackRecent);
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
