namespace Photon.Core.IO;

public enum SortField
{
    Name,
    DateTaken,
    Modified,
    Size,
    Custom,
}

public static class FileComparers
{
    public static IComparer<FileEntry> Create(SortField field, bool ascending, Func<FileEntry, DateTime> dateTaken)
    {
        Comparison<FileEntry> primary = field switch
        {
            SortField.Name => (a, b) => NaturalComparer.Instance.Compare(a.Name, b.Name),
            SortField.DateTaken => (a, b) => dateTaken(a).CompareTo(dateTaken(b)),
            SortField.Modified => (a, b) => a.Modified.CompareTo(b.Modified),
            SortField.Custom => (a, b) => NaturalComparer.Instance.Compare(a.Name, b.Name),
            _ => (a, b) => a.Length.CompareTo(b.Length),
        };

        var sign = ascending ? 1 : -1;
        return Comparer<FileEntry>.Create((a, b) =>
        {
            var c = primary(a, b) * sign;
            return c != 0 ? c : NaturalComparer.Instance.Compare(a.Name, b.Name) * sign;
        });
    }
}
