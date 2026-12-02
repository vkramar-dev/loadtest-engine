using System.Text;

namespace LoadTestEngine.Results;

internal static class ResultFormatting
{
    internal static void AppendGeneratorDiagnostics(StringBuilder sb, EngineDiagnostics engine,
        IReadOnlyList<GCPause> gcPauses, TimeSpan measurementDuration)
    {
        engine ??= new();
        bool hasStorageDiagnostics = engine.BufferBlockingCount > 0 ||
            engine.TotalBufferBlockingTime > TimeSpan.Zero ||
            engine.MaxBufferBlockingTime > TimeSpan.Zero;
        bool hasGcPauses = gcPauses?.Count > 0;

        if (!hasStorageDiagnostics && !hasGcPauses)
            return;

        sb.AppendLine();
        sb.AppendLine("GENERATOR DIAGNOSTICS:");
        if (engine.BufferBlockingCount > 0)
            AppendMetric(sb, "Storage buffer waits:", engine.BufferBlockingCount.ToString("N0"));
        if (engine.TotalBufferBlockingTime > TimeSpan.Zero)
            AppendMetric(sb, "Total wait time:", FormatDuration(engine.TotalBufferBlockingTime));
        if (engine.MaxBufferBlockingTime > TimeSpan.Zero)
            AppendMetric(sb, "Longest wait:", FormatDuration(engine.MaxBufferBlockingTime));

        if (hasGcPauses)
        {
            if (hasStorageDiagnostics)
                sb.AppendLine();
            GCPauseReporting.AppendSummary(sb, gcPauses, measurementDuration);
        }
    }

    internal static void AppendMetric(StringBuilder sb, string label, string value)
    {
        // Values begin at the same 24-column tab stop, as in the startup banner.
        int tabs = Math.Max(1, (24 - label.Length + 7) / 8);
        sb.Append(label).Append('\t', tabs).AppendLine(value);
    }

    private static string FormatDuration(TimeSpan duration) =>
        $"{(long)duration.TotalHours:00}:{duration.Minutes:00}:{duration.Seconds:00}.{duration.Milliseconds:000}";
}
