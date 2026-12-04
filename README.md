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

## Current version

**0.1.0-preview.1**

## License

MIT