namespace LoadTestEngine.Fragmentation;

internal sealed class WeightedScheduleBuilder<T>
{
    private readonly ScheduleSlot<T>[] _items;

    public WeightedScheduleBuilder(TestScenario<T>[] scenarios, int divisor)
    {
        _items = new ScheduleSlot<T>[scenarios.Length];
        for (int i = 0; i < _items.Length; ++i)
            _items[i] = new ScheduleSlot<T>(scenarios[i], scenarios[i].Weight / divisor);
    }

    /*
     * Build a weighted scenario sequence, distributing scenario occurrences
     * as evenly as possible while preserving their configured proportions.
     *
     * Example: A = 5, B = 3, C = 2.
     *
     * Instead of: A A A A A B B B C C
     * Aim for:    A B A C A B A C A B
     *
     * This avoids unnecessary clustering of identical scenarios
     * during sequential execution by each worker.
     */
    public TestScenario<T>[] Build()
    {
        int allLength = _items.Select(item => item.OriginalCount).Sum();

        TestScenario<T>[] fragmentedScenario = new TestScenario<T>[allLength];
        for (int i = 0; i < allLength; ++i)
            fragmentedScenario[i] = SelectNext();

        return fragmentedScenario;
    }

    private TestScenario<T> SelectNext()
    {
        // Prefer the largest remaining fraction of a scenario's quota.
        // This interleaves weighted executions throughout the cycle.
        ScheduleSlot<T> max = _items[0];
        for (int i = 1; i < _items.Length; ++i)
        {
            ScheduleSlot<T> it = _items[i];

            if (it.Priority > max.Priority)
                max = _items[i];
        }

        return max.TakeOne();
    }
}
