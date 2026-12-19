using Photon.Core.IO;

namespace Photon.Core.Sync;

// One matched relative path across the two folders. Either side may be null.
public sealed record SyncPair(string RelativePath, FileEntry? Left, FileEntry? Right, SyncCategory Category)
{
    public bool HasLeft => Left is not null;
    public bool HasRight => Right is not null;
    public string Name => System.IO.Path.GetFileName(RelativePath);
}
