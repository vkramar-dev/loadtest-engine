using System;
using System.Collections.Generic;

namespace LoadTestEngine.Results;

/// <summary>
/// Recorded operations completed at or after the applicable measurement or step boundary.
/// Excluded from normal throughput, latency distributions and failure rates.
/// Measured calls belonging to an in-flight scenario may also start after the final measurement boundary.
/// </summary>
public sealed class CompletionTailStatistics
{
    /// <summary>Gets the number of tail operations, including successes and failures.</summary>
    public long TotalCount { get; init; }
    /// <summary>Gets the number of successful tail operations.</summary>
    public long SuccessCount { get; init; }
    /// <summary>Gets the number of failed tail operations.</summary>
    public long FailedCount { get; init; }
    /// <summary>Gets the percentage of tail operations that failed, from 0 to 100; zero when empty.</summary>
    public double FailureRate { get; init; }
    /// <summary>Gets the earliest tail completion offset from the start of the measurement window or load step, or null when empty.</summary>
    public TimeSpan? FirstCompletionAt { get; init; }
    /// <summary>Gets the latest tail completion offset from the start of the measurement window or load step, or null when empty.</summary>
    public TimeSpan? LastCompletionAt { get; init; }
    /// <summary>Gets the latency distribution of tail operations, including failures.</summary>
    public LatencyStatistics Latency { get; init; } = new();
    /// <summary>Gets grouped exceptions from tail operations.</summary>
    public IReadOnlyList<ErrorStatistics> Errors { get; init; } = Array.Empty<ErrorStatistics>();
}
