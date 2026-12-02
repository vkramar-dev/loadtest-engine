namespace LoadTestEngine;

/// <summary>Defines a named, weighted scenario executed by load test workers.</summary>
/// <typeparam name="TWorkerContext">The type of the worker context.</typeparam>
public sealed class TestScenario<TWorkerContext>
{
    /// <summary>Initializes a test scenario.</summary>
    /// <param name="name">Non-empty scenario name of at most 100 characters; must be unique within a run.</param>
    /// <param name="weight">Relative execution weight, from 1 to 100. The share of scheduled executions is proportional to this weight, not to the execution duration.</param>
    /// <param name="handler">The asynchronous scenario handler.</param>
    /// <exception cref="ArgumentNullException">The name or handler is null.</exception>
    /// <exception cref="ArgumentException">The name is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The name exceeds 100 characters or the weight is outside the supported range.</exception>
    public TestScenario(string name, int weight, TestHandler<TWorkerContext> handler)
    {
        ArgumentOutOfRangeException.ThrowIfNullOrEmpty(name, nameof(name));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(name.Length, 100, nameof(name));

        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual<int>(weight, 0, nameof(weight));
        ArgumentOutOfRangeException.ThrowIfGreaterThan<int>(weight, 100, nameof(weight));

        ArgumentNullException.ThrowIfNull(handler);

        Name = name;
        Weight = weight;
        Handler = handler;
        Id = GlobalState.AllocateId();
    }

    internal int Id { get; }

    /// <summary>Gets the scenario name.</summary>
    public string Name { get; }

    /// <summary>Gets the original relative execution weight.</summary>
    public int Weight { get; }

    /// <summary>Gets the asynchronous scenario handler.</summary>
    public TestHandler<TWorkerContext> Handler { get; }
}
