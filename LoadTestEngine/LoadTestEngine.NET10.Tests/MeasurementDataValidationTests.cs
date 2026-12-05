using LoadTestEngine.Measurements;
using LoadTestEngine.Metrics;

namespace LoadTestEngine.Tests;

public class MeasurementDataValidationTests
{
    private const int RecordBytes = 24;

    [Theory]
    [InlineData(false, 0, -1)] // full segment loses a record
    [InlineData(false, 1, 1)]  // last, partial segment gains a record
    [InlineData(false, 1, -2)] // last segment becomes empty
    [InlineData(true, 0, 1)]
    public async Task Whole_record_count_mismatch_is_rejected_unless_validation_is_disabled(
        bool stepped, int segmentIndex, int recordDelta)
    {
        using var run = new TestRun();
        var scenario = new TestScenario<int>("segment-size", 1, _ => Task.CompletedTask);
        int count = MetricsCollector.Capacity + 2;
        string[] paths = WriteMeasurements(run, scenario, count);
        string path = paths[segmentIndex];
        long expectedBytes = new FileInfo(path).Length;
        ChangeRecordCount(path, recordDelta);

        // The default path is strict, including when a segment becomes empty.
        var ex = await Assert.ThrowsAsync<InvalidDataException>(() => ReadCountAsync(run, scenario, stepped));
        Assert.Contains(path, ex.Message);
        Assert.Contains($"Expected {expectedBytes} bytes, actual {expectedBytes + recordDelta * RecordBytes} bytes", ex.Message);

        long actual = await ReadCountAsync(run, scenario, stepped, validateMeasurementData: false);
        Assert.Equal((long)count + recordDelta, actual);
    }

    [Fact]
    public async Task Equal_total_size_does_not_hide_a_mismatch_in_individual_segments()
    {
        using var run = new TestRun();
        var scenario = new TestScenario<int>("redistributed", 1, _ => Task.CompletedTask);
        int count = MetricsCollector.Capacity + 2;
        string[] paths = WriteMeasurements(run, scenario, count);
        ChangeRecordCount(paths[0], -1);
        ChangeRecordCount(paths[1], 1);

        await Assert.ThrowsAsync<InvalidDataException>(() => ReadCountAsync(run, scenario, stepped: false));
        Assert.Equal((long)count, await ReadCountAsync(run, scenario, stepped: false, false));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Partial_records_are_rejected_in_both_validation_modes(bool validate)
    {
        using var run = new TestRun();
        var scenario = new TestScenario<int>("partial", 1, _ => Task.CompletedTask);
        string path = Assert.Single(WriteMeasurements(run, scenario, 1));
        using (var stream = File.OpenWrite(path))
            stream.SetLength(RecordBytes - 1);

        await Assert.ThrowsAsync<InvalidDataException>(() => ReadCountAsync(run, scenario, false, validate));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Missing_segments_are_rejected_in_both_validation_modes(bool validate)
    {
        using var run = new TestRun();
        var scenario = new TestScenario<int>("missing", 1, _ => Task.CompletedTask);
        File.Delete(Assert.Single(WriteMeasurements(run, scenario, 1)));

        await Assert.ThrowsAsync<FileNotFoundException>(() => ReadCountAsync(run, scenario, false, validate));
    }

    [Theory]
    [InlineData(false, false, "Unknown scenario ID")]
    [InlineData(true, false, "Unknown scenario ID")]
    [InlineData(false, true, "before measurement phase")]
    public async Task Invalid_record_contents_are_rejected_even_without_size_validation(
        bool stepped, bool invalidTime, string message)
    {
        using var run = new TestRun();
        var scenario = new TestScenario<int>("invalid", 1, _ => Task.CompletedTask);
        var sample = invalidTime
            ? new Measurement(scenario.Id, 0, 0)
            : new Measurement(int.MaxValue, run.Start, 1);
        run.Collector.AddMeasurement(ref sample);
        run.Collector.Complete();

        var ex = await Assert.ThrowsAsync<InvalidDataException>(() => ReadCountAsync(run, scenario, stepped, false));
        Assert.Contains(message, ex.Message);
    }

    private static string[] WriteMeasurements(TestRun run, TestScenario<int> scenario, int count)
    {
        var sample = new Measurement(scenario.Id, run.Start, 1);
        for (int i = 0; i < count; ++i)
            run.Collector.AddMeasurement(ref sample);
        run.Collector.Complete();
        return run.Collector.GetCompletedSegmentFiles();
    }

    private static void ChangeRecordCount(string path, int delta)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite);
        if (delta < 0)
        {
            stream.SetLength(stream.Length + delta * RecordBytes);
            return;
        }

        byte[] record = new byte[RecordBytes];
        stream.ReadExactly(record);
        stream.Position = stream.Length;
        for (int i = 0; i < delta; ++i)
            stream.Write(record);
    }

    private static async Task<long> ReadCountAsync(TestRun run, TestScenario<int> scenario,
        bool stepped, bool validateMeasurementData = true)
    {
        const int seconds = 10;
        long end = run.Start + seconds * Stopwatch.Frequency;
        if (stepped)
        {
            var steps = await MetricsProcessor.ProcessSteppedAsync([run.Collector], [scenario],
                run.Start, end, seconds, 2, 2, DateTimeOffset.UtcNow, CancellationToken.None,
                validateMeasurementData: validateMeasurementData);
            return steps.Sum(step => step.OverallStatistics.TotalCount + step.CompletionTail.TotalCount);
        }

        var result = await MetricsProcessor.ProcessAsync([run.Collector], [scenario], run.Start, end,
            seconds, validateMeasurementData: validateMeasurementData);
        return result.Overall.TotalCount + result.CompletionTail.TotalCount;
    }
}
