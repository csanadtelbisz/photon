namespace Photon.Core.Sync;

// Plain file copy for synchronization: creates missing sub folders, overwrites,
// and preserves the source's last-write (and creation) time on the destination.
public static class SyncFileOps
{
    public static void Copy(string source, string destination)
    {
        var dir = Path.GetDirectoryName(destination);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        File.Copy(source, destination, overwrite: true);

        try
        {
            var src = new FileInfo(source);
            File.SetLastWriteTimeUtc(destination, src.LastWriteTimeUtc);
            File.SetCreationTimeUtc(destination, src.CreationTimeUtc);
        }
        catch
        {
            // Timestamp preservation is best-effort; the copy itself already succeeded.
        }
    }
}
