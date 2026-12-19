using Photon.Core.IO;
using Photon.Core.Metadata;

namespace Photon.Core.Tests;

public class ExifFavoritesTests
{
    private static ExifTag T(string name, string value, string group = "ExifIFD") => new(group, name, value);

    [Fact]
    public void DateTakenIncludesTimezoneOffset()
    {
        var tags = new[] { T("DateTimeOriginal", "2016:08:03 12:54:33"), T("OffsetTimeOriginal", "+02:00") };
        var result = ExifFavorites.Resolve(ExifFavorites.Defaults, tags);
        Assert.Contains(("Date taken", "2016:08:03 12:54:33 +02:00"), result);
    }

    [Fact]
    public void VideoFavoritesResolveDurationAndFrameRate()
    {
        var tags = new[]
        {
            T("Duration", "15.35 s", "QuickTime"),
            T("ImageSize", "1920x1080", "Composite"),
            T("VideoFrameRate", "30", "QuickTime"),
            T("AvgBitrate", "20.2 Mbps", "Composite"),
        };
        var result = ExifFavorites.Resolve(ExifFavorites.VideoDefaults, tags);
        Assert.Contains(("Duration", "15.35 s"), result);
        Assert.Contains(("Resolution", "1920x1080"), result);
        Assert.Contains(("Frame rate", "30"), result);
        Assert.Contains(("Bitrate", "20.2 Mbps"), result);
    }

    [Fact]
    public void DateTakenWithoutOffsetStillResolves()
    {
        var result = ExifFavorites.Resolve(ExifFavorites.Defaults, [T("DateTimeOriginal", "2016:08:03 12:54:33")]);
        Assert.Contains(("Date taken", "2016:08:03 12:54:33"), result);
    }

    [Fact]
    public void FallsBackToNextAlternative()
    {
        var result = ExifFavorites.Resolve(["35mm equivalent=FocalLengthIn35mmFormat|FocalLength35efl"], [T("FocalLength35efl", "40 mm", "Composite")]);
        Assert.Equal([("35mm equivalent", "40 mm")], result);
    }

    [Fact]
    public void MissingTagsAreSkippedAndOrderIsKept()
    {
        var tags = new[] { T("Model", "NX5", "IFD0"), T("Make", "SAMSUNG", "IFD0") };
        var result = ExifFavorites.Resolve(["Camera make=Make", "Camera model=Model", "ISO=ISO"], tags);
        Assert.Equal([("Camera make", "SAMSUNG"), ("Camera model", "NX5")], result);
    }
}

public class NaturalComparerTests
{
    [Theory]
    [InlineData("IMG_2.jpg", "IMG_10.jpg", -1)]
    [InlineData("a10", "a10", 0)]
    [InlineData("B1", "a1", 1)]
    public void ComparesNumbersByValue(string a, string b, int expected) =>
        Assert.Equal(expected, Math.Sign(NaturalComparer.Instance.Compare(a, b)));
}
