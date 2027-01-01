namespace Photon.App.ViewModels;

public sealed record ViewerBannerDisplay(string Name, string Shortcut, string Text)
{
    public string Tooltip => string.IsNullOrWhiteSpace(Shortcut) ? Name : $"{Name} ({Shortcut})";
}

internal static class BannerTemplate
{
    public static string Expand(string template, IReadOnlyDictionary<string, string> values) => Expand(template, values, 0);

    private static string Expand(string template, IReadOnlyDictionary<string, string> values, int depth)
    {
        if (depth > 8) return "";
        var result = new System.Text.StringBuilder();
        for (var i = 0; i < template.Length;)
        {
            if (template[i] == '\\' && i + 1 < template.Length && template[i + 1] is '|' or '\\')
            {
                result.Append(template[i + 1]);
                i += 2;
                continue;
            }
            if (template[i] != '$')
            {
                result.Append(template[i++]);
                continue;
            }

            if (TryReadFunction(template, i, out var function, out var argument, out var next))
            {
                var expanded = Expand(argument, values, depth + 1);
                result.Append(function.Equals("Deduplicate", StringComparison.OrdinalIgnoreCase)
                    ? Deduplicate(expanded)
                    : CapitalizeWords(expanded));
                i = next;
                continue;
            }

            var start = ++i;
            while (i < template.Length && (char.IsLetterOrDigit(template[i]) || template[i] is '_' or ':' or '-' or '.')) i++;
            if (start == i)
            {
                result.Append('$');
                continue;
            }
            var exists = values.TryGetValue(template[start..i], out var value) && !string.IsNullOrEmpty(value);
            var afterName = i;
            while (i < template.Length && char.IsWhiteSpace(template[i])) i++;
            if (i < template.Length && template[i] == '|')
            {
                i++;
                while (i < template.Length && char.IsWhiteSpace(template[i])) i++;
                var fallback = ReadAlternative(template, ref i);
                result.Append(exists ? value : Expand(fallback, values, depth + 1));
            }
            else
            {
                var separator = template[afterName..i];
                result.Append(exists ? value : "");
                result.Append(separator);
            }
        }
        return result.ToString();
    }

    private static bool TryReadFunction(string template, int start, out string function, out string argument, out int next)
    {
        foreach (var name in new[] { "Deduplicate", "CapitalizeWords" })
        {
            var prefix = $"${name}(";
            if (!template.AsSpan(start).StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
            var argumentStart = start + prefix.Length;
            var nesting = 1;
            var index = argumentStart;
            while (index < template.Length && nesting > 0)
            {
                if (template[index] == '\\' && index + 1 < template.Length)
                {
                    index += 2;
                    continue;
                }
                if (template[index] == '(') nesting++;
                else if (template[index] == ')') nesting--;
                if (nesting > 0) index++;
            }
            if (nesting != 0) break;
            function = name;
            argument = template[argumentStart..index];
            next = index + 1;
            return true;
        }
        function = argument = "";
        next = start;
        return false;
    }

    private static string Deduplicate(string value)
    {
        var spaced = System.Text.RegularExpressions.Regex.Replace(value, "(?<=[a-z])(?=(?:[A-Z]\\d|\\d))", " ");
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        return string.Join(' ', spaced.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Where(seen.Add));
    }

    private static string CapitalizeWords(string value)
    {
        var result = new System.Text.StringBuilder(value.Length);
        var wordStart = true;
        foreach (var character in value)
        {
            if (char.IsLetterOrDigit(character))
            {
                result.Append(wordStart ? char.ToUpperInvariant(character) : character);
                wordStart = false;
            }
            else
            {
                result.Append(character);
                wordStart = true;
            }
        }
        return result.ToString();
    }

    private static string ReadAlternative(string template, ref int index)
    {
        if (index < template.Length && template[index] == '(')
        {
            index++;
            var start = index;
            var nesting = 1;
            while (index < template.Length && nesting > 0)
            {
                if (template[index] == '\\' && index + 1 < template.Length) { index += 2; continue; }
                if (template[index] == '(') nesting++;
                else if (template[index] == ')') nesting--;
                if (nesting > 0) index++;
            }
            var alternative = template[start..index];
            if (index < template.Length) index++;
            return alternative;
        }

        var begin = index;
        while (index < template.Length && template[index] != '$')
        {
            if (template[index] == '\\' && index + 1 < template.Length) index += 2;
            else index++;
        }
        return template[begin..index].TrimEnd();
    }
}
