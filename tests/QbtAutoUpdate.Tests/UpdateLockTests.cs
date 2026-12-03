using QbtAutoUpdate.Core;

namespace QbtAutoUpdate.Tests;

public sealed class UpdateLockTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "QbtAutoUpdate.Tests", Guid.NewGuid().ToString("N"));
    private string LockFile => Path.Combine(_dir, "update.lock");

    [Fact]
    public void A_second_update_does_not_get_the_lock_until_the_first_ends()
    {
        using (UpdateLock? first = UpdateLock.TryAcquire(LockFile, new ListLog()))
        {
            Assert.NotNull(first);
            Assert.Null(UpdateLock.TryAcquire(LockFile, new ListLog()));
        }

        using UpdateLock? next = UpdateLock.TryAcquire(LockFile, new ListLog());
        Assert.NotNull(next);
    }

    [Fact]
    public async Task The_lock_can_be_released_from_another_thread()
    {
        // The update awaits with ConfigureAwait(false): it may end on another thread than it started.
        UpdateLock? held = UpdateLock.TryAcquire(LockFile, new ListLog());
        Assert.NotNull(held);
        await Task.Run(held.Dispose, TestContext.Current.CancellationToken);

        using UpdateLock? next = UpdateLock.TryAcquire(LockFile, new ListLog());
        Assert.NotNull(next);
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir))
            Directory.Delete(_dir, recursive: true);
    }
}
