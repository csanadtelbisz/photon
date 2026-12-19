namespace Photon.Core.Metadata;

public sealed record MetadataDiffEntry(string Group, string Name, string? Left, string? Right);

public static class MetadataDiff
{
    private static readonly string[] LowPriorityGroups = ["System", "File", "ExifTool"];

    // Tags whose value differs, or that exist on one side only. File-system groups come last.
    public static IReadOnlyList<MetadataDiffEntry> Compare(IReadOnlyList<ExifTag> left, IReadOnlyList<ExifTag> right)
    {
        var l = Index(left);
        var r = Index(right);

        var keys = new List<(string Group, string Name)>();
        keys.AddRange(l.Keys);
        keys.AddRange(r.Keys.Where(k => !l.ContainsKey(k)));

        return keys
            .Select(k => new MetadataDiffEntry(k.Group, k.Name, l.GetValueOrDefault(k), r.GetValueOrDefault(k)))
            .Where(e => e.Left != e.Right)
            .Select((e, i) => (e, i))
            .OrderBy(x => Priority(x.e.Group))
            .ThenBy(x => x.i)
            .Select(x => x.e)
            .ToList();
    }

    private static int Priority(string group)
    {
        var p = Array.IndexOf(LowPriorityGroups, group);
        return p >= 0 ? p + 1 : 0;
    }

    private static Dictionary<(string Group, string Name), string> Index(IReadOnlyList<ExifTag> tags)
    {
        var map = new Dictionary<(string, string), string>();
        foreach (var t in tags)
        {
            var key = (t.Group, t.Name);
            map[key] = map.TryGetValue(key, out var existing) ? existing + "; " + t.Value : t.Value;
        }

        return map;
    }
}
