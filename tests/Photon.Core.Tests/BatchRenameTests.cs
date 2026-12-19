using Photon.Core.Tools;

namespace Photon.Core.Tests;

public class BatchRenameTests
{
    private static string[] Names(params string[] names) => names;

    private static IReadOnlyList<string> NewNames(IReadOnlyList<string> originals, string template, IReadOnlyCollection<string>? existing = null) =>
        [.. BatchRename.Plan(originals, template, existing).Select(r => r.NewName)];

    [Fact]
    public void N_UsesWholeOriginalNameWithExtension()
    {
        var r = BatchRename.Plan(Names("a.jpg", "b.png"), "[N]");
        Assert.Equal("a.jpg", r[0].NewName);
        Assert.Equal("b.png", r[1].NewName);
        Assert.All(r, x => Assert.False(x.HasError));
        Assert.All(r, x => Assert.False(x.Changed)); // no-op
    }

    [Fact]
    public void LiteralTextIsKept()
    {
        var r = BatchRename.Plan(Names("a.jpg"), "pre_[N]_post");
        Assert.Equal("pre_a.jpg_post", r[0].NewName);
    }

    [Theory]
    [InlineData("[N:1-3]", "abc")]      // first three chars
    [InlineData("[N:4-]", "defg.jpg")]  // from 4 to end
    [InlineData("[N:1]", "a")]          // single char
    [InlineData("[N:1-100]", "abcdefg.jpg")] // end clamped
    [InlineData("[N:0-3]", "abc")]      // start clamped to 1
    [InlineData("[N:50]", "")]          // start past end -> empty
    [InlineData("[N:50-60]", "")]       // whole range past end -> empty
    public void N_Range(string template, string expected)
    {
        var r = BatchRename.Plan(Names("abcdefg.jpg"), template);
        Assert.Equal(expected, r[0].NewName);
    }

    [Fact]
    public void C_DefaultDigitsFromCount()
    {
        var originals = Enumerable.Range(1, 12).Select(i => $"f{i}.jpg").ToArray();
        var names = NewNames(originals, "Holiday_[C].jpg");
        Assert.Equal("Holiday_01.jpg", names[0]);
        Assert.Equal("Holiday_12.jpg", names[11]);
    }

    [Fact]
    public void C_DefaultDigitsScalesToThreeForHundreds()
    {
        var originals = Enumerable.Range(1, 124).Select(i => $"f{i}.jpg").ToArray();
        var names = NewNames(originals, "[C]");
        Assert.Equal("001", names[0]);
        Assert.Equal("124", names[123]);
    }

    [Fact]
    public void C_ExplicitDigits()
    {
        var names = NewNames(Names("a", "b", "c"), "[C:3]");
        Assert.Equal(new[] { "001", "002", "003" }, names);
    }

    [Fact]
    public void C_ExplicitDigitsAndStart()
    {
        var names = NewNames(Names("a", "b", "c"), "x[C:3,15]");
        Assert.Equal(new[] { "x015", "x016", "x017" }, names);
    }

    [Fact]
    public void C_StartCanExceedDigitWidth()
    {
        var names = NewNames(Names("a", "b"), "[C:2,99]");
        Assert.Equal(new[] { "99", "100" }, names);
    }

    [Fact]
    public void CombinedTokens()
    {
        var names = NewNames(Names("holiday.jpg", "trip.png"), "[N:1-3]_[C:2].bak");
        Assert.Equal(new[] { "hol_01.bak", "tri_02.bak" }, names);
    }

    [Fact]
    public void EmptyNameIsFlagged()
    {
        var r = BatchRename.Plan(Names("a.jpg"), "");
        Assert.True(r[0].HasError);
        Assert.Equal("", r[0].NewName);
    }

    [Fact]
    public void InvalidCharactersAreFlagged()
    {
        var r = BatchRename.Plan(Names("a.jpg"), "bad<name>.jpg");
        Assert.True(r[0].HasError);
    }

    [Fact]
    public void DuplicateNamesWithinSetAreFlagged()
    {
        var r = BatchRename.Plan(Names("a.jpg", "b.jpg"), "same.jpg");
        Assert.True(r[0].HasError);
        Assert.True(r[1].HasError);
    }

    [Fact]
    public void DuplicateDetectionIsCaseInsensitive()
    {
        var r = BatchRename.Plan(Names("a", "b"), "[N]X"); // "aX" and "bX" distinct
        Assert.All(r, x => Assert.False(x.HasError));

        var r2 = BatchRename.Plan(Names("A.jpg", "a.jpg"), "File.jpg");
        Assert.True(r2[0].HasError);
        Assert.True(r2[1].HasError);
    }

    [Fact]
    public void CollisionWithExistingFileOutsideSetIsFlagged()
    {
        var r = BatchRename.Plan(Names("a.jpg"), "taken.jpg", existingNames: Names("TAKEN.JPG"));
        Assert.True(r[0].HasError);
    }

    [Fact]
    public void RenamingToOwnExistingNameIsNotACollision()
    {
        // original "keep.jpg" maps to "keep.jpg"; it is in existing set but it is the file itself
        var r = BatchRename.Plan(Names("keep.jpg"), "[N]", existingNames: Names("keep.jpg"));
        Assert.False(r[0].HasError);
        Assert.False(r[0].Changed);
    }

    [Fact]
    public void UnknownTokensAreLiteral()
    {
        var r = BatchRename.Plan(Names("a.jpg"), "[X]_[N]");
        Assert.Equal("[X]_a.jpg", r[0].NewName);
    }

    // ---- Execute ----

    private static string MakeTempDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), "PhotonBatchRenameTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    [Fact]
    public void Execute_SimpleRename()
    {
        var dir = MakeTempDir();
        try
        {
            File.WriteAllText(Path.Combine(dir, "a.txt"), "A");
            var failures = BatchRename.Execute([new BatchRename.ExecuteItem(dir, "a.txt", "b.txt")]);
            Assert.Empty(failures);
            Assert.False(File.Exists(Path.Combine(dir, "a.txt")));
            Assert.Equal("A", File.ReadAllText(Path.Combine(dir, "b.txt")));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void Execute_HandlesSwapViaTempNames()
    {
        var dir = MakeTempDir();
        try
        {
            File.WriteAllText(Path.Combine(dir, "a.txt"), "A");
            File.WriteAllText(Path.Combine(dir, "b.txt"), "B");

            var failures = BatchRename.Execute([
                new(dir, "a.txt", "b.txt"),
                new(dir, "b.txt", "a.txt"),
            ]);

            Assert.Empty(failures);
            Assert.Equal("B", File.ReadAllText(Path.Combine(dir, "a.txt")));
            Assert.Equal("A", File.ReadAllText(Path.Combine(dir, "b.txt")));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void Execute_HandlesShiftChain()
    {
        var dir = MakeTempDir();
        try
        {
            File.WriteAllText(Path.Combine(dir, "1.txt"), "1");
            File.WriteAllText(Path.Combine(dir, "2.txt"), "2");
            File.WriteAllText(Path.Combine(dir, "3.txt"), "3");

            // shift each up by one: 1->2, 2->3, 3->4
            var failures = BatchRename.Execute([
                new(dir, "1.txt", "2.txt"),
                new(dir, "2.txt", "3.txt"),
                new(dir, "3.txt", "4.txt"),
            ]);

            Assert.Empty(failures);
            Assert.Equal("1", File.ReadAllText(Path.Combine(dir, "2.txt")));
            Assert.Equal("2", File.ReadAllText(Path.Combine(dir, "3.txt")));
            Assert.Equal("3", File.ReadAllText(Path.Combine(dir, "4.txt")));
            Assert.False(File.Exists(Path.Combine(dir, "1.txt")));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void Execute_NoOpItemsAreSkipped()
    {
        var dir = MakeTempDir();
        try
        {
            File.WriteAllText(Path.Combine(dir, "keep.txt"), "K");
            var failures = BatchRename.Execute([new(dir, "keep.txt", "keep.txt")]);
            Assert.Empty(failures);
            Assert.Equal("K", File.ReadAllText(Path.Combine(dir, "keep.txt")));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void Execute_MissingSourceReportsFailureAndRollsBack()
    {
        var dir = MakeTempDir();
        try
        {
            File.WriteAllText(Path.Combine(dir, "ok.txt"), "OK");

            var failures = BatchRename.Execute([
                new(dir, "ok.txt", "ok2.txt"),
                new(dir, "missing.txt", "whatever.txt"),
            ]);

            Assert.Single(failures);
            Assert.Equal("missing.txt", failures[0].Item.OldName);
            // first move must have been rolled back
            Assert.True(File.Exists(Path.Combine(dir, "ok.txt")));
            Assert.False(File.Exists(Path.Combine(dir, "ok2.txt")));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }
}
