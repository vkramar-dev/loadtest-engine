using System.Globalization;

namespace LoadTestEngine.Utilities;

// Best-effort diagnostics for internal errors; never hides the original failure.
internal static class DiagnosticLogger
{
    internal static string DefaultDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "LoadTest_Engine");

    internal static void DeleteExpiredLogsForSession(string workingDirectory)
    {
        DeleteExpiredLogs(workingDirectory);

        SafeExecutor.Run(() =>
        {
            string fallbackDirectory = Path.GetFullPath(DefaultDirectory);
            if (!string.Equals(Path.TrimEndingDirectorySeparator(workingDirectory),
                Path.TrimEndingDirectorySeparator(fallbackDirectory),
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                DeleteExpiredLogs(fallbackDirectory);
        });
    }

    internal static void DeleteExpiredLogs(string workingDirectory)
    {
        DateTime cutoff = DateTime.UtcNow.AddDays(-30);

        // Cleanup is best-effort: a locked log or an inaccessible directory
        // must not prevent a new load test from starting.
        SafeExecutor.Run(() =>
        {
            foreach (string path in Directory.EnumerateFiles(workingDirectory, "log_*.txt"))
            {
                string name = Path.GetFileName(path);
                if (!IsDiagnosticLogName(name))
                    continue;

                SafeExecutor.Run(() =>
                {
                    if (File.GetLastWriteTimeUtc(path) < cutoff)
                        File.Delete(path);
                });
            }
        });
    }

    private static bool IsDiagnosticLogName(string name) =>
        // log_yyyyMMdd_HHmmss_fffffff_{32-character GUID}.txt
        name.Length == 64
        && name.StartsWith("log_", StringComparison.Ordinal)
        && name.EndsWith(".txt", StringComparison.Ordinal)
        && name[27] == '_'
        && DateTime.TryParseExact(name.AsSpan(4, 23), "yyyyMMdd_HHmmss_fffffff",
            CultureInfo.InvariantCulture, DateTimeStyles.None, out _)
        && Guid.TryParseExact(name.AsSpan(28, 32), "N", out _);

    internal static void Write(Exception ex, string workingDirectory = null)
    {
        try
        {
            if (TryWrite(ex, workingDirectory))
                return;

            TryWrite(ex, DefaultDirectory);
        }
        catch (Exception)
        {
            // Diagnostic logging must never hide the original failure.
        }
    }

    private static bool TryWrite(Exception ex, string directory)
    {
        if (string.IsNullOrWhiteSpace(directory))
            return false;

        try
        {
            Directory.CreateDirectory(directory);

            string filename = FormattableString.Invariant(
                $"log_{DateTime.UtcNow:yyyyMMdd_HHmmss_fffffff}_{Guid.NewGuid():N}.txt");

            string path = Path.Combine(directory, filename);

            string content = $"Time (UTC): {DateTime.UtcNow:O}{Environment.NewLine}"
                + $"Process ID: {Environment.ProcessId}{Environment.NewLine}"
                + $"{Environment.NewLine}{ex}";

            File.WriteAllText(path, content);

            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }
}
