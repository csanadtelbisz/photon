namespace Photon.Core.Sync;

public enum SyncCategory
{
    OnlyLeft,
    OnlyRight,
    Equal,
    SameImageDifferentMetadata,
    SameImageDifferentCompression,
    Different,
}
