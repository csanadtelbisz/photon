using System.Diagnostics;
using System.Text;
using Avalonia.Input;
using Photon.App.ViewModels;
using Photon.Core.IO;

namespace Photon.App.Services;

public static class ExternalApplicationRunner
{
    public static bool TryHandle(AppServices services, FileEntry? entry, int index, int count, KeyEventArgs e)
    {
        if (entry is null) return false;
        foreach (var app in services.Settings.ExternalApplications)
        {
            if (string.IsNullOrWhiteSpace(app.Shortcut)) continue;
            try
            {
                if (!KeyGesture.Parse(app.Shortcut).Matches(e)) continue;
                _ = LaunchAsync(services, app, entry, index, count);
                return true;
            }
            catch (FormatException) { }
        }
        return false;
    }

    public static async Task LaunchAsync(AppServices services, Photon.Core.Settings.ExternalApplicationSetting app,
        FileEntry entry, int index, int count)
    {
        try
        {
            var path = Path.GetFullPath(entry.Path);
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["FileName"] = entry.Name,
                ["FilePath"] = path,
                ["DirectoryPath"] = Path.GetDirectoryName(path) ?? "",
                ["PhotonOrderInCurrentSort"] = (index + 1).ToString(),
                ["PhotonNumberOfEntriesInCurrentScope"] = count.ToString(),
                ["PhotonScale"] = "",
            };
            if (services.ExifTool.Service is { } exif)
            {
                try
                {
                    foreach (var tag in await exif.ReadAllAsync(path))
                    {
                        values.TryAdd(tag.Name, tag.Value);
                        values.TryAdd($"{tag.Group}:{tag.Name}", tag.Value);
                    }
                }
                catch { }
            }

            var expanded = BannerTemplate.Expand(app.Parameters, values);
            var start = new ProcessStartInfo(Path.GetFullPath(app.ExecutablePath))
            {
                UseShellExecute = false,
            };
            foreach (var argument in ParseApplicationArguments(app.Parameters, expanded, path)) start.ArgumentList.Add(argument);
            _ = Process.Start(start) ?? throw new IOException("Windows could not start this application.");
        }
        catch (Exception ex)
        {
            await services.Dialogs.ShowErrorAsync("External application", ex.Message);
        }
    }

    private static IReadOnlyList<string> ParseApplicationArguments(string template, string expanded, string filePath)
    {
        var trimmedTemplate = template.TrimStart();
        if (trimmedTemplate.StartsWith("$FilePath", StringComparison.OrdinalIgnoreCase)
            && (trimmedTemplate.Length == "$FilePath".Length || char.IsWhiteSpace(trimmedTemplate["$FilePath".Length]))
            && expanded.StartsWith(filePath, StringComparison.OrdinalIgnoreCase))
        {
            return [filePath, .. ParseArguments(expanded[filePath.Length..])];
        }
        return ParseArguments(expanded);
    }

    private static IReadOnlyList<string> ParseArguments(string text)
    {
        var result = new List<string>();
        var current = new StringBuilder();
        var quote = '\0';
        var started = false;
        for (var i = 0; i < text.Length; i++)
        {
            var ch = text[i];
            if (ch == '\\' && i + 1 < text.Length && text[i + 1] == '"')
            {
                current.Append('"');
                i++;
                started = true;
            }
            else if (ch is '"' or '\'')
            {
                if (quote == '\0') quote = ch;
                else if (quote == ch) quote = '\0';
                else current.Append(ch);
                started = true;
            }
            else if (char.IsWhiteSpace(ch) && quote == '\0')
            {
                if (!started) continue;
                result.Add(current.ToString());
                current.Clear();
                started = false;
            }
            else
            {
                current.Append(ch);
                started = true;
            }
        }
        if (started) result.Add(current.ToString());
        return result;
    }
}
