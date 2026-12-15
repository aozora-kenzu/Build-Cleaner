namespace BuildCleaner.Core.Runtime;

public sealed class SingleInstanceLock : IDisposable
{
    private readonly Mutex _mutex;
    private bool _disposed;

    private SingleInstanceLock(Mutex mutex)
    {
        _mutex = mutex;
    }

    public static SingleInstanceLock? TryAcquire(string mutexName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(mutexName);

        Mutex mutex = new(initiallyOwned: true, mutexName, out bool createdNew);
        if (!createdNew)
        {
            mutex.Dispose();
            return null;
        }

        return new SingleInstanceLock(mutex);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        try
        {
            _mutex.ReleaseMutex();
        }
        catch (ApplicationException)
        {
        }
        finally
        {
            _mutex.Dispose();
        }
    }
}
