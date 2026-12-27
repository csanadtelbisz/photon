using System.Globalization;
using System.Text.RegularExpressions;

namespace Photon.Core.Metadata;

public static partial class MetadataValueFormatter
{
    public static readonly string[] GpsFormats =
    [
        "48.858370, -2.294481",
        "48.858370N, 2.294481W",
        "48° 51' 30.1\" N 2° 17' 40.1\" W",
        "48° 51.502' N 2° 17.669' W",
    ];

    [GeneratedRegex(@"^\s*(?<v>[+-]?\d+(?:\.\d+)?)\s*(?<ref>[NSEW])?\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex DecimalCoordinate();

    [GeneratedRegex(@"^\s*(?<deg>\d+(?:\.\d+)?)\s*(?:deg|°)\s*(?:(?<min>\d+(?:\.\d+)?)\s*['′]\s*)?(?:(?<sec>\d+(?:\.\d+)?)\s*[""″]\s*)?(?<ref>[NSEW])?\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex DmsCoordinate();

    [GeneratedRegex(@"^\s*(?<lat>.+?)\s*,\s*(?<lon>.+?)\s*$")]
    private static partial Regex Position();

    private static readonly string[] DateInputs =
    [
        "yyyy:MM:dd HH:mm:ss", "yyyy:MM:dd HH:mm:ss.FFFFFFF", "yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd HH:mm:ss.FFFFFFF",
        "yyyy-MM-dd'T'HH:mm:ss", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF", "yyyy-MM-dd'T'HH:mm:ssK",
        "yyyy:MM:dd", "yyyy-MM-dd",
    ];

    public static string FormatTag(ExifTag tag, string timestampFormat, string gpsFormat)
    {
        if (tag.Name.Equals("GPSPosition", StringComparison.OrdinalIgnoreCase) && TryParsePosition(tag.Value, out var lat, out var lon))
            return FormatGps(lat, lon, gpsFormat);

        if ((tag.Name.Contains("Latitude", StringComparison.OrdinalIgnoreCase) || tag.Name.Contains("Longitude", StringComparison.OrdinalIgnoreCase))
            && TryParseCoordinate(tag.Value, out var coordinate))
            return FormatCoordinate(coordinate, tag.Name.Contains("Latitude", StringComparison.OrdinalIgnoreCase), gpsFormat);

        if (tag.Name.Contains("Date", StringComparison.OrdinalIgnoreCase) && TryParseDate(tag.Value, out var date, out var offset))
        {
            try
            {
                var template = offset is null ? timestampFormat.Replace("zzz", "", StringComparison.Ordinal) : timestampFormat;
                return offset is null
                    ? date.ToString(template.Trim(), CultureInfo.InvariantCulture).Trim()
                    : new DateTimeOffset(date, offset.Value).ToString(template, CultureInfo.InvariantCulture);
            }
            catch (FormatException)
            {
            }
        }

        return tag.Value;
    }

    public static bool TryParsePosition(string text, out double latitude, out double longitude)
    {
        latitude = longitude = default;
        var m = Position().Match(text);
        return m.Success && TryParseCoordinate(m.Groups["lat"].Value, out latitude)
            && TryParseCoordinate(m.Groups["lon"].Value, out longitude);
    }

    public static bool TryGetPosition(IEnumerable<ExifTag> tags, out double latitude, out double longitude)
    {
        latitude = longitude = default;
        var position = tags.FirstOrDefault(t => t.Name.Equals("GPSPosition", StringComparison.OrdinalIgnoreCase));
        if (position is not null && TryParsePosition(position.Value, out latitude, out longitude)) return true;
        var lat = tags.FirstOrDefault(t => t.Name.Equals("GPSLatitude", StringComparison.OrdinalIgnoreCase));
        var lon = tags.FirstOrDefault(t => t.Name.Equals("GPSLongitude", StringComparison.OrdinalIgnoreCase));
        if (lat is null || lon is null) return false;
        var latRef = tags.FirstOrDefault(t => t.Name.Equals("GPSLatitudeRef", StringComparison.OrdinalIgnoreCase))?.Value;
        var lonRef = tags.FirstOrDefault(t => t.Name.Equals("GPSLongitudeRef", StringComparison.OrdinalIgnoreCase))?.Value;
        var latText = WithReference(lat.Value, latRef);
        var lonText = WithReference(lon.Value, lonRef);
        return TryParseCoordinate(latText, out latitude) && TryParseCoordinate(lonText, out longitude)
            && Math.Abs(latitude) <= 90 && Math.Abs(longitude) <= 180;
    }

    private static string WithReference(string coordinate, string? reference) =>
        string.IsNullOrWhiteSpace(reference) || coordinate.TrimEnd().EndsWith(reference.Trim(), StringComparison.OrdinalIgnoreCase)
            ? coordinate : coordinate + " " + reference.Trim();

    public static string FormatGps(double latitude, double longitude, string format) =>
        $"{FormatCoordinate(latitude, true, format)}, {FormatCoordinate(longitude, false, format)}";

    private static string FormatCoordinate(double value, bool latitude, string format)
    {
        var absolute = Math.Abs(value);
        var reference = latitude ? (value < 0 ? "S" : "N") : (value < 0 ? "W" : "E");
        var degrees = Math.Floor(absolute);
        var minutesTotal = (absolute - degrees) * 60;
        var minutes = Math.Floor(minutesTotal);
        var seconds = (minutesTotal - minutes) * 60;
        return format switch
        {
            "48.858370, -2.294481" => value.ToString("0.000000", CultureInfo.InvariantCulture),
            "48.858370N, 2.294481W" => absolute.ToString("0.000000", CultureInfo.InvariantCulture) + reference,
            "48° 51' 30.1\" N 2° 17' 40.1\" W" => $"{degrees:0}° {minutes:00}' {seconds:00.0}\" {reference}",
            "48° 51.502' N 2° 17.669' W" => $"{degrees:0}° {minutesTotal:00.000}' {reference}",
            _ => value.ToString("0.000000", CultureInfo.InvariantCulture),
        };
    }

    public static bool TryParseCoordinate(string text, out double value)
    {
        value = default;
        var m = DecimalCoordinate().Match(text);
        if (m.Success && double.TryParse(m.Groups["v"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
        {
            var reference = m.Groups["ref"].Value.ToUpperInvariant();
            if (reference is "S" or "W") value = -Math.Abs(value);
            return true;
        }

        m = DmsCoordinate().Match(text);
        if (!m.Success || !double.TryParse(m.Groups["deg"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var degrees)) return false;
        double.TryParse(m.Groups["min"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var minutes);
        double.TryParse(m.Groups["sec"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds);
        value = degrees + minutes / 60 + seconds / 3600;
        if (m.Groups["ref"].Value.ToUpperInvariant() is "S" or "W") value = -value;
        return true;
    }

    private static bool TryParseDate(string text, out DateTime date, out TimeSpan? offset)
    {
        if (ExifTime.TryParse(text, out date, out offset)) return true;
        offset = null;
        return DateTime.TryParseExact(text.Trim(), DateInputs, CultureInfo.InvariantCulture,
            DateTimeStyles.AllowWhiteSpaces, out date);
    }
}
