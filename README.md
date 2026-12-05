# LoadTest Engine

**Precision at scale.**

LoadTest Engine is a high-performance, dependency-free load testing library for .NET, designed with a focus on measurement accuracy, execution efficiency, and scalability.

It combines a simple C# API with an efficient measurement engine capable of collecting and processing large volumes of performance data.

## Key features

- High-performance measurement collection and processing.
- Accurate performance metrics.
- Simple and intuitive C# API.
- No external runtime dependencies.
- Single-assembly distribution.
- Protocol-independent load testing.
- Constant and stepped load testing.
- Weighted scenario execution.
- Individual worker contexts.
- Independent measurement of operations within scenarios.
- Configurable warm-up and measurement phases.
- Real-time execution progress.
- Detailed throughput, latency, and error statistics.
- Garbage collection and load generator diagnostics.
- Console and interactive, self-contained HTML reports.
- Structured test results for programmatic analysis.

## Supported platforms

- .NET 10

## Limitations

LoadTest Engine is designed primarily for asynchronous, non-blocking workloads.

CPU-bound or synchronous blocking scenario handlers may occupy ThreadPool threads and reduce actual concurrency. In stepped load tests, this may delay or prevent the activation of additional workers.

Worker counts displayed in results and reports represent the configured load, not observed concurrency. Actual concurrency may be lower without an explicit warning.

### Linux native memory retention

On Linux systems using glibc, repeated load test sessions in the same process may result in elevated resident memory (RSS) even after all measurement buffers have been freed. This is allocator retention rather than a detected memory leak. Reusing buffers within a session reduces allocation churn but does not guarantee that memory is returned to the operating system between sessions.

For applications running many consecutive sessions, setting `MALLOC_MMAP_THRESHOLD_=131072` or `MALLOC_TRIM_THRESHOLD_=131072` in the process environment before startup may reduce retention. These settings affect the entire process; evaluate their impact on your workload. LoadTest Engine does not modify allocator settings.

## Current version

**0.1.0-preview.1**

## License

MIT