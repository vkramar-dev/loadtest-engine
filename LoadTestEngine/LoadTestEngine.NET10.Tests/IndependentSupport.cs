using System.Text;
using System.Text.Json;

namespace LoadTestEngine.Tests
{
    internal static class IndependentSupport
    {
        internal static DirectoryInfo Temp(string name) =>
            Directory.CreateTempSubdirectory("ltf-" + name + "-");

        internal static long Accounted(ExecutionStatistics statistics, CompletionTailStatistics tail) =>
            statistics.TotalCount + tail.TotalCount;

        internal static long Accounted(ScenarioResult scenario) =>
            Accounted(scenario.Statistics, scenario.CompletionTail);

        internal static long Accounted(MeasuredCallResult call) =>
            Accounted(call.Statistics, call.CompletionTail);

        internal static void AssertNoMeasurementFiles(string directory)
        {
            Assert.Empty(Directory.EnumerateFiles(directory, "load_test_*_*.bin"));
        }

        // Fails if a rejected or cancelled call left the process-wide run lock taken,
        // and releases it so that one defect does not fail every later test.
        internal static void AssertRunLockIsFree()
        {
            try
            {
                GlobalState.CaptureState();
            }
            catch (InvalidOperationException)
            {
                GlobalState.ReleaseState();
                throw;
            }
            GlobalState.ReleaseState();
        }

        // Prepares a session exactly like the runner (working directory, cleanup,
        // collectors) without starting workers, then releases it.
        internal static async Task StartSessionAsync(string workingDirectory, Action<LoadTestContext<int>> inspect = null)
        {
            GlobalState.CaptureState();
            var context = new LoadTestContext<int>([0], 0, 1,
                [new TestScenario<int>("startup", 1, _ => Task.CompletedTask)],
                workingDirectory, false, false, default);
            try
            {
                context.InitializeAndStartApp();
                inspect?.Invoke(context);
            }
            finally
            {
                try { await context.CleanUp(); }
                finally { GlobalState.ReleaseState(); }
            }
        }

        // The JSON data block embedded in an HTML report.
        internal static JsonDocument ReadReportJson(string html)
        {
            const string openingTag = "<script type=\"application/json\" id=\"loadtest-data\">";
            int start = html.IndexOf(openingTag, StringComparison.Ordinal);
            Assert.True(start >= 0);
            start += openingTag.Length;
            int end = html.IndexOf("</script>", start, StringComparison.Ordinal);
            Assert.True(end > start);
            return JsonDocument.Parse(html[start..end]);
        }

        internal static JsonDocument ReadReportData(string path) => ReadReportJson(File.ReadAllText(path));
    }

    internal sealed class ThrowingTextWriter : TextWriter
    {
        public override Encoding Encoding => Encoding.UTF8;

        public override void Write(char value) => throw new IOException("console unavailable");

        public override void Write(string value) => throw new IOException("console unavailable");

        public override void WriteLine(string value) => throw new IOException("console unavailable");
    }
}

namespace LtfProbeA
{
    public sealed class SharedNameException : Exception
    {
    }
}

namespace LtfProbeB
{
    public sealed class SharedNameException : Exception
    {
    }
}
