using Photon.Core.Metadata;
using Photon.Core.Tools;

namespace Photon.Core.Tests;

public class TimezoneTests
{
    private static readonly TimeSpan Utc1 = TimeSpan.FromHours(1);
    private static readonly TimeSpan Utc2 = TimeSpan.FromHours(2);
    private static readonly TimeSpan Utc5 = TimeSpan.FromHours(5);

    private static TimezoneBlocks Make(params TimeSpan?[] stored) => new(stored, Utc2);

    [Fact]
    public void BlocksStartWhereTheOffsetChanges()
    {
        var b = Make(Utc1, null, Utc1, Utc5, null, Utc5, Utc1);
        Assert.Equal(3, b.Blocks.Count);
        Assert.Equal([0, 1, 2], b.Blocks[0].Items);
        Assert.Equal([3, 4, 5], b.Blocks[1].Items);
        Assert.Equal([6], b.Blocks[2].Items);
    }

    [Fact]
    public void LeadingFilesWithoutOffsetTakeTheFirstKnownOffset()
    {
        var b = Make(null, null, Utc5);
        Assert.Single(b.Blocks);
        Assert.Equal(Utc5, b.Blocks[0].Offset);
    }

    [Fact]
    public void NoOffsetAnywhereUsesTheFallback()
    {
        var b = Make(null, null);
        Assert.Equal(Utc2, b.Blocks[0].Offset);
        Assert.Equal(TimezoneStatus.Added, b.StatusOf(0));
    }

    [Fact]
    public void StatusComparesStoredAndBlockOffset()
    {
        var b = Make(Utc1, Utc1, null);
        b.Blocks[0].Offset = Utc2;
        Assert.Equal(TimezoneStatus.Different, b.StatusOf(0));
        Assert.Equal(TimezoneStatus.Added, b.StatusOf(2));
        b.Blocks[0].Offset = Utc1;
        Assert.Equal(TimezoneStatus.Same, b.StatusOf(1));
    }

    [Fact]
    public void SplitCreatesABlockWithTheSameOffset()
    {
        var b = Make(Utc1, Utc1, Utc1, Utc1);
        Assert.False(b.CanSplit(0));
        Assert.True(b.Split(2));
        Assert.Equal([0, 1], b.Blocks[0].Items);
        Assert.Equal([2, 3], b.Blocks[1].Items);
        Assert.Equal(Utc1, b.Blocks[1].Offset);
    }

    [Fact]
    public void MoveToNextShiftsTheBoundaryEarlier()
    {
        var b = Make(Utc1, Utc1, Utc1, Utc5, Utc5);
        Assert.True(b.MoveToNext(1));
        Assert.Equal([0], b.Blocks[0].Items);
        Assert.Equal([1, 2, 3, 4], b.Blocks[1].Items);
        Assert.False(b.CanMoveToNext(4));
    }

    [Fact]
    public void LastBlockCannotMoveToANextBlock()
    {
        var b = Make(Utc1, Utc1, Utc5, Utc5);
        Assert.False(b.CanMoveToNext(3));
    }

    [Fact]
    public void DeleteMergesIntoThePreviousBlockButNotTheFirst()
    {
        var b = Make(Utc1, Utc5, Utc5);
        Assert.False(b.Delete(b.Blocks[0]));
        Assert.True(b.Delete(b.Blocks[1]));
        Assert.Single(b.Blocks);
        Assert.Equal([0, 1, 2], b.Blocks[0].Items);
        Assert.Equal(Utc1, b.OffsetOf(2));
    }

    [Fact]
    public void ChangedSkipsFilesThatAlreadyMatchOrCannotBeWritten()
    {
        var b = Make(Utc1, Utc1, null, null);
        var changed = b.Changed(i => i != 3).ToList();
        Assert.Equal([2], changed);
    }

    [Theory]
    [InlineData("2022:02:02 14:20:42", 2022, null)]
    [InlineData("2022:02:02 14:20:42+01:00", 2022, 60)]
    [InlineData("2022:02:02 14:20:42.67-05:00", 2022, -300)]
    [InlineData("2022-02-02T14:20:42Z", 2022, 0)]
    public void ParsesExifDates(string text, int year, int? offsetMinutes)
    {
        Assert.True(ExifTime.TryParse(text, out var date, out var offset));
        Assert.Equal(year, date.Year);
        Assert.Equal(offsetMinutes is { } m ? TimeSpan.FromMinutes(m) : null, offset);
    }

    [Theory]
    [InlineData("0000:00:00 00:00:00")]
    [InlineData("garbage")]
    [InlineData("")]
    public void RejectsInvalidDates(string text) => Assert.False(ExifTime.TryParse(text, out _, out _));

    [Theory]
    [InlineData("+01:00", 60)]
    [InlineData("-05:30", -330)]
    [InlineData("+0530", 330)]
    [InlineData("Z", 0)]
    public void ParsesOffsets(string text, int minutes)
    {
        Assert.True(ExifTime.TryParseOffset(text, out var offset));
        Assert.Equal(TimeSpan.FromMinutes(minutes), offset);
    }

    [Fact]
    public void FormatsOffsets()
    {
        Assert.Equal("+02:00", ExifTime.FormatOffset(TimeSpan.FromHours(2)));
        Assert.Equal("-05:30", ExifTime.FormatOffset(TimeSpan.FromMinutes(-330)));
    }

    [Fact]
    public void ReadsPhotoTimeAndOffset()
    {
        var info = ExifTime.ReadInfo(new Dictionary<string, string>
        {
            ["ExifIFD:DateTimeOriginal"] = "2022:02:01 15:21:26",
            ["ExifIFD:CreateDate"] = "2022:02:01 15:21:26",
            ["IFD0:ModifyDate"] = "2022:02:01 15:21:26",
            ["ExifIFD:OffsetTimeOriginal"] = "+01:00",
        });
        Assert.Equal(new DateTime(2022, 2, 1, 15, 21, 26), info.Taken);
        Assert.Equal(Utc1, info.Offset);
        Assert.True(info.HasOriginal && info.HasDigitized && info.HasModify);
    }

    [Fact]
    public void ReadsVideoCreationDateWithOffset()
    {
        var info = ExifTime.ReadInfo(new Dictionary<string, string>
        {
            ["QuickTime:CreateDate"] = "2022:02:02 13:20:42",
            ["Keys:CreationDate"] = "2022:02:02 14:20:42+01:00",
        });
        Assert.Equal(new DateTime(2022, 2, 2, 14, 20, 42), info.Taken);
        Assert.Equal(Utc1, info.Offset);
    }

    [Fact]
    public void VideoWithoutOffsetUsesCreateDate()
    {
        var info = ExifTime.ReadInfo(new Dictionary<string, string> { ["QuickTime:CreateDate"] = "2022:02:02 14:20:42" });
        Assert.Equal(new DateTime(2022, 2, 2, 14, 20, 42), info.Taken);
        Assert.Null(info.Offset);
    }

    [Fact]
    public void WriteArgsTargetOnlyFieldsThatExist()
    {
        var info = new TimeInfo(new DateTime(2022, 2, 1, 15, 21, 26), null, true, false, true);
        var args = ExifTime.BuildWriteArgs(info, Utc2, isVideo: false);
        Assert.Equal(["-OffsetTimeOriginal=+02:00", "-OffsetTime=+02:00"], args);
    }

    [Fact]
    public void WriteArgsForVideoUseKeysCreationDate()
    {
        var info = new TimeInfo(new DateTime(2022, 2, 2, 14, 20, 42), null, false, false, false);
        Assert.Equal(["-Keys:CreationDate=2022:02:02 14:20:42+02:00"], ExifTime.BuildWriteArgs(info, Utc2, isVideo: true));
    }

    [Fact]
    public void FilesWithoutADateGetNoWriteArgs() =>
        Assert.Empty(ExifTime.BuildWriteArgs(TimeInfo.Empty, Utc2, isVideo: false));
}
