namespace Photon.Core.IO;

public sealed record FileEntry(string Path, string Name, string Extension, long Length, DateTime Created, DateTime Modified);
