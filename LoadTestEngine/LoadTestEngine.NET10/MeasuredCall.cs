using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace LoadTestEngine;

/// <summary>Measures named operations within a running test scenario independently of scenario-level statistics.</summary>
public static class MeasuredCall
{
    internal static KeyValuePair<string, int>[] GetRegisteredCalls() =>
        GlobalState.MeasuredCallIds
            .OrderBy(x => x.Key, StringComparer.Ordinal)
            .ToArray();

    // Reuse async state-machine storage on the frequently executed measurement path.
    /// <summary>Executes and measures an asynchronous operation.</summary>
    /// <param name="name">Stable name used to group measurements.</param>
    /// <param name="handler">The asynchronous operation to execute.</param>
    /// <returns>A value task representing completion of the handler and measurement recording.</returns>
    /// <remarks>
    /// Measurements are grouped by name across workers and scenarios.
    /// Executions outside a measurement context, including warm-up, are not recorded.
    /// Handler exceptions are recorded during measurement and rethrown.
    /// Await each call before the scenario completes.
    /// </remarks>
    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder))]
    public static async ValueTask RunAsync([ConstantExpected] string name, Func<Task> handler)
    {
        MetricsCollector collector = MetricsCollector.Current.Value;
        if (collector == null)
        {
            await handler();
            return;
        }

        // Resolve names before starting the timer to exclude registration overhead.
        int callId = GlobalState.MeasuredCallIds.GetOrAdd(
            name, static _ => GlobalState.AllocateId());

        long start = Stopwatch.GetTimestamp();

        try
        {
            await handler();
        }
        catch (Exception ex)
        {
            long elapsed = Stopwatch.GetTimestamp() - start;
            Measurement error = new(callId, start, elapsed);
            collector.AddMeasurementWithError(ref error, ex.GetType().FullName ?? ex.GetType().Name);

            throw;
        }

        long completionTimestamp = Stopwatch.GetTimestamp();
        long elapsedTicks = completionTimestamp - start;
        Measurement newMeasurement = new(callId, start, elapsedTicks);
        collector.AddMeasurement(ref newMeasurement);
    }

    /// <summary>Executes and measures an asynchronous operation that returns a value.</summary>
    /// <typeparam name="T">The type of the handler result.</typeparam>
    /// <param name="name">Stable name used to group measurements.</param>
    /// <param name="handler">The asynchronous operation to execute.</param>
    /// <returns>A value task that returns the handler result.</returns>
    /// <remarks>
    /// Measurements are grouped by name across workers and scenarios.
    /// Executions outside a measurement context, including warm-up, are not recorded.
    /// Handler exceptions are recorded during measurement and rethrown.
    /// Await each call before the scenario completes.
    /// </remarks>
    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public static async ValueTask<T> RunAsync<T>([ConstantExpected] string name, Func<Task<T>> handler)
    {
        MetricsCollector collector = MetricsCollector.Current.Value;
        if (collector == null)
        {
            return await handler();
        }

        // Resolve names before starting the timer to exclude registration overhead.
        int callId = GlobalState.MeasuredCallIds.GetOrAdd(
            name, static _ => GlobalState.AllocateId());

        T result;
        long start = Stopwatch.GetTimestamp();

        try
        {
            result = await handler();
        }
        catch (Exception ex)
        {
            long elapsed = Stopwatch.GetTimestamp() - start;
            Measurement error = new(callId, start, elapsed);
            collector.AddMeasurementWithError(ref error, ex.GetType().FullName ?? ex.GetType().Name);

            throw;
        }

        long completionTimestamp = Stopwatch.GetTimestamp();
        long elapsedTicks = completionTimestamp - start;
        Measurement newMeasurement = new(callId, start, elapsedTicks);

        collector.AddMeasurement(ref newMeasurement);

        return result;
    }
}
