# LoadTest Engine

**Precision at scale.**

LoadTest Engine is a high-performance, dependency-free load testing library for .NET, designed with a focus on measurement accuracy, execution efficiency, and scalability.

Define test scenarios directly in C#, execute them concurrently, and collect detailed performance statistics without building your own load testing infrastructure. The engine is protocol-independent: test HTTP APIs, databases, messaging systems, network services, or any asynchronous .NET operation.

## Key features

- High-performance measurement collection and processing.
- Simple and intuitive C# API with individual worker contexts.
- Constant and stepped load testing with weighted scenarios.
- Independent measurement of operations within scenarios.
- Configurable warm-up and measurement phases.
- Real-time execution progress.
- Detailed throughput, latency, and error statistics, including completion tail statistics.
- Garbage collection and load generator diagnostics.
- Console and interactive, self-contained HTML reports.
- Structured test results for programmatic analysis.
- No external runtime dependencies; single-assembly distribution.

## Installation

Requires .NET 10. The library has been tested on Windows and Linux.

Install the preview package from NuGet:

```bash
dotnet add package LoadTestEngine --version 0.1.0-preview.1
```

## Quick start

Create a .NET 10 console application and add the NuGet package. The following example runs a constant load test with 10 workers, a 5-second warm-up, and a 30-second measurement window. Each worker repeatedly executes an asynchronous operation.

```csharp
using LoadTestEngine;

var result = await LoadTestRunner.RunLoadAsync(
    workerCount: 10,
    warmupInSeconds: 5,
    durationInSeconds: 30,
    scenario: async workerId =>
    {
        await Task.Delay(20); // Replace with the operation under test.
    });
```

Progress, a console summary, and an interactive HTML report are enabled by default. The returned result also exposes all collected statistics for further analysis.

## Weighted scenarios and worker contexts

For more complex tests, supply an array of contexts and a set of weighted scenarios. Each worker receives its own context entry and executes scenarios sequentially according to their relative weights. Contexts can contain user identifiers, authentication tokens, test data, or other application-specific state.

The following example assumes a local HTTP API with `/api/items/{id}` and `/health` endpoints. Adjust the address and endpoints for your application.

```csharp
using LoadTestEngine;

using var client = new HttpClient
{
    BaseAddress = new Uri("http://localhost:5000/")
};

int[] contexts = Enumerable.Range(1, 100).ToArray();

TestScenario<int>[] scenarios =
[
    new("Read item", 80, async itemId =>
    {
        await MeasuredCall.RunAsync("GET item",
            () => client.GetStringAsync($"api/items/{itemId}"));
    }),
    new("Health check", 20, async _ =>
    {
        await MeasuredCall.RunAsync("GET health",
            () => client.GetStringAsync("health"));
    })
];

var result = await LoadTestRunner.RunLoadAsync(
    contexts,
    warmupInSeconds: 10,
    durationInSeconds: 60,
    scenarios: scenarios);
```

Weights define the relative frequency of scheduled scenario executions, not the percentage of execution time. In this example, the intended execution mix is 80% item reads and 20% health checks. The exact observed mix can vary with the measurement window and scenario durations.

The engine measures each scenario as a whole. Use `MeasuredCall.RunAsync` to additionally measure individual operations within a scenario. Calls with the same name are aggregated across workers and scenarios. Use constant names and await every measured call before the scenario completes. Both value-returning and non-value-returning asynchronous handlers are supported.

## Stepped load testing

Stepped tests gradually increase the configured number of active workers. Using the contexts and scenarios from the previous example:

```csharp
var result = await LoadTestRunner.RunSteppedLoadAsync(
    contexts,
    warmupInSeconds: 10,
    durationInSeconds: 60,
    stepCount: 4,
    scenarios: scenarios);

foreach (var step in result.Steps)
{
    Console.WriteLine(
        $"Step {step.StepNumber}: {step.WorkerCount} workers, " +
        $"{step.OverallStatistics.Throughput.Mean:N2} RPS");
}
```

This configures four 15-second steps with 25, 50, 75, and 100 workers. The initial group performs warm-up; subsequent groups are activated during measurement and remain eligible to execute until the end of the run. Steps must be at least five seconds long.

## Results and reports

Both load modes expose structured results, including per-scenario and per-call statistics, execution counts, failure rates, per-second timelines, latency percentiles, completion tails, warnings, and engine diagnostics.

For a constant load result, individual metrics can be accessed directly:

```csharp
var stats = result.OverallStatistics;

Console.WriteLine($"Executions: {stats.TotalCount:N0}");
Console.WriteLine($"Failed:     {stats.FailedCount:N0}");
Console.WriteLine($"RPS:        {stats.Throughput.Mean:N2}");
Console.WriteLine($"P95:        {stats.Latency.P95?.TotalMilliseconds:N3} ms");
```

Example console summary (illustrative values, not benchmark results):

```text
LOAD TEST RESULTS:

OVERALL:
Executions:       12,000
Successful:       12,000
Failed:           0 (0.00%)
RPS (mean):       400.00
Latency mean:     24.500 ms
Latency P50:      24.000 ms
Latency P95:      30.000 ms
Latency P99:      35.000 ms
```

The full output also includes additional percentiles, scenario and measured call statistics, and diagnostics when applicable. HTML reports are self-contained and can be opened locally in a browser.

### Run options

| Parameter | Default | Description |
| --- | --- | --- |
| `workingDirectory` | `null` | Directory for temporary measurements, reports, and diagnostic logs. |
| `consoleOutput` | `true` | Enables console progress and results. |
| `generateHtmlReport` | `true` | Saves an HTML report. |
| `validateMeasurementData` | `true` | Verifies the exact expected byte length of each measurement segment. |
| `cancellationToken` | `default` | Requests cancellation of scheduling and processing. |

The default working directory is `loadtest_engine` under `Environment.SpecialFolder.LocalApplicationData`. Use a dedicated directory: existing files matching `load_test_*_*.bin` are removed at startup. Temporary measurement files are also removed on a best-effort basis at the end of a run. HTML reports are retained; diagnostic logs older than 30 days are eligible for cleanup.

Subscribe to `LoadTestRunner.ProgressChanged` for programmatic progress notifications, including when console output is disabled. Keep subscribers short and unsubscribe when they are no longer needed.

## Measurement semantics

- Warm-up executions are not recorded.
- Each worker executes a scenario to completion before scheduling its next scenario. Throughput reflects completed operations under the configured worker load, rather than a fixed request arrival rate.
- Throughput, latency, and failure rates describe operations completed within the applicable measurement window. Operations that complete at or after its end are reported separately in the completion tail.
- In stepped tests, measurements are attributed to a step by their start time. Late completions do not inflate that step's normal throughput or latency distribution.
- Overall scenario statistics exclude nested measured calls, which are reported separately.
- Exceptions escaping a scenario handler during measurement are recorded as failures. Measured calls record their exceptions independently and rethrow them. Protocol-specific failures must be surfaced by the handler; for example, use `EnsureSuccessStatusCode()` when working with `HttpResponseMessage`.
- Latencies use `Stopwatch` timestamps. Percentiles are approximate histogram estimates. Scalar `TimeSpan` values have 100 ns resolution; `MeanNanoseconds` preserves finer mean precision where available.
- Cancellation is cooperative and does not return partial results. The cancellation token is not automatically passed to scenario handlers; capture and observe it yourself when needed.

## Resource requirements

The engine uses reusable unmanaged measurement buffers and streams measurement segments to disk. This avoids keeping every individual measurement in the managed heap and allows large volumes of data to be processed after a run.

Each measurement occupies 24 bytes on disk. Scenario executions and nested measured calls produce separate records. For example, 100 million records require approximately 2.4 GB of temporary storage, excluding filesystem overhead.

Each collector uses two buffers of 100,000 records, or approximately 4.8 MB of allocated native buffer capacity. The number of collectors is capped at 1,000, so total collector buffer capacity is up to 4.8 GB. Actual process memory also includes the runtime, workers, application state, statistics, and other engine allocations.

For high-throughput tests, use a fast local SSD with sufficient free space and consider Server GC. Review the engine's memory, GC, and disk-write warnings when interpreting results. The supported worker count is not a hardware-independent capacity guarantee.

## Limitations

LoadTest Engine is designed primarily for asynchronous, non-blocking workloads.

CPU-bound or synchronous blocking scenario handlers may occupy ThreadPool threads and reduce actual concurrency. In stepped load tests, this may delay or prevent the activation of additional workers.

Worker counts displayed in results and reports represent the configured load, not observed concurrency. Actual concurrency may be lower without an explicit warning.

Only one load test session may run at a time on the same machine. Always await operations started within a scenario; fire-and-forget measured calls are not supported.

Measurement segment validation detects unexpected file sizes, not arbitrary corruption that preserves the file size. Keep it enabled unless you explicitly accept the risk of undetected record count mismatches.

### Linux native memory retention

On Linux systems using glibc, repeated load test sessions in the same process may result in elevated resident memory (RSS) even after all measurement buffers have been freed. Investigations identified allocator retention rather than a memory leak in the tested scenarios. Reusing buffers within a session reduces allocation churn but does not guarantee that memory is returned to the operating system between sessions.

For applications running many consecutive sessions, setting `MALLOC_MMAP_THRESHOLD_=131072` or `MALLOC_TRIM_THRESHOLD_=131072` in the process environment before startup may reduce retention. These settings affect the entire process; evaluate their impact on your workload. LoadTest Engine does not modify allocator settings.

## Current version

**0.1.0-preview.1** — preview release targeting .NET 10.

## License

MIT.
