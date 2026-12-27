using System.Globalization;
using System.Text.RegularExpressions;

namespace Photon.Core.Metadata;

/// <summary>The capture time of a file as stored in its metadata. Taken is local wall-clock time; Offset is its UTC offset if known.</summary>
public sealed record TimeInfo(DateTime? Taken, TimeSpan? Offset, bool HasOriginal, bool HasDigitized, bool HasModify)
{
    public static readonly TimeInfo Empty = new(null, null, false, false, false);
}

public sealed record MetadataTagChange(string Group, string Name, string OldValue, string NewValue);

/// <summary>The raw tag texts that can give a file's capture time, as read from exiftool or straight from the file header.</summary>
public sealed record SortDateTags
{
    public string? Original { get; init; }
    public string? OffsetOriginal { get; init; }
    public string? KeysCreation { get; init; }
    public string? Creation { get; init; }
    public string? QuickTimeCreate { get; init; }
    public string? Create { get; init; }
    public string? OffsetDigitized { get; init; }
    public string? DateTimeCreated { get; init; }
    public string? SubSecOriginal { get; init; }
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
        if (hours > 14 || minutes > 59 || hours == 14 && minutes != 0) return false;
        offset = new TimeSpan(hours, minutes, 0);
        if (m.Groups[2].Value == "-") offset = -offset;
        return true;
    }

    public static string FormatOffset(TimeSpan offset) =>
        $"{(offset < TimeSpan.Zero ? "-" : "+")}{Math.Abs(offset.Hours):00}:{Math.Abs(offset.Minutes):00}";

    public static string FormatDate(DateTime local) => local.ToString("yyyy:MM:dd HH:mm:ss", CultureInfo.InvariantCulture);

    public static IReadOnlyList<MetadataTagChange> BuildDateChanges(IReadOnlyList<ExifTag> tags, DateTime? taken,
        TimeSpan? previousOffset, TimeSpan newOffset)
    {
        var changes = new List<MetadataTagChange>();
        foreach (var tag in tags)
        {
            if (tag.Group is "File" or "System" or "ExifTool"
                || !tag.Name.Contains("Date", StringComparison.OrdinalIgnoreCase) || tag.Name.Contains("Offset", StringComparison.OrdinalIgnoreCase)
                || !TryParse(tag.Value, out var date, out var embedded) || taken is { } reference && date.Date != reference.Date) continue;

            var oldOffset = embedded ?? FindOffset(tags, tag.Name) ?? previousOffset ?? TimeSpan.Zero;
            var updated = date.Add(newOffset - oldOffset);
            var value = FormatDate(updated) + (embedded is null ? "" : FormatOffset(newOffset));
            if (value != tag.Value) changes.Add(new MetadataTagChange(tag.Group, tag.Name, tag.Value, value));
        }

        foreach (var tag in tags.Where(t => t.Name.StartsWith("OffsetTime", StringComparison.OrdinalIgnoreCase)))
        {
            var value = FormatOffset(newOffset);
            if (tag.Value != value) changes.Add(new MetadataTagChange(tag.Group, tag.Name, tag.Value, value));
        }

        if (!tags.Any(t => t.Name.StartsWith("OffsetTime", StringComparison.OrdinalIgnoreCase)))
            changes.Add(new MetadataTagChange("ExifIFD", "OffsetTimeOriginal", "", FormatOffset(newOffset)));
        return changes;
    }

    public static IReadOnlyList<MetadataTagChange> BuildOffsetChanges(IReadOnlyList<ExifTag> tags, TimeSpan newOffset)
    {
        var value = FormatOffset(newOffset);
        var changes = tags.Where(t => t.Name.StartsWith("OffsetTime", StringComparison.OrdinalIgnoreCase) && t.Value != value)
            .Select(t => new MetadataTagChange(t.Group, t.Name, t.Value, value)).ToList();
        if (changes.Count == 0) changes.Add(new MetadataTagChange("ExifIFD", "OffsetTimeOriginal", "", value));
        return changes;
    }

    public static (DateTimeOffset Date, MetadataTagChange Change) BuildVideoCreationDateChange(IReadOnlyList<ExifTag> tags,
        DateTime taken, TimeSpan? previousOffset, TimeSpan newOffset, bool adjustDate)
    {
        var date = adjustDate ? taken.Add(newOffset - (previousOffset ?? TimeSpan.Zero)) : taken;
        var zonedDate = new DateTimeOffset(date, newOffset);
        var old = tags.FirstOrDefault(t => t.Group.Equals("Keys", StringComparison.OrdinalIgnoreCase)
            && t.Name.Equals("CreationDate", StringComparison.OrdinalIgnoreCase))?.Value ?? "";
        var value = FormatDate(date) + FormatOffset(newOffset);
        return (zonedDate, new MetadataTagChange("Keys", "CreationDate", old, value));
    }

    private static TimeSpan? FindOffset(IReadOnlyList<ExifTag> tags, string dateName)
    {
        var offsetName = dateName switch
        {
            "DateTimeOriginal" => "OffsetTimeOriginal",
            "CreateDate" => "OffsetTimeDigitized",
            "ModifyDate" => "OffsetTime",
            _ => "",
        };
        var text = offsetName.Length == 0 ? null : tags.FirstOrDefault(t => t.Name.Equals(offsetName, StringComparison.OrdinalIgnoreCase))?.Value;
        return TryParseOffset(text, out var offset) ? offset : null;
    }

    /// <summary>
    /// The capture time used to sort files, in UTC. Prefers DateTimeOriginal+OffsetTimeOriginal, Keys:CreationDate, CreationDate,
    /// QuickTime:CreateDate, CreateDate+OffsetTimeDigitized, DateTimeCreated and SubSecDateTimeOriginal, in that order.
    /// A date with no known offset counts as UTC.
    /// </summary>
    public static DateTime? PickSortDate(SortDateTags t) =>
        ToUtc(t.Original, t.OffsetOriginal) ?? ToUtc(t.KeysCreation, null) ?? ToUtc(t.Creation, null)
        ?? ToUtc(t.QuickTimeCreate, t.OffsetDigitized) ?? ToUtc(t.Create, t.OffsetDigitized)
        ?? ToUtc(t.DateTimeCreated, null) ?? ToUtc(t.SubSecOriginal, null);

    /// <summary>Collects the sort-date tags from exiftool output keyed "Group:Name" (as printed with -G1).</summary>
    public static SortDateTags BuildSortTags(IReadOnlyDictionary<string, string> tags)
    {
        string? Exact(string key) => tags.FirstOrDefault(t => t.Key.Equals(key, StringComparison.OrdinalIgnoreCase) && t.Value.Length > 0).Value;
        string? Named(string name, Func<string, bool> group) =>
            tags.FirstOrDefault(t => NameOf(t.Key).Equals(name, StringComparison.OrdinalIgnoreCase) && t.Value.Length > 0
                && group(t.Key.Contains(':') ? t.Key[..t.Key.IndexOf(':')] : "")).Value;
        static bool Movie(string g) => g.Equals("QuickTime", StringComparison.OrdinalIgnoreCase)
            || g.StartsWith("Track", StringComparison.OrdinalIgnoreCase) || g.StartsWith("Media", StringComparison.OrdinalIgnoreCase);

        return new SortDateTags
        {
            Original = Named("DateTimeOriginal", _ => true),
            OffsetOriginal = Named("OffsetTimeOriginal", _ => true),
            KeysCreation = Exact("Keys:CreationDate"),
            Creation = Named("CreationDate", g => !g.Equals("Keys", StringComparison.OrdinalIgnoreCase)),
            QuickTimeCreate = Exact("QuickTime:CreateDate"),
            Create = Named("CreateDate", g => !Movie(g)),
            OffsetDigitized = Named("OffsetTimeDigitized", _ => true),
            DateTimeCreated = Named("DateTimeCreated", _ => true),
            SubSecOriginal = Named("SubSecDateTimeOriginal", _ => true),
        };
    }

    private static DateTime? ToUtc(string? text, string? offsetText)
    {
        if (!TryParse(text, out var local, out var embedded)) return null;
        var offset = embedded;
        if (offset is null && TryParseOffset(offsetText, out var parsed)) offset = parsed;
        try { return new DateTimeOffset(local, offset ?? TimeSpan.Zero).UtcDateTime; }
        catch (ArgumentOutOfRangeException) { return null; }
    }

    /// <summary>Builds a TimeInfo from exiftool tags keyed "Group:Name" (as printed with -G1).</summary>
    public static TimeInfo ReadInfo(IReadOnlyDictionary<string, string> tags)
    {
        string? Find(string name) =>
            tags.FirstOrDefault(t => NameOf(t.Key).Equals(name, StringComparison.OrdinalIgnoreCase) && t.Value.Length > 0).Value;

        DateTime? taken = null;
        TimeSpan? offset = null;
        var keyedCreationDate = tags.FirstOrDefault(t => t.Key.Equals("Keys:CreationDate", StringComparison.OrdinalIgnoreCase)).Value;
        if (TryParse(keyedCreationDate, out var keyDate, out var keyOffset))
        {
            taken = keyDate;
            offset = keyOffset;
        }

        foreach (var name in new[] { "DateTimeOriginal", "CreationDate", "CreateDate" })
        {
            if (taken is not null) break;
            if (!TryParse(Find(name), out var date, out var embedded)) continue;
            taken = date;
            offset = embedded;
            break;
        }

        foreach (var name in new[] { "OffsetTimeOriginal", "OffsetTimeDigitized", "OffsetTime" })
        {
            if (!TryParseOffset(Find(name), out var o)) continue;
            offset ??= o;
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
