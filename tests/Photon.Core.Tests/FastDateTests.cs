using System.Text;
using Photon.Core.Metadata;

namespace Photon.Core.Tests;

public class FastDateTests
{
    private static byte[] ExifTiff(string original, string? offset)
    {
        var data = new List<byte>();
        void U16(int v) { data.Add((byte)v); data.Add((byte)(v >> 8)); }
        void U32(int v) { U16(v & 0xFFFF); U16(v >> 16); }
        void Entry(int tag, int type, int count, int value) { U16(tag); U16(type); U32(count); U32(value); }

        var entries = offset is null ? 1 : 2;
        var exifIfd = 8 + 2 + 12 + 4;
        var originalAt = exifIfd + 2 + entries * 12 + 4;
        var offsetAt = originalAt + 20;

        data.AddRange("II"u8.ToArray());
        U16(42);
        U32(8);
        U16(1);
        Entry(0x8769, 4, 1, exifIfd);
        U32(0);
        U16(entries);
        Entry(0x9003, 2, 20, originalAt);
        if (offset is not null) Entry(0x9011, 2, 7, offsetAt);
        U32(0);
        data.AddRange(Encoding.ASCII.GetBytes(original + "\0"));
        if (offset is not null) data.AddRange(Encoding.ASCII.GetBytes(offset + "\0"));
        return [.. data];
    }

    private static Stream Jpeg(string original, string? offset)
    {
        var tiff = ExifTiff(original, offset);
        var payload = Encoding.ASCII.GetBytes("Exif\0\0").Concat(tiff).ToArray();
        var length = payload.Length + 2;
        var file = new List<byte> { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x04, 0x00, 0x00, 0xFF, 0xE1, (byte)(length >> 8), (byte)length };
        file.AddRange(payload);
        file.AddRange([0xFF, 0xD9]);
        return new MemoryStream([.. file]);
    }

    [Fact]
    public void JpegDateIncludesTheStoredOffset()
    {
        var tags = FastDateReader.Read(Jpeg("2026:07:16 17:24:58", "+05:00"));
        Assert.NotNull(tags);
        Assert.Equal(new DateTime(2026, 7, 16, 12, 24, 58, DateTimeKind.Utc), ExifTime.PickSortDate(tags!));
    }

    [Fact]
    public void JpegWithoutOffsetCountsAsUtc()
    {
        var tags = FastDateReader.Read(Jpeg("2026:07:16 17:24:58", null));
        Assert.Equal(new DateTime(2026, 7, 16, 17, 24, 58, DateTimeKind.Utc), ExifTime.PickSortDate(tags!));
    }

    [Fact]
    public void QuickTimeMovieHeaderGivesUtcCreationTime()
    {
        var seconds = (long)(new DateTime(2026, 7, 16, 12, 0, 0, DateTimeKind.Utc) - new DateTime(1904, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
        var mvhd = new List<byte>();
        mvhd.AddRange([0, 0, 0, 24]);
        mvhd.AddRange("mvhd"u8.ToArray());
        mvhd.AddRange([0, 0, 0, 0]);
        mvhd.AddRange([(byte)(seconds >> 24), (byte)(seconds >> 16), (byte)(seconds >> 8), (byte)seconds]);
        mvhd.AddRange(new byte[8]);
        var moov = new List<byte> { 0, 0, 0, (byte)(8 + mvhd.Count) };
        moov.AddRange("moov"u8.ToArray());
        moov.AddRange(mvhd);
        var file = new List<byte> { 0, 0, 0, 16 };
        file.AddRange("ftypmp42"u8.ToArray());
        file.AddRange([0, 0, 0, 0]);
        file.AddRange(moov);

        var tags = FastDateReader.Read(new MemoryStream([.. file]));
        Assert.Equal(new DateTime(2026, 7, 16, 12, 0, 0, DateTimeKind.Utc), ExifTime.PickSortDate(tags!));
    }

    [Fact]
    public void TagsAreTriedInThePreferredOrder()
    {
        var all = new SortDateTags
        {
            Original = "2026:01:01 10:00:00", OffsetOriginal = "+01:00",
            KeysCreation = "2026-02-02T10:00:00+0100", Creation = "2026:03:03 10:00:00",
            QuickTimeCreate = "2026:04:04 10:00:00", Create = "2026:05:05 10:00:00", OffsetDigitized = "+02:00",
        };
        Assert.Equal(new DateTime(2026, 1, 1, 9, 0, 0, DateTimeKind.Utc), ExifTime.PickSortDate(all));
        Assert.Equal(new DateTime(2026, 2, 2, 9, 0, 0, DateTimeKind.Utc), ExifTime.PickSortDate(all with { Original = null }));
        Assert.Equal(new DateTime(2026, 3, 3, 10, 0, 0, DateTimeKind.Utc), ExifTime.PickSortDate(all with { Original = null, KeysCreation = null }));
        Assert.Equal(new DateTime(2026, 4, 4, 8, 0, 0, DateTimeKind.Utc),
            ExifTime.PickSortDate(all with { Original = null, KeysCreation = null, Creation = null }));
        Assert.Equal(new DateTime(2026, 5, 5, 8, 0, 0, DateTimeKind.Utc),
            ExifTime.PickSortDate(all with { Original = null, KeysCreation = null, Creation = null, QuickTimeCreate = null }));
    }

    [Fact]
    public void ExiftoolTagsFollowTheSameOrder()
    {
        var tags = new Dictionary<string, string>
        {
            ["Keys:CreationDate"] = "2026-02-02T10:00:00+0100",
            ["QuickTime:CreateDate"] = "2026:04:04 10:00:00",
            ["Track1:CreateDate"] = "2026:06:06 10:00:00",
        };
        Assert.Equal(new DateTime(2026, 2, 2, 9, 0, 0, DateTimeKind.Utc), ExifTime.PickSortDate(ExifTime.BuildSortTags(tags)));
        tags.Remove("Keys:CreationDate");
        Assert.Equal(new DateTime(2026, 4, 4, 10, 0, 0, DateTimeKind.Utc), ExifTime.PickSortDate(ExifTime.BuildSortTags(tags)));
    }
}
