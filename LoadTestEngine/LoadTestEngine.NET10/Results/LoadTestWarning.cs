namespace LoadTestEngine.Results;

/// <summary>A diagnostic warning about the load generator, not a failed test scenario.</summary>
/// <param name="Code">Machine-readable diagnostic identifier.</param>
/// <param name="Message">Human-readable description of the warning.</param>
public sealed record LoadTestWarning(string Code, string Message)
{
    // Keep a machine-friendly identifier in Code while using a readable console label.
    /// <summary>Gets the human-readable diagnostic identifier used in reports.</summary>
    public string DisplayCode => Code == "DISK_WRITE_BOTTLENECK" ? "DISK WRITE BOTTLENECK" : Code;
}
