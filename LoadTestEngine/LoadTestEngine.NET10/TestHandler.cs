namespace LoadTestEngine;

/// <summary>Defines an asynchronous load test scenario.</summary>
/// <typeparam name="TWorkerContext">The type of the worker context.</typeparam>
/// <param name="context">Context assigned to the executing worker.</param>
/// <returns>A task representing the entire scenario execution, including all awaited operations.</returns>
/// <remarks>
/// Prefer asynchronous, non-blocking handlers. CPU-bound, blocking, or repeatedly synchronously
/// completing handlers can occupy ThreadPool threads and reduce actual worker concurrency.
/// During measurement, an exception escaping the handler is recorded as a failed scenario execution.
/// </remarks>
public delegate Task TestHandler<TWorkerContext>(TWorkerContext context);
