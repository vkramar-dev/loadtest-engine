using LoadTestEngine.Measurements;

namespace LoadTestEngine.Tests;

public class ResultFormattingTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void Constant_and_stepped_results_share_generator_diagnostics(bool storage, bool gc)
    {
        var engine = storage ? new EngineDiagnostics
        {
            BufferBlockingCount = 2,
            TotalBufferBlockingTime = TimeSpan.FromMilliseconds(1250),
            MaxBufferBlockingTime = TimeSpan.FromMilliseconds(750)
        } : new EngineDiagnostics();
        GCPause[] pauses = gc ? [new GCPause(100, 120)] : [];
        TimeSpan window = TimeSpan.FromSeconds(10);
        string constant = new LoadTestResult
        {
            Engine = engine, GcPauses = pauses, MeasurementDuration = window
        }.ToString();
        string stepped = new SteppedLoadTestResult
        {
            Engine = engine, GcPauses = pauses, MeasurementDuration = window,
            Steps = [new LoadTestStepResult
            {
                StepNumber = 1, WorkerCount = 1, MeasurementDuration = window
            }]
        }.ToString();

        const string heading = "GENERATOR DIAGNOSTICS:";
        const string stepHeading = "GC PAUSES BY STEP (overlaps clipped)";
        if (!storage && !gc)
        {
            Assert.DoesNotContain(heading, constant);
            Assert.DoesNotContain(heading, stepped);
            return;
        }

        int constantStart = constant.IndexOf(heading, StringComparison.Ordinal);
        int steppedStart = stepped.IndexOf(heading, StringComparison.Ordinal);
        Assert.True(constantStart >= 0);
        Assert.True(steppedStart >= 0);
        string common = constant[constantStart..];
        if (gc)
        {
            int stepStart = stepped.IndexOf(stepHeading, StringComparison.Ordinal);
            Assert.True(stepStart > steppedStart);
            Assert.Equal(common, stepped[steppedStart..stepStart].TrimEnd());
            Assert.Contains("GC pauses: 1", common);
        }
        else
        {
            Assert.Equal(common, stepped[steppedStart..]);
            Assert.DoesNotContain(stepHeading, stepped);
        }

        if (storage)
        {
            Assert.Contains(heading + Environment.NewLine + "Storage buffer waits:", common);
            Assert.Contains("00:00:01.250", common);
            Assert.Contains("00:00:00.750", common);
        }
        else
        {
            Assert.StartsWith(heading + Environment.NewLine + "GC pauses:", common);
            Assert.DoesNotContain("Storage buffer waits:", common);
        }
    }
}
