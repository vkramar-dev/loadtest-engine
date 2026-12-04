using LoadTestEngine.Reports;
using LoadTestEngine.Utilities;
using System.Text.Json;

namespace LoadTestEngine.Tests;

public class ExceptionTypeNameFormatterTests
{
    [Fact]
    public void Generic_names_are_readable_without_assembly_qualifiers()
    {
        const string prefix = "LoadTestEngine.Tests.GenericProbeException";
        Assert.Equal(prefix + "<System.Int32>",
            ExceptionTypeNameFormatter.Format(typeof(GenericProbeException<int>).FullName));
        Assert.Equal(prefix + "<System.String>",
            ExceptionTypeNameFormatter.Format(typeof(GenericProbeException<string>).FullName));
        Assert.Equal(prefix + "<System.Collections.Generic.Dictionary<System.String, System.Collections.Generic.List<System.Int32[]>>[]>",
            ExceptionTypeNameFormatter.Format(typeof(GenericProbeException<Dictionary<string, List<int[]>>[]>).FullName));
        Assert.Equal("LoadTestEngine.Tests.GenericProbeOuter<System.Int32>+NestedException<System.String>",
            ExceptionTypeNameFormatter.Format(typeof(GenericProbeOuter<int>.NestedException<string>).FullName));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("System.InvalidOperationException")]
    [InlineData("Performance Blocking")]
    [InlineData("Custom[[invalid")]
    public void Ordinary_or_unparseable_names_are_preserved(string name)
    {
        Assert.Equal(name, ExceptionTypeNameFormatter.Format(name));
    }

    [Fact]
    public void Constant_and_stepped_reports_format_errors_without_changing_result_names()
    {
        string original = typeof(GenericProbeException<int>).FullName;
        const string expected = "LoadTestEngine.Tests.GenericProbeException<System.Int32>";
        var error = new ErrorStatistics { ExceptionType = original, Count = 2 };
        var stats = new ExecutionStatistics { TotalCount = 2, FailedCount = 2, Errors = [error] };
        var tail = new CompletionTailStatistics { TotalCount = 2, FailedCount = 2, Errors = [error] };
        var scenario = new ScenarioResult { Name = "scenario", Statistics = stats, CompletionTail = tail };
        var call = new MeasuredCallResult { Name = "call", Statistics = stats, CompletionTail = tail };
        var constant = new LoadTestResult
        {
            OverallStatistics = stats, Scenarios = [scenario], MeasuredCalls = [call]
        };
        var stepped = new SteppedLoadTestResult
        {
            Steps = [new LoadTestStepResult
            {
                OverallStatistics = stats, Scenarios = [scenario], MeasuredCalls = [call]
            }]
        };

        Assert.Contains(expected, constant.ToString());
        Assert.Contains(expected, stepped.ToString());
        Assert.DoesNotContain(original, constant.ToString());
        Assert.DoesNotContain(original, stepped.ToString());

        using var constantJson = ReadData(HtmlReportGenerator.Generate(constant));
        AssertErrors(constantJson.RootElement.GetProperty("errors"), expected);
        using var steppedJson = ReadData(HtmlReportGenerator.Generate(stepped));
        AssertErrors(steppedJson.RootElement.GetProperty("steps")[0].GetProperty("errors"), expected);
        Assert.Equal(original, error.ExceptionType);
    }

    private static void AssertErrors(JsonElement errors, string expected)
    {
        Assert.Equal(4, errors.GetArrayLength());
        foreach (var error in errors.EnumerateArray())
        {
            Assert.Equal(expected, error.GetProperty("type").GetString());
            Assert.Equal(2L, error.GetProperty("count").GetInt64());
        }
    }

    private static JsonDocument ReadData(string html)
    {
        const string openingTag = "<script type=\"application/json\" id=\"loadtest-data\">";
        int start = html.IndexOf(openingTag, StringComparison.Ordinal);
        Assert.True(start >= 0);
        start += openingTag.Length;
        int end = html.IndexOf("</script>", start, StringComparison.Ordinal);
        Assert.True(end > start);
        return JsonDocument.Parse(html[start..end]);
    }
}

internal sealed class GenericProbeException<T> : Exception { }

internal sealed class GenericProbeOuter<T>
{
    internal sealed class NestedException<U> : Exception { }
}
