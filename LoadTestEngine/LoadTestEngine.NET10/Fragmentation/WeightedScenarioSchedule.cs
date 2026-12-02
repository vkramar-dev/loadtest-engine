namespace LoadTestEngine.Fragmentation;

internal sealed class WeightedScenarioSchedule<T>
{
    private readonly TestScenario<T>[] _scenarios;

    public WeightedScenarioSchedule(TestScenario<T>[] scenarios)
    {
        // Sort a private copy so building the schedule does not reorder the caller's array.
        TestScenario<T>[] processedScenarios = (TestScenario<T>[])scenarios.Clone();
        processedScenarios.Sort(
            new Comparison<TestScenario<T>>((left, right) => right.Weight - left.Weight));

        // Reduce the cycle length without changing the relative scenario weights.
        int gcd = MathEx.GetGcd(processedScenarios.Select(s => s.Weight).ToArray());
        WeightedScheduleBuilder<T> builder = new(processedScenarios, gcd);
        _scenarios = builder.Build();
    }

    internal TestScenarioIterator<T> GetIterator()
    {
        return new TestScenarioIterator<T>(_scenarios);
    }
}
