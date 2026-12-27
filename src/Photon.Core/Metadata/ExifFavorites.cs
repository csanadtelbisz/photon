namespace Photon.Core.Metadata;

/// <summary>
/// A favorite is written as "Label=Alt1|Alt2|...". Each alternative is a tag name (group ignored);
/// "A+B" joins the values of several tags (only A is required). The first alternative that yields a value wins.
/// </summary>
public static class ExifFavorites
{
    public static readonly string[] Defaults =
    [
        "File name=FileName",
        "Date taken=DateTimeOriginal+OffsetTimeOriginal|Keys:CreationDate|CreationDate|QuickTime:CreateDate+OffsetTimeDigitized|CreateDate+OffsetTimeDigitized|DateTimeCreated|SubSecDateTimeOriginal",
        "GPS=GPSPosition|GPSLatitude+GPSLongitude",
        "Make=Make",
        "Model=Model",
        "Software=Software",
        "Focal length=FocalLength",
        "35mm equivalent=FocalLengthIn35mmFormat|FocalLength35efl",
        "Exposure time=ExposureTime|ShutterSpeed",
        "F number=FNumber|Aperture",
        "ISO=ISO",
        "Exposure bias=ExposureCompensation",
        "Metering mode=MeteringMode",
        "Flash=Flash",
    ];

    /// <summary>Always shown for videos, after the configured favorites.</summary>
    public static readonly string[] VideoDefaults =
    [
        "Duration=Duration|MediaDuration",
        "Resolution=ImageSize",
        "Frame rate=VideoFrameRate",
        "Bitrate=AvgBitrate",
        "Audio=AudioFormat",
    ];

    public static IReadOnlyList<(string Label, string Value)> Resolve(IEnumerable<string> specs, IReadOnlyList<ExifTag> tags,
        Func<ExifTag, string>? format = null)
    {
        var byName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var t in tags)
        {
            if (t.Value.Length == 0) continue;
            var value = format?.Invoke(t) ?? t.Value;
            byName.TryAdd(t.Name, value);
            byName.TryAdd($"{t.Group}:{t.Name}", value);
        }

        var result = new List<(string, string)>();
        foreach (var spec in specs)
        {
            var eq = spec.IndexOf('=');
            var (label, expression) = eq > 0 ? (spec[..eq].Trim(), spec[(eq + 1)..]) : (spec.Trim(), spec);

            foreach (var alternative in expression.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var parts = alternative.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                if (parts.Length == 0 || !byName.TryGetValue(parts[0], out var first)) continue;

                var separator = parts.Length == 2 && parts[0].Contains("Latitude", StringComparison.OrdinalIgnoreCase)
                    && parts[1].Contains("Longitude", StringComparison.OrdinalIgnoreCase) ? ", " : " ";
                var value = string.Join(separator, new[] { first }.Concat(parts.Skip(1).Where(byName.ContainsKey).Select(p => byName[p])));
                result.Add((label, value));
                break;
            }
        }

        return result;
    }
}
