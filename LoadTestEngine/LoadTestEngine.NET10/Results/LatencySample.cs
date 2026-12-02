using System;

namespace LoadTestEngine.Results;

/// <summary>Represents an individual latency measurement.</summary>
public sealed class LatencySample
{
    /// <summary>Gets the scenario or measured call name that produced the measurement.</summary>
    public string ScenarioName { get; init; }

    /// <summary>Gets the operation start offset from the beginning of the measurement window or load step.</summary>
    public TimeSpan StartedAt { get; init; }

    /// <summary>Gets the elapsed duration of the operation.</summary>
    public TimeSpan Duration { get; init; }

    /// <summary>Gets a value indicating whether the operation completed successfully.</summary>
    public bool IsSuccess { get; init; }
}
