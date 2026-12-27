using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using Photon.Core.IO;

namespace Photon.Core.Metadata;

/// <summary>
/// Reads the capture time straight from the file header without exiftool: Exif in JPEG, TIFF-based raw and HEIF files,
/// and the movie header or Apple creation date in MP4/MOV files. It is a best-effort preview of what exiftool will
/// report, so a file it does not understand simply has no date.
/// </summary>
public static class FastDateReader
{
    private const int MaxBlock = 16 * 1024 * 1024;

    public static Dictionary<string, DateTime> ReadAll(IReadOnlyList<string> paths, CancellationToken ct = default)
    {
        var found = new ConcurrentDictionary<string, DateTime>(PathKey.Comparer);
        Parallel.ForEach(paths, new ParallelOptions
        {
            MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount, 2, 8),
            CancellationToken = ct,
        }, path =>
        {
            if (TryRead(path) is { } date) found[path] = date;
        });
        return new Dictionary<string, DateTime>(found, PathKey.Comparer);
    }

    /// <summary>The capture time in UTC, or null when the header has none we can read.</summary>
    public static DateTime? TryRead(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 4096);
            return Read(stream) is { } tags ? ExifTime.PickSortDate(tags) : null;
        }
        catch
        {
            return null;
        }
    }

    public static SortDateTags? Read(Stream stream)
    {
        var head = ReadAt(stream, 0, 12);
        if (head is null) return null;
        if (head[0] == 0xFF && head[1] == 0xD8) return ReadJpeg(stream);
        if (Tiff.Open(stream, 0) is { } tiff) return ReadExifDates(tiff);
        if (head[4] == 'f' && head[5] == 't' && head[6] == 'y' && head[7] == 'p')
        {
            var brand = Encoding.ASCII.GetString(head, 8, 4);
            return brand is "heic" or "heix" or "heim" or "heis" or "hevc" or "hevx" or "mif1" or "msf1" or "avif"
                ? ReadHeif(stream)
                : ReadQuickTime(stream);
        }

        return null;
    }

    private static SortDateTags? ReadJpeg(Stream stream)
    {
        long position = 2;
        for (var segments = 0; segments < 24; segments++)
        {
            var header = ReadAt(stream, position, 4);
            if (header is null || header.Length < 4 || header[0] != 0xFF) return null;
            var marker = header[1];
            if (marker is 0xDA or 0xD9) return null;
            if (marker == 0xFF) { position++; continue; }
            if (marker is 0x01 or >= 0xD0 and <= 0xD7) { position += 2; continue; }

            var length = header[2] << 8 | header[3];
            if (length < 2) return null;
            if (marker == 0xE1 && length > 8)
            {
                var id = ReadAt(stream, position + 4, 6);
                if (id is not null && id[0] == 'E' && id[1] == 'x' && id[2] == 'i' && id[3] == 'f' && id[4] == 0 && id[5] == 0)
                {
                    var data = ReadAt(stream, position + 10, length - 8);
                    return data is null ? null : ReadExifDates(Tiff.Open(new MemoryStream(data), 0));
                }
            }

            position += 2 + length;
        }

        return null;
    }

    private static SortDateTags? ReadExifDates(Tiff? tiff)
    {
        if (tiff is null) return null;
        long? exifIfd = null;
        foreach (var entry in tiff.Entries(tiff.FirstIfd))
            if (entry.Tag == 0x8769) exifIfd = tiff.U32(entry.Position + 8);
        if (exifIfd is null) return null;

        string? original = null, offsetOriginal = null, digitized = null, offsetDigitized = null;
        foreach (var entry in tiff.Entries(exifIfd.Value))
        {
            switch (entry.Tag)
            {
                case 0x9003: original = tiff.Ascii(entry); break;
                case 0x9004: digitized = tiff.Ascii(entry); break;
                case 0x9011: offsetOriginal = tiff.Ascii(entry); break;
                case 0x9012: offsetDigitized = tiff.Ascii(entry); break;
            }
        }

        return new SortDateTags
        {
            Original = original,
            OffsetOriginal = offsetOriginal,
            Create = digitized,
            OffsetDigitized = offsetDigitized,
        };
    }

    private static SortDateTags? ReadHeif(Stream stream)
    {
        var meta = FindTopLevelBox(stream, "meta");
        if (meta is null) return null;
        var data = ReadAt(stream, meta.Value.Start, (int)meta.Value.Size);
        if (data is null || data.Length < 8) return null;

        var exifItem = -1L;
        foreach (var box in Children(data, 4, data.Length))
        {
            if (box.Type != "iinf") continue;
            var version = data[box.Start];
            var cursor = box.Start + 4 + (version == 0 ? 2 : 4);
            foreach (var infe in Children(data, cursor, box.End))
            {
                if (infe.Type != "infe" || data[infe.Start] < 2) continue;
                var p = infe.Start + 4;
                var id = data[infe.Start] == 2 ? BigEndian(data, p, 2) : BigEndian(data, p, 4);
                p += data[infe.Start] == 2 ? 2 : 4;
                p += 2;
                if (p + 4 <= infe.End && data[p] == 'E' && data[p + 1] == 'x' && data[p + 2] == 'i' && data[p + 3] == 'f') exifItem = id;
            }
        }

        if (exifItem < 0) return null;
        foreach (var box in Children(data, 4, data.Length))
        {
            if (box.Type != "iloc") continue;
            var location = FindItemLocation(data, box, exifItem);
            if (location is null) return null;
            var item = ReadAt(stream, location.Value.Offset, (int)Math.Min(location.Value.Length, 4 * 1024 * 1024));
            if (item is null || item.Length < 12) return null;
            return ReadExifDates(Tiff.Open(new MemoryStream(item), 4 + BigEndian(item, 0, 4)));
        }

        return null;
    }

    private static (long Offset, long Length)? FindItemLocation(byte[] data, Box iloc, long itemId)
    {
        var version = data[iloc.Start];
        var p = iloc.Start + 4;
        int offsetSize = data[p] >> 4, lengthSize = data[p] & 15;
        int baseSize = data[p + 1] >> 4, indexSize = version is 1 or 2 ? data[p + 1] & 15 : 0;
        p += 2;
        long count;
        if (version < 2) { count = BigEndian(data, p, 2); p += 2; }
        else { count = BigEndian(data, p, 4); p += 4; }

        for (var i = 0; i < count && p < iloc.End; i++)
        {
            long id;
            if (version < 2) { id = BigEndian(data, p, 2); p += 2; }
            else { id = BigEndian(data, p, 4); p += 4; }
            if (version is 1 or 2) p += 2;
            p += 2;
            var baseOffset = BigEndian(data, p, baseSize);
            p += baseSize;
            var extents = BigEndian(data, p, 2);
            p += 2;
            for (var e = 0; e < extents && p < iloc.End; e++)
            {
                p += indexSize;
                var offset = BigEndian(data, p, offsetSize);
                p += offsetSize;
                var length = BigEndian(data, p, lengthSize);
                p += lengthSize;
                if (id == itemId && e == 0) return (baseOffset + offset, length);
            }
        }

        return null;
    }

    private static SortDateTags? ReadQuickTime(Stream stream)
    {
        var moov = FindTopLevelBox(stream, "moov");
        if (moov is null) return null;
        var data = ReadAt(stream, moov.Value.Start, (int)moov.Value.Size);
        if (data is null) return null;

        string? created = null, keyed = null;
        foreach (var box in Children(data, 0, data.Length))
        {
            if (box.Type == "mvhd" && box.End - box.Start >= 12)
            {
                var seconds = data[box.Start] == 1 && box.End - box.Start >= 20
                    ? BigEndian(data, box.Start + 4, 8)
                    : BigEndian(data, box.Start + 4, 4);
                if (seconds > 0 && seconds < 20_000_000_000)
                    created = new DateTime(1904, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(seconds)
                        .ToString("yyyy:MM:dd HH:mm:ss", CultureInfo.InvariantCulture);
            }
            else if (box.Type == "meta") keyed ??= ReadCreationDateKey(data, box);
        }

        return created is null && keyed is null ? null : new SortDateTags { QuickTimeCreate = created, KeysCreation = keyed };
    }

    private static string? ReadCreationDateKey(byte[] data, Box meta)
    {
        if (meta.End - meta.Start < 12) return null;
        var start = data[meta.Start + 4] == 'h' && data[meta.Start + 5] == 'd' ? meta.Start : meta.Start + 4;
        long keyIndex = -1;
        foreach (var box in Children(data, start, meta.End))
        {
            if (box.Type != "keys") continue;
            var p = box.Start + 4;
            var count = BigEndian(data, p, 4);
            p += 4;
            for (var i = 1; i <= count && p + 8 <= box.End; i++)
            {
                var size = (int)BigEndian(data, p, 4);
                if (size < 8) break;
                if (Encoding.UTF8.GetString(data, p + 8, Math.Min(size - 8, box.End - p - 8)) == "com.apple.quicktime.creationdate")
                {
                    keyIndex = i;
                    break;
                }

                p += size;
            }
        }

        if (keyIndex < 0) return null;
        foreach (var box in Children(data, start, meta.End))
        {
            if (box.Type != "ilst") continue;
            foreach (var item in Children(data, box.Start, box.End))
            {
                if (item.Code != keyIndex) continue;
                foreach (var value in Children(data, item.Start, item.End))
                    if (value.Type == "data" && value.End - value.Start > 8)
                        return Encoding.UTF8.GetString(data, value.Start + 8, value.End - value.Start - 8).TrimEnd('\0');
            }
        }

        return null;
    }

    /// <summary>One box of an ISO/QuickTime file. Start is the first payload byte; Code is the 4-character type as a number.</summary>
    private readonly record struct Box(string Type, long Code, int Start, int End);

    private static IEnumerable<Box> Children(byte[] data, int start, int end)
    {
        var p = start;
        while (p + 8 <= end)
        {
            long size = BigEndian(data, p, 4);
            var headerSize = 8;
            if (size == 1 && p + 16 <= end) { size = BigEndian(data, p + 8, 8); headerSize = 16; }
            else if (size == 0) size = end - p;
            if (size < headerSize || p + size > end) yield break;
            yield return new Box(Encoding.Latin1.GetString(data, p + 4, 4), BigEndian(data, p + 4, 4), p + headerSize, (int)(p + size));
            p += (int)size;
        }
    }

    private static (long Start, long Size)? FindTopLevelBox(Stream stream, string type)
    {
        long position = 0;
        while (position + 8 <= stream.Length)
        {
            var header = ReadAt(stream, position, 16);
            header ??= ReadAt(stream, position, 8);
            if (header is null) return null;
            long size = BigEndian(header, 0, 4);
            var headerSize = 8;
            if (size == 1 && header.Length >= 16) { size = BigEndian(header, 8, 8); headerSize = 16; }
            else if (size == 0) size = stream.Length - position;
            if (size < headerSize) return null;
            if (Encoding.Latin1.GetString(header, 4, 4) == type)
            {
                var payload = size - headerSize;
                return payload is > 0 and <= MaxBlock ? (position + headerSize, payload) : null;
            }

            position += size;
        }

        return null;
    }

    private static long BigEndian(byte[] data, int position, int bytes)
    {
        long value = 0;
        for (var i = 0; i < bytes; i++) value = value << 8 | data[position + i];
        return value;
    }

    private static byte[]? ReadAt(Stream stream, long position, int count)
    {
        if (position < 0 || count <= 0 || position + count > stream.Length)
        {
            if (position < 0 || position >= stream.Length || count <= 0) return null;
            count = (int)(stream.Length - position);
        }

        var buffer = new byte[count];
        stream.Seek(position, SeekOrigin.Begin);
        stream.ReadExactly(buffer);
        return buffer;
    }

    private sealed class Tiff
    {
        private readonly Stream _stream;
        private readonly long _origin;
        private readonly bool _bigEndian;

        private Tiff(Stream stream, long origin, bool bigEndian)
        {
            _stream = stream;
            _origin = origin;
            _bigEndian = bigEndian;
        }

        public readonly record struct Entry(int Tag, int Type, long Count, long Position);

        public long FirstIfd => U32(4);

        public static Tiff? Open(Stream stream, long origin)
        {
            var head = ReadAt(stream, origin, 8);
            if (head is null || head.Length < 8) return null;
            bool big;
            if (head[0] == 'M' && head[1] == 'M') big = true;
            else if (head[0] == 'I' && head[1] == 'I') big = false;
            else return null;
            var magic = big ? head[2] << 8 | head[3] : head[3] << 8 | head[2];
            return magic is 42 or 0x4F52 or 0x5352 or 0x55 ? new Tiff(stream, origin, big) : null;
        }

        public long U32(long position)
        {
            var b = ReadAt(_stream, _origin + position, 4);
            if (b is null || b.Length < 4) return 0;
            return _bigEndian ? (long)b[0] << 24 | (long)b[1] << 16 | (long)b[2] << 8 | b[3]
                : (long)b[3] << 24 | (long)b[2] << 16 | (long)b[1] << 8 | b[0];
        }

        private int U16(long position)
        {
            var b = ReadAt(_stream, _origin + position, 2);
            if (b is null || b.Length < 2) return 0;
            return _bigEndian ? b[0] << 8 | b[1] : b[1] << 8 | b[0];
        }

        public IEnumerable<Entry> Entries(long ifd)
        {
            if (ifd < 8) yield break;
            var count = Math.Min(U16(ifd), 512);
            for (var i = 0; i < count; i++)
            {
                var position = ifd + 2 + i * 12L;
                yield return new Entry(U16(position), U16(position + 2), U32(position + 4), position);
            }
        }

        public string? Ascii(Entry entry)
        {
            if (entry.Type != 2 || entry.Count is < 1 or > 64) return null;
            var at = entry.Count <= 4 ? entry.Position + 8 : U32(entry.Position + 8);
            var bytes = ReadAt(_stream, _origin + at, (int)entry.Count);
            if (bytes is null) return null;
            var end = Array.IndexOf(bytes, (byte)0);
            return Encoding.ASCII.GetString(bytes, 0, end < 0 ? bytes.Length : end);
        }
    }
}
