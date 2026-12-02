namespace LoadTestEngine.Results;

/// <summary>
/// Snapshot of the load generator's environment taken before the test starts.
/// This describes the machine running LoadTestEngine, not the tested service.
/// Values that cannot be obtained reliably are left null.
/// </summary>
public sealed class TestEnvironment
{
    /// <summary>Gets the reported operating system description.</summary>
    public string OperatingSystem { get; init; }
    /// <summary>Gets the operating system architecture.</summary>
    public string OSArchitecture { get; init; }
    /// <summary>Gets the load generator process architecture.</summary>
    public string ProcessArchitecture { get; init; }
    /// <summary>Gets the reported .NET runtime description.</summary>
    public string Runtime { get; init; }
    /// <summary>Gets whether server garbage collection is enabled in the load generator process.</summary>
    public bool IsServerGC { get; init; }
    /// <summary>Gets the number of logical processors available to the process.</summary>
    public int LogicalProcessorCount { get; init; }
    /// <summary>Gets the reported processor model, when available.</summary>
    public string CpuModel { get; init; }
    /// <summary>OS-reported CPU frequency, in MHz; not a performance benchmark.</summary>
    public double? CpuFrequencyMHz { get; init; }
    /// <summary>Gets the total physical memory, in bytes, when available.</summary>
    public long? TotalPhysicalMemoryBytes { get; init; }
    /// <summary>Gets the available physical memory at startup, in bytes, when available.</summary>
    public long? AvailablePhysicalMemoryBytes { get; init; }
    /// <summary>Gets the working directory used for measurements and reports.</summary>
    public string StoragePath { get; init; }
    /// <summary>Gets the reported file system of the working directory, when available.</summary>
    public string StorageFileSystem { get; init; }
    /// <summary>OS volume classification (Fixed, Network, etc.), not SSD/HDD speed.</summary>
    public string StorageVolumeType { get; init; }
    /// <summary>Gets the available storage space, in bytes, when available.</summary>
    public long? AvailableStorageBytes { get; init; }
}
