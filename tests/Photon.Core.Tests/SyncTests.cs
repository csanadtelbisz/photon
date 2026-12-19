using NetVips;
using Photon.Core.Sync;

namespace Photon.Core.Tests;

public sealed class SyncTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "photon-sync-" + Guid.NewGuid().ToString("N"));
    private readonly string _left;
    private readonly string _right;

    public SyncTests()
    {
        _left = Path.Combine(_root, "left");
        _right = Path.Combine(_root, "right");
        Directory.CreateDirectory(_left);
        Directory.CreateDirectory(_right);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private static Image Gradient(int size)
    {
        // A deterministic colour image: horizontal + vertical ramps across three bands.
        using var g = Image.Xyz(size, size);
        var x = g[0] * (255.0 / size);
        var y = g[1] * (255.0 / size);
        return x.Bandjoin(new[] { y, (x + y) / 2 }).Cast(Enums.BandFormat.Uchar);
    }

    private static void Save(string path, Image img) => img.WriteToFile(path);

    private SyncCategory Classify(string name)
    {
        var pairs = new FolderComparer(parallelism: 1).Compare(_left, _right, recurse: false);
        return pairs.Single(p => p.RelativePath == name).Category;
    }

    [Fact]
    public void OnlyLeft()
    {
        using (var g = Gradient(16)) Save(Path.Combine(_left, "a.png"), g);
        var pairs = new FolderComparer().Compare(_left, _right, recurse: false);
        var pair = Assert.Single(pairs);
        Assert.Equal(SyncCategory.OnlyLeft, pair.Category);
        Assert.True(pair.HasLeft);
        Assert.False(pair.HasRight);
    }

    [Fact]
    public void OnlyRight()
    {
        using (var g = Gradient(16)) Save(Path.Combine(_right, "b.png"), g);
        Assert.Equal(SyncCategory.OnlyRight, Classify("b.png"));
    }

    [Fact]
    public void EqualWhenBytesIdentical()
    {
        using (var g = Gradient(16)) Save(Path.Combine(_left, "c.png"), g);
        File.Copy(Path.Combine(_left, "c.png"), Path.Combine(_right, "c.png"));
        Assert.Equal(SyncCategory.Equal, Classify("c.png"));
    }

    [Fact]
    public void SamePixelsDifferentMetadata()
    {
        // Same decoded pixels, different bytes: re-encode the same PNG at a different
        // zlib compression level so the file bytes differ while pixels stay identical.
        using var g = Gradient(16);
        g.Pngsave(Path.Combine(_left, "d.png"), compression: 0);
        g.Pngsave(Path.Combine(_right, "d.png"), compression: 9);

        Assert.NotEqual(
            new FileInfo(Path.Combine(_left, "d.png")).Length,
            new FileInfo(Path.Combine(_right, "d.png")).Length);
        Assert.Equal(SyncCategory.SameImageDifferentMetadata, Classify("d.png"));
    }

    [Fact]
    public void DifferentCompression()
    {
        // Same source saved as JPEG at two qualities: visually equal, different encoding.
        using var g = Gradient(64);
        g.Jpegsave(Path.Combine(_left, "e.jpg"), q: 92);
        g.Jpegsave(Path.Combine(_right, "e.jpg"), q: 90);
        Assert.Equal(SyncCategory.SameImageDifferentCompression, Classify("e.jpg"));
    }

    [Fact]
    public void DifferentImage()
    {
        using (var a = Gradient(32)) Save(Path.Combine(_left, "f.png"), a);
        using (var b = (Image.Black(32, 32) + 128).Cast(Enums.BandFormat.Uchar)) Save(Path.Combine(_right, "f.png"), b);
        Assert.Equal(SyncCategory.Different, Classify("f.png"));
    }

    [Fact]
    public void RecurseMatchesByRelativePath()
    {
        var subL = Path.Combine(_left, "sub");
        var subR = Path.Combine(_right, "sub");
        Directory.CreateDirectory(subL);
        Directory.CreateDirectory(subR);
        using (var g = Gradient(16)) Save(Path.Combine(subL, "g.png"), g);
        File.Copy(Path.Combine(subL, "g.png"), Path.Combine(subR, "g.png"));

        var flat = new FolderComparer().Compare(_left, _right, recurse: false);
        Assert.Empty(flat);

        var deep = new FolderComparer().Compare(_left, _right, recurse: true);
        var pair = Assert.Single(deep);
        Assert.Equal(SyncCategory.Equal, pair.Category);
        Assert.Equal(Path.Combine("sub", "g.png"), pair.RelativePath);
    }
}
