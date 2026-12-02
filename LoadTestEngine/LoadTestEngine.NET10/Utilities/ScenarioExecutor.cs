using System.Runtime.CompilerServices;

namespace LoadTestEngine.Utilities;

internal static class ScenarioExecutor
{
    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    internal static async ValueTask<Exception> ExecuteSafeAsync<T>(this TestScenario<T> scenario, T context)
    {
        try
        {
            await scenario.Handler(context);
            return null;
        }
        catch(Exception ex)
        {
            return ex;
        }
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder))]
    internal static async ValueTask ExecuteMeasuredAsync<T>(
        this TestScenario<T> scenario,
        T context,
        MetricsCollector collector,
        long measurementEndTimestamp)
    {
        long start = Stopwatch.GetTimestamp();

        // Capture user exceptions as results so a failed execution does not end the worker.
        Exception error = await scenario.ExecuteSafeAsync(context);

        long completionTimestamp = Stopwatch.GetTimestamp();
        long elapsedTicks = completionTimestamp - start;

        Measurement newMeasurement = new(scenario.Id, start, elapsedTicks);

        if (error == null)
            collector.AddMeasurement(ref newMeasurement);
        else
            collector.AddMeasurementWithError(ref newMeasurement, error.GetType().FullName ?? error.GetType().Name);

        // Progress counts scenario completions within the window, not measured calls or tail.
        collector.RecordScenarioCompletion(error != null, completionTimestamp < measurementEndTimestamp);
    }
}