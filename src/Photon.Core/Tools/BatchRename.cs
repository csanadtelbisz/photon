using System.Text;

namespace Photon.Core.Tools;

/// <summary>
/// Template-based batch rename. Tokens: [N] original name (with ext), [N:a-b]/[N:a-]/[N:a]
/// a 1-based inclusive character range of the original name, [C]/[C:d]/[C:d,s] a counter with
/// optional digit width and start. Everything else is literal. Pure logic only; no file I/O
/// in <see cref="Plan"/>. <see cref="Execute"/> performs the rename via unique temp names so
/// overlapping sets (swaps/shifts) are safe.
/// </summary>
public static class BatchRename
{
    public sealed record RenameResult(string OriginalName, string NewName, string? Error)
    {
        public bool HasError => Error is not null;
        public bool Changed => Error is null && !string.Equals(OriginalName, NewName, StringComparison.Ordinal);
    }

    public sealed record ExecuteItem(string Folder, string OldName, string NewName);

    public sealed record ExecuteFailure(ExecuteItem Item, string Error);

    /// <summary>
    /// Builds the new name for each original name in order. <paramref name="existingNames"/> are
    /// other names already present in the same folder that are NOT part of this set (collision
    /// source). Comparison is case-insensitive to match Windows file systems.
    /// </summary>
    public static IReadOnlyList<RenameResult> Plan(
        IReadOnlyList<string> originalNames,
        string template,
        IReadOnlyCollection<string>? existingNames = null)
    {
        var count = originalNames.Count;
        var defaultDigits = count <= 0 ? 1 : count.ToString().Length;
        var invalid = Path.GetInvalidFileNameChars();

        var results = new List<RenameResult>(count);
        var produced = new List<string?>(count);
        var seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var duplicate = new HashSet<int>();

        for (var i = 0; i < count; i++)
        {
            var newName = Expand(template, originalNames[i], i, defaultDigits);
            produced.Add(newName);

            if (newName.Length == 0)
                continue;
            if (newName.IndexOfAny(invalid) >= 0)
                continue;

            if (seen.TryGetValue(newName, out var first))
            {
                duplicate.Add(first);
                duplicate.Add(i);
            }
            else
            {
                seen[newName] = i;
            }
        }

        var existing = existingNames is null
            ? null
            : new HashSet<string>(existingNames, StringComparer.OrdinalIgnoreCase);

        for (var i = 0; i < count; i++)
        {
            var original = originalNames[i];
            var newName = produced[i]!;
            string? error = null;

            if (newName.Length == 0)
                error = "Name is empty.";
            else if (newName.IndexOfAny(invalid) >= 0)
                error = "Name contains characters that are not allowed.";
            else if (duplicate.Contains(i))
                error = "Duplicate name within this rename.";
            else if (existing is not null && existing.Contains(newName)
                     && !string.Equals(newName, original, StringComparison.OrdinalIgnoreCase))
                error = "A file with this name already exists in the folder.";

            results.Add(new RenameResult(original, newName, error));
        }

        return results;
    }

    private static string Expand(string template, string originalName, int index, int defaultDigits)
    {
        var sb = new StringBuilder(template.Length + 8);
        var i = 0;
        while (i < template.Length)
        {
            var c = template[i];
            if (c == '[')
            {
                var close = template.IndexOf(']', i + 1);
                if (close > i)
                {
                    var token = template.Substring(i + 1, close - i - 1);
                    if (TryExpandToken(token, originalName, index, defaultDigits, out var replacement))
                    {
                        sb.Append(replacement);
                        i = close + 1;
                        continue;
                    }
                }
            }

            sb.Append(c);
            i++;
        }

        return sb.ToString();
    }

    private static bool TryExpandToken(string token, string originalName, int index, int defaultDigits, out string replacement)
    {
        replacement = "";
        if (token.Length == 0)
            return false;

        var kind = token[0];
        var rest = token.Length > 1 ? token[1..] : "";

        if (kind is 'N' or 'n')
        {
            if (rest.Length == 0)
            {
                replacement = originalName;
                return true;
            }

            if (rest[0] != ':')
                return false;

            replacement = ExpandRange(originalName, rest[1..]);
            return true; // range always yields a (possibly empty) string
        }

        if (kind is 'C' or 'c')
        {
            if (rest.Length > 0 && rest[0] != ':')
                return false;

            var digits = defaultDigits;
            var start = 1;
            if (rest.Length > 1)
            {
                var args = rest[1..].Split(',');
                if (args.Length >= 1 && args[0].Length > 0)
                {
                    if (!int.TryParse(args[0], out digits) || digits < 0)
                        return false;
                }

                if (args.Length >= 2)
                {
                    if (!int.TryParse(args[1], out start))
                        return false;
                }

                if (args.Length > 2)
                    return false;
            }

            var value = start + index;
            replacement = value.ToString().PadLeft(digits, '0');
            return true;
        }

        return false;
    }

    // [N:a-b] inclusive 1-based range, [N:a-] to the end, [N:a] single char. Clamps, never throws.
    private static string ExpandRange(string name, string spec)
    {
        if (spec.Length == 0)
            return "";

        int startSpec;
        int? endSpec;
        var dash = spec.IndexOf('-');
        if (dash < 0)
        {
            if (!int.TryParse(spec, out startSpec))
                return "";
            endSpec = startSpec;
        }
        else
        {
            var left = spec[..dash];
            var right = spec[(dash + 1)..];
            if (!int.TryParse(left, out startSpec))
                return "";
            if (right.Length == 0)
                endSpec = null; // to the end
            else if (int.TryParse(right, out var e))
                endSpec = e;
            else
                return "";
        }

        if (name.Length == 0)
            return "";

        // Convert 1-based inclusive to 0-based, clamp.
        var from = Math.Max(1, startSpec) - 1;
        if (from >= name.Length)
            return "";
        var to = endSpec is { } en ? Math.Min(en, name.Length) : name.Length; // exclusive upper after this
        if (to <= from)
            return "";

        return name.Substring(from, to - from);
    }

    /// <summary>
    /// Renames each (folder, old, new) item. To survive overlaps (A->B, B->A or chains) every
    /// source is first moved to a unique temporary name, then the temporary is moved to its
    /// final name. On any failure already-applied moves are rolled back and the failures are
    /// returned; an empty list means every item was renamed.
    /// </summary>
    public static IReadOnlyList<ExecuteFailure> Execute(IReadOnlyList<ExecuteItem> items)
    {
        var failures = new List<ExecuteFailure>();

        // phase 1: source -> temp. Track (temp, item) for phase 2 and (original) for rollback.
        var staged = new List<(string Temp, ExecuteItem Item)>();
        var done = new List<(string From, string To)>(); // completed final moves, for rollback

        try
        {
            foreach (var item in items)
            {
                if (string.Equals(item.OldName, item.NewName, StringComparison.Ordinal))
                    continue;

                var source = Path.Combine(item.Folder, item.OldName);
                var temp = Path.Combine(item.Folder, item.OldName + "." + Guid.NewGuid().ToString("N") + ".pbtmp");
                try
                {
                    File.Move(source, temp);
                    staged.Add((temp, item));
                }
                catch (Exception ex)
                {
                    failures.Add(new ExecuteFailure(item, ex.Message));
                    RollbackStaged(staged, done);
                    return failures;
                }
            }

            // phase 2: temp -> final.
            foreach (var (temp, item) in staged)
            {
                var target = Path.Combine(item.Folder, item.NewName);
                try
                {
                    File.Move(temp, target);
                    done.Add((target, Path.Combine(item.Folder, item.OldName)));
                }
                catch (Exception ex)
                {
                    failures.Add(new ExecuteFailure(item, ex.Message));
                    // put this temp back to its original name, then roll the rest back
                    TryMove(temp, Path.Combine(item.Folder, item.OldName));
                    RollbackStaged(staged.Where(s => s.Temp != temp).ToList(), done);
                    return failures;
                }
            }
        }
        catch (Exception ex)
        {
            failures.Add(new ExecuteFailure(new ExecuteItem("", "", ""), ex.Message));
        }

        return failures;
    }

    private static void RollbackStaged(IReadOnlyList<(string Temp, ExecuteItem Item)> staged, IReadOnlyList<(string From, string To)> done)
    {
        // undo completed final moves first (final -> original)
        foreach (var (from, to) in done)
            TryMove(from, to);
        // then restore any still-staged temps to their original names
        foreach (var (temp, item) in staged)
        {
            if (done.Any(d => string.Equals(d.To, Path.Combine(item.Folder, item.OldName), StringComparison.OrdinalIgnoreCase)))
                continue;
            TryMove(temp, Path.Combine(item.Folder, item.OldName));
        }
    }

    private static void TryMove(string from, string to)
    {
        try
        {
            if (File.Exists(from))
                File.Move(from, to);
        }
        catch
        {
        }
    }
}
