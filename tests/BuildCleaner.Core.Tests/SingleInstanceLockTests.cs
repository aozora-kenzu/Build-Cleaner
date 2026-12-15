using BuildCleaner.Core.Runtime;
using Xunit;

namespace BuildCleaner.Core.Tests;

public sealed class SingleInstanceLockTests
{
    [Fact]
    public void TryAcquire_AllowsOnlyOneInstanceAndReleasesCleanly()
    {
        string mutexName = $"Local\\BuildCleaner.Tests.{Guid.NewGuid():N}";

        using (SingleInstanceLock? first = SingleInstanceLock.TryAcquire(mutexName))
        {
            Assert.NotNull(first);

            using (SingleInstanceLock? second = SingleInstanceLock.TryAcquire(mutexName))
            {
                Assert.Null(second);
            }
        }

        using (SingleInstanceLock? replacement = SingleInstanceLock.TryAcquire(mutexName))
        {
            Assert.NotNull(replacement);
        }
    }
}
