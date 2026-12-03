namespace QbtAutoUpdate.Core;

/// <summary>
/// Keeps two updates of the same user from running at once (DECISIONS D-46). A file opened without
/// sharing in the user's own folder, rather than a named mutex: a mutex belongs to the thread that took
/// it, while the update continues on other threads after each await; another account cannot take the
/// file; Windows closes it if the process dies.
/// </summary>
public sealed class UpdateLock : IDisposable
{
    private const int ErrorSharingViolation = 32;
    private const int ErrorLockViolation = 33;

    private readonly FileStream? _file;

    private UpdateLock(FileStream? file) => _file = file;

    /// <summary>The lock, or null when another update of this user holds it.</summary>
    public static UpdateLock? TryAcquire(string path, ILog log)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            return new UpdateLock(new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None));
        }
        catch (IOException ex) when ((ex.HResult & 0xFFFF) is ErrorSharingViolation or ErrorLockViolation)
        {
            log.Info($"Another update holds {path}.");
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Not worth blocking every update for: the lock only prevents a rare collision.
            log.Warn($"Could not take the update lock {path}; going on without it: {ex.Message}");
            return new UpdateLock(null);
        }
    }

    public void Dispose() => _file?.Dispose();
}
