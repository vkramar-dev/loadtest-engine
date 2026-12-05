using LoadTestEngine.Reports;
using LoadTestEngine.Results;
using System.Globalization;
using System.Text.Json;

namespace LoadTestEngine.Tests;

public class MeasuredCallReportTests
{
    [Fact]
    public void Report_preserves_call_statistics_and_distinguishes_errors_and_tail()
    {
        const string name = "Вызов </script><script>alert(1)</script> & \"";
        var error = new ErrorStatistics
        {
            ExceptionType = "Call<Error>&", Count = 2,
            FirstOccurrence = TimeSpan.FromSeconds(0.25),
            LastOccurrence = TimeSpan.FromSeconds(0.75)
        };
        var tailError = new ErrorStatistics
        {
            ExceptionType = "TailError", Count = 1,
            FirstOccurrence = TimeSpan.FromSeconds(2.1),
            LastOccurrence = TimeSpan.FromSeconds(2.1)
        };
        var stats = new ExecutionStatistics
        {
            TotalCount = 8, SuccessCount = 6, FailedCount = 2, FailureRate = 25,
            Throughput = new ThroughputStatistics { Mean = 4, Min = 3, Peak = 5 },
            Latency = new LatencyStatistics
            {
                MeanNanoseconds = 1234567.25, P50 = TimeSpan.FromTicks(10000),
                P90 = TimeSpan.FromTicks(20000), P95 = TimeSpan.FromTicks(30000),
                P99 = TimeSpan.FromTicks(40000), P999 = TimeSpan.FromTicks(50000)
            },
            Timeline = [new SecondStatistics { Second = 1, SuccessCount = 3, FailedCount = 2,
                TotalLatency = TimeSpan.FromMilliseconds(10), MaxLatency = TimeSpan.FromMilliseconds(3) },
                new SecondStatistics { Second = 2, SuccessCount = 3,
                TotalLatency = TimeSpan.FromMilliseconds(3), MaxLatency = TimeSpan.FromMilliseconds(1) }],
            Errors = [error]
        };
        var result = new LoadTestResult
        {
            MeasurementDuration = TimeSpan.FromSeconds(2),
            OverallStatistics = new ExecutionStatistics { TotalCount = 3, SuccessCount = 3 },
            Scenarios = [new ScenarioResult { Name = name, Weight = 4,
                Statistics = new ExecutionStatistics { Errors = [error] } }],
            MeasuredCalls = [new MeasuredCallResult { Name = name, Statistics = stats,
                CompletionTail = new CompletionTailStatistics { TotalCount = 2, SuccessCount = 1,
                    FailedCount = 1, Errors = [tailError] } },
                new MeasuredCallResult { Name = "empty" }]
        };
        var previousCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            string html = HtmlReportGenerator.Generate(result);
            Assert.DoesNotContain("<script>alert(1)</script>", html);
            using var json = IndependentSupport.ReadReportJson(html);
            var root = json.RootElement;
            Assert.Equal(3L, root.GetProperty("overall").GetProperty("count").GetInt64());
            var calls = root.GetProperty("calls");
            Assert.Equal(2, calls.GetArrayLength());
            var call = calls[0];
            Assert.Equal(name, call.GetProperty("name").GetString());
            Assert.Equal(2L, call.GetProperty("tailCount").GetInt64());
            Assert.Equal(1L, call.GetProperty("tailFailed").GetInt64());
            var actual = call.GetProperty("stats");
            Assert.Equal(8L, actual.GetProperty("count").GetInt64());
            Assert.Equal(6L, actual.GetProperty("success").GetInt64());
            Assert.Equal(2L, actual.GetProperty("failed").GetInt64());
            Assert.Equal(25d, actual.GetProperty("failureRate").GetDouble());
            Assert.Equal(4d, actual.GetProperty("meanRps").GetDouble());
            var latency = actual.GetProperty("latency");
            Assert.Equal(1234567.25, latency.GetProperty("meanNs").GetDouble());
            Assert.Equal(1000000d, latency.GetProperty("p50Ns").GetDouble());
            Assert.Equal(2000000d, latency.GetProperty("p90Ns").GetDouble());
            Assert.Equal(3000000d, latency.GetProperty("p95Ns").GetDouble());
            Assert.Equal(4000000d, latency.GetProperty("p99Ns").GetDouble());
            Assert.Equal(5000000d, latency.GetProperty("p999Ns").GetDouble());
            Assert.Equal(5d, call.GetProperty("timeline")[0].GetProperty("rps").GetDouble());
            Assert.Equal(2000000d, call.GetProperty("timeline")[0].GetProperty("meanNs").GetDouble());
            Assert.Equal(JsonValueKind.Null, calls[1].GetProperty("stats").GetProperty("latency").GetProperty("p95Ns").ValueKind);
            var errors = root.GetProperty("errors");
            Assert.Equal(3, errors.GetArrayLength());
            Assert.Equal("Scenario", errors[0].GetProperty("kind").GetString());
            Assert.Equal("Measured call", errors[1].GetProperty("kind").GetString());
            Assert.Equal(name, errors[1].GetProperty("name").GetString());
            Assert.Equal(error.ExceptionType, errors[1].GetProperty("type").GetString());
            Assert.Equal(2L, errors[1].GetProperty("count").GetInt64());
            Assert.Equal(0.25, errors[1].GetProperty("firstSeconds").GetDouble());
            Assert.Equal(0.75, errors[1].GetProperty("lastSeconds").GetDouble());
            Assert.Equal("Measurement", errors[1].GetProperty("phase").GetString());
            Assert.Equal("Completion tail", errors[2].GetProperty("phase").GetString());
            Assert.Equal(1L, errors[2].GetProperty("count").GetInt64());
        }
        finally { CultureInfo.CurrentCulture = previousCulture; }
    }

    [Fact]
    public void Report_without_calls_has_empty_call_array()
    {
        using var json = IndependentSupport.ReadReportJson(HtmlReportGenerator.Generate(new LoadTestResult()));
        Assert.Equal(0, json.RootElement.GetProperty("calls").GetArrayLength());
    }
}
