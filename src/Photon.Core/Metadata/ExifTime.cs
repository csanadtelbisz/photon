using System.Globalization;
using System.Text.RegularExpressions;

namespace Photon.Core.Metadata;

/// <summary>The capture time of a file as stored in its metadata. Taken is local wall-clock time; Offset is its UTC offset if known.</summary>
public sealed record TimeInfo(DateTime? Taken, TimeSpan? Offset, bool HasOriginal, bool HasDigitized, bool HasModify)
{
    public static readonly TimeInfo Empty = new(null, null, false, false, false);
}

public static partial class ExifTime
{
    [GeneratedRegex(@"^\s*(\d{4})[:\-](\d{2})[:\-](\d{2})[ T](\d{2}):(\d{2}):(\d{2})(?:\.\d+)?\s*(Z|[+-]\d{2}:?\d{2})?\s*$")]
    private static partial Regex DatePattern();

    [GeneratedRegex(@"^\s*(Z|([+-])(\d{2}):?(\d{2}))\s*$")]
    private static partial Regex OffsetPattern();

    public static bool TryParse(string? text, out DateTime local, out TimeSpan? offset)
    {
        local = default;
        offset = null;
        if (text is null || DatePattern().Match(text) is not { Success: true } m) return false;

        var n = Enumerable.Range(1, 6).Select(i => int.Parse(m.Groups[i].Value, CultureInfo.InvariantCulture)).ToArray();
        try
        {
            local = new DateTime(n[0], n[1], n[2], n[3], n[4], n[5], DateTimeKind.Unspecified);
        }
        catch (ArgumentOutOfRangeException)
        {
            return false;
        }

        if (m.Groups[7].Success && TryParseOffset(m.Groups[7].Value, out var o)) offset = o;
        return true;
    }

    public static bool TryParseOffset(string? text, out TimeSpan offset)
    {
        offset = default;
        if (text is null || OffsetPattern().Match(text) is not { Success: true } m) return false;
        if (m.Groups[1].Value == "Z") return true;

        var hours = int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture);
        var minutes = int.Parse(m.Groups[4].Value, CultureInfo.InvariantCulture);
        if (hours > 14 || minutes > 59) return false;
        offset = new TimeSpan(hours, minutes, 0);
        if (m.Groups[2].Value == "-") offset = -offset;
        return true;
    }

    public static string FormatOffset(TimeSpan offset) =>
        $"{(offset < TimeSpan.Zero ? "-" : "+")}{Math.Abs(offset.Hours):00}:{Math.Abs(offset.Minutes):00}";

    public static string FormatDate(DateTime local) => local.ToString("yyyy:MM:dd HH:mm:ss", CultureInfo.InvariantCulture);

    /// <summary>Builds a TimeInfo from exiftool tags keyed "Group:Name" (as printed with -G1).</summary>
    public static TimeInfo ReadInfo(IReadOnlyDictionary<string, string> tags)
    {
        string? Find(string name) =>
            tags.FirstOrDefault(t => NameOf(t.Key).Equals(name, StringComparison.OrdinalIgnoreCase) && t.Value.Length > 0).Value;

        DateTime? taken = null;
        TimeSpan? offset = null;
        foreach (var name in new[] { "DateTimeOriginal", "CreationDate", "CreateDate" })
        {
            if (!TryParse(Find(name), out var date, out var embedded)) continue;
            taken = date;
            offset = embedded;
            break;
        }

        foreach (var name in new[] { "OffsetTimeOriginal", "OffsetTimeDigitized", "OffsetTime" })
        {
            if (!TryParseOffset(Find(name), out var o)) continue;
            offset = o;
            break;
        }

        return new TimeInfo(taken, offset,
            tags.ContainsKey("ExifIFD:DateTimeOriginal"),
            tags.ContainsKey("ExifIFD:CreateDate"),
            tags.ContainsKey("IFD0:ModifyDate") || tags.ContainsKey("ExifIFD:ModifyDate"));
    }

    /// <summary>Exiftool arguments (without the file name) that store the offset. Empty when the file has no date to attach it to.</summary>
    public static IReadOnlyList<string> BuildWriteArgs(TimeInfo info, TimeSpan offset, bool isVideo)
    {
        if (info.Taken is not { } taken) return [];
        var text = FormatOffset(offset);

        if (isVideo) return [$"-Keys:CreationDate={FormatDate(taken)}{text}"];

        var args = new List<string>();
        if (info.HasOriginal) args.Add($"-OffsetTimeOriginal={text}");
        if (info.HasDigitized) args.Add($"-OffsetTimeDigitized={text}");
        if (info.HasModify) args.Add($"-OffsetTime={text}");
        if (args.Count == 0) args.Add($"-OffsetTimeOriginal={text}");
        return args;
    }

    private static string NameOf(string key)
    {
        var i = key.IndexOf(':');
        return i < 0 ? key : key[(i + 1)..];
    }
}
