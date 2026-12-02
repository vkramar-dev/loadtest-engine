namespace LoadTestEngine.Results;

/// <summary>Represents the results of an individual measured call.</summary>
public sealed class MeasuredCallResult
{
    /// <summary>Gets the name used to aggregate measurements of the operation.</summary>
    public string Name { get; init; }

    /// <summary>Gets the statistics for calls completed within the applicable measurement window.</summary>
    public ExecutionStatistics Statistics { get; init; } = new();

    /// <summary>Gets the statistics for calls completing at or after the applicable measurement boundary.</summary>
    public CompletionTailStatistics CompletionTail { get; init; } = new();
}
