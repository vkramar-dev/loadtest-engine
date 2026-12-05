using System.Runtime.InteropServices;
using LoadTestEngine.Measurements;

namespace LoadTestEngine.Tests;

public class MetricsCollectorTests
{
    [Fact]
    public void Completion_is_idempotent_and_rejects_later_writes()
    {
        using var run = new TestRun();
        var sample = new Measurement(1, run.Start, 1);
        run.Collector.AddMeasurement(ref sample);
        run.Collector.Complete();
        string file = Assert.Single(run.Collector.GetCompletedSegmentFiles());
        Assert.Equal(24, new FileInfo(file).Length);
        Assert.Equal(1L, run.Collector.CompletedMeasurementCount);
        run.Collector.Complete();
        Assert.Equal(file, Assert.Single(run.Collector.GetCompletedSegmentFiles()));
        Assert.Throws<InvalidOperationException>(() => run.Collector.AddMeasurement(ref sample));
        run.Collector.Dispose();
        run.Collector.Dispose();
        // On Windows this requires all writer handles to have been closed.
        using var exclusive = File.Open(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
    }

    [Fact]
    public void Empty_collector_completion_creates_no_segments()
    {
        using var run = new TestRun();
        run.Collector.Complete();
        Assert.Empty(run.Collector.GetCompletedSegmentFiles());
        Assert.Equal(0L, run.Collector.CompletedMeasurementCount);
    }

    [Fact]
    public void Buffer_rotation_propagates_the_original_storage_exception()
    {
        var directory = Directory.CreateTempSubdirectory("lte-spill-error-");
        try
        {
            // The first background spill cannot create its file: the parent is missing.
            string missingDirectory = Path.Combine(directory.FullName, "missing");
            using var collector = new MetricsCollector(0, missingDirectory);
            var sample = new Measurement(1, Stopwatch.GetTimestamp(), 1);

            // Fill both buffers. The second rotation must observe the failed spill.
            for (int i = 0; i < 2 * MetricsCollector.Capacity; ++i)
                collector.AddMeasurement(ref sample);

            Assert.Throws<DirectoryNotFoundException>(() => collector.AddMeasurement(ref sample));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void Reused_buffers_preserve_all_records_across_rotations()
    {
        using var run = new TestRun();
        const int capacity = MetricsCollector.Capacity;
        const int total = 3 * capacity + 17;

        for (int i = 0; i < total; ++i)
        {
            var sample = new Measurement(1 + i % 3, run.Start + i, 1 + i % 101);
            // The first buffer contains errors, but its next use contains only successes.
            if (i < capacity || (i < 2 * capacity && i % 2 == 0))
                run.Collector.AddMeasurementWithError(ref sample, "TestError");
            else
                run.Collector.AddMeasurement(ref sample);
        }

        run.Collector.Complete();
        Assert.Equal((long)total, run.Collector.CompletedMeasurementCount);
        string[] files = run.Collector.GetCompletedSegmentFiles();
        Assert.Equal(4, files.Length);

        int index = 0;
        foreach (string file in files)
        {
            byte[] bytes = File.ReadAllBytes(file);
            int expectedCount = Math.Min(capacity, total - index);
            Assert.Equal(expectedCount * 24, bytes.Length);
            var records = MemoryMarshal.Cast<byte, Measurement>(bytes.AsSpan());

            foreach (var record in records)
            {
                int expectedResultType = index < capacity ||
                    (index < 2 * capacity && index % 2 == 0) ? 1 : 0;
                Assert.Equal((1 + index % 3, run.Start + index, 1L + index % 101, expectedResultType),
                    (record.ScenarioId, record.StartAt, record.ElapsedTicks, record.ResultType));
                ++index;
            }
        }

        Assert.Equal(total, index);
    }

    [Fact]
    public void Atomic_progress_counters_exclude_tail_completions()
    {
        using var run = new TestRun();
        Parallel.For(0, 100_000, i => run.Collector.RecordScenarioCompletion(i % 3 == 0, i % 5 != 0));
        long expected = Enumerable.Range(0, 100_000).LongCount(i => i % 5 != 0);
        long failed = Enumerable.Range(0, 100_000).LongCount(i => i % 5 != 0 && i % 3 == 0);
        Assert.Equal(expected, run.Collector.GetCompletedExecutions());
        Assert.Equal(failed, run.Collector.GetFailedExecutions());
    }
}
