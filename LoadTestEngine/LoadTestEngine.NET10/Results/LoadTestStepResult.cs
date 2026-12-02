namespace LoadTestEngine.Results;

/// <summary>
/// Represents the collected results of an individual load step.
/// </summary>
public sealed class LoadTestStepResult
{
    /// <summary>Gets the one-based step number.</summary>
    public int StepNumber { get; init; }

    /// <summary>Gets the configured cumulative worker count for the step, not the observed concurrency.</summary>
    public int WorkerCount { get; init; }

    /// <summary>Gets the duration of the measurement window.</summary>
    public TimeSpan MeasurementDuration { get; init; }

    /// <summary>Gets the total step duration.</summary>
    public TimeSpan Duration => MeasurementDuration;

    /// <summary>Gets the UTC start time of the measurement window.</summary>
    public DateTimeOffset MeasurementStartedAtUtc { get; init; }

    /// <summary>Gets combined scenario statistics for operations starting and completing within this step, excluding measured calls.</summary>
    public ExecutionStatistics OverallStatistics { get; init; } = new();

    /// <summary>Gets combined scenario statistics for operations assigned to this step that complete at or after its end.</summary>
    public CompletionTailStatistics CompletionTail { get; init; } = new();

    /// <summary>Gets the individual scenario results.</summary>
    public IReadOnlyList<ScenarioResult> Scenarios { get; init; } = [];

    /// <summary>Gets the individual measured call results.</summary>
    public IReadOnlyList<MeasuredCallResult> MeasuredCalls { get; init; } = [];
}
