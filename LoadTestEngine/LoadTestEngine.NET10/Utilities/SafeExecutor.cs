namespace LoadTestEngine.Utilities;

internal static class SafeExecutor
{
    internal static void Run(Action action)
    {
        try
        {
            action();
        }
        // Best-effort resource release must not propagate an exception from a finalizer.
        catch
        {
        }
    }
}
