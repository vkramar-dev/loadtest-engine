namespace LoadTestEngine.Notifications;

/// <summary>Identifies the phase reported by a load test progress notification.</summary>
public enum LoadTestPhase
{
    /// <summary>The initial warm-up phase; executions are not measured.</summary>
    Warmup,
    /// <summary>The configured measurement phase.</summary>
    Measurement,
    /// <summary>Worker execution has finished; metric processing and reporting may still be pending.</summary>
    Completed
}

/// <summary>Provides a sampled progress snapshot for a load test.</summary>
public sealed class LoadTestProgressEventArgs : EventArgs
{
    /// <summary>Gets the reported phase.</summary>
    public LoadTestPhase Phase { get; init; }
    /// <summary>Gets elapsed time in the reported phase, capped at its configured duration.</summary>
    public TimeSpan Elapsed { get; init; }
    /// <summary>Gets the configured duration of the reported phase; for Completed, the measurement duration.</summary>
    public TimeSpan Duration { get; init; }
    /// <summary>Gets the elapsed percentage of the phase, from 0 to 100.</summary>
    public double Percentage { get; init; }

    // These counts include measurement-phase scenario executions only.
    /// <summary>Gets the sampled count of scenario executions completed within the measurement window, including failures.</summary>
    public long Completed { get; init; }
    /// <summary>Gets the sampled count of failed scenario executions within the measurement window.</summary>
    public long Failed { get; init; }

    // Interval RPS during measurement; configured-duration average on completion.
    /// <summary>Gets sampled scenario completions per second during measurement, or mean throughput over the configured measurement duration in the final notification.</summary>
    public double Rps { get; init; }
}
