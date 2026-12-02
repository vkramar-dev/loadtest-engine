namespace LoadTestEngine.Results;

/// <summary>Diagnostics of the load generator, separate from tested scenario failures.</summary>
public sealed class EngineDiagnostics
{
    /// <summary>Times a collector had to wait for its next memory buffer.</summary>
    public long BufferBlockingCount { get; init; }
    /// <summary>Gets the sum of buffer wait durations across collectors, which can overlap.</summary>
    public TimeSpan TotalBufferBlockingTime { get; init; }
    /// <summary>Gets the longest individual buffer wait.</summary>
    public TimeSpan MaxBufferBlockingTime { get; init; }
}
