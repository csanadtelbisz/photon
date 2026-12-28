using Photon.Core.Imaging;

namespace Photon.Core.IO;

public static class DirectoryScanner
{
    private static readonly EnumerationOptions Options = new()
    {
        IgnoreInaccessible = true,
        RecurseSubdirectories = false,
        AttributesToSkip = FileAttributes.Hidden | FileAttributes.System,
    };

    private static readonly EnumerationOptions RecursiveOptions = new()
    {
        IgnoreInaccessible = true,
        RecurseSubdirectories = true,
        AttributesToSkip = FileAttributes.Hidden | FileAttributes.System,
    };

    public static List<FileEntry> ScanFiles(string directory, CancellationToken ct = default, bool recursive = false)
    {
        var result = new List<FileEntry>();
        foreach (var f in new DirectoryInfo(directory).EnumerateFiles("*", recursive ? RecursiveOptions : Options))
        {
            ct.ThrowIfCancellationRequested();
            if (!ImageFormats.IsSupported(f.Extension)) continue;
            result.Add(new FileEntry(f.FullName, f.Name, f.Extension, f.Length, f.CreationTime, f.LastWriteTime));
        }

        return result;
    }

    public static List<FileEntry> ScanFolders(string directory, CancellationToken ct = default)
    {
        var result = new List<FileEntry>();
        try
        {
            foreach (var d in new DirectoryInfo(directory).EnumerateDirectories("*", Options))
            {
                ct.ThrowIfCancellationRequested();
                result.Add(new FileEntry(d.FullName, d.Name, "", 0, d.CreationTime, d.LastWriteTime));
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
        }

        result.Sort((a, b) => NaturalComparer.Instance.Compare(a.Name, b.Name));
        return result;
    }

    public static List<string> GetSubdirectories(string directory)
    {
        try
        {
            var dirs = new DirectoryInfo(directory).EnumerateDirectories("*", Options).Select(d => d.FullName).ToList();
            dirs.Sort(NaturalComparer.Instance);
            return dirs;
        }
        catch
        {
            return [];
        }
    }

    public static bool HasSubdirectories(string directory)
    {
        try
        {
            return new DirectoryInfo(directory).EnumerateDirectories("*", Options).Any();
        }
        catch
        {
            return false;
        }
    }
}
