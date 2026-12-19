using Photon.Core.Metadata;
using Photon.Core.Sync;

namespace Photon.Core.Tests;

public sealed class CompareTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "photon-cmp-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    [Fact]
    public void ReportsEveryPairOnceWithGrowingProgress()
    {
        var left = Path.Combine(_root, "l");
        var right = Path.Combine(_root, "r");
        Directory.CreateDirectory(left);
        Directory.CreateDirectory(right);
        foreach (var n in new[] { "a.jpg", "b.jpg", "c.jpg" }) File.WriteAllText(Path.Combine(left, n), n);
        File.WriteAllText(Path.Combine(right, "d.jpg"), "d");

        var seen = new List<(string Path, int Done, int Total)>();
        var result = new FolderComparer(parallelism: 1).Compare(left, right, false,
            (p, done, total) => { lock (seen) seen.Add((p.RelativePath, done, total)); });

        Assert.Equal(4, result.Count);
        Assert.Equal(4, seen.Count);
        Assert.All(seen, s => Assert.Equal(4, s.Total));
        Assert.Equal(new[] { 1, 2, 3, 4 }, seen.Select(s => s.Done).OrderBy(x => x));
        Assert.Equal(result.Select(r => r.RelativePath).Order(), seen.Select(s => s.Path).Order());
    }

    [Fact]
    public void MetadataDiffListsChangedAndOneSidedTags()
    {
        ExifTag[] left =
        [
            new("EXIF", "Make", "Canon"),
            new("EXIF", "ISO", "100"),
            new("System", "FileName", "a.jpg"),
        ];
        ExifTag[] right =
        [
            new("EXIF", "Make", "Canon"),
            new("EXIF", "ISO", "200"),
            new("XMP", "Rating", "5"),
            new("System", "FileName", "b.jpg"),
        ];

        var diff = MetadataDiff.Compare(left, right);

        Assert.Equal(["ISO", "Rating", "FileName"], diff.Select(d => d.Name));
        Assert.Equal(("100", "200"), (diff[0].Left, diff[0].Right));
        Assert.Null(diff[1].Left);
        Assert.Equal("5", diff[1].Right);
    }

    [Fact]
    public void MetadataDiffIsEmptyForIdenticalTags()
    {
        ExifTag[] tags = [new("EXIF", "Make", "Canon")];
        Assert.Empty(MetadataDiff.Compare(tags, tags));
    }
}
