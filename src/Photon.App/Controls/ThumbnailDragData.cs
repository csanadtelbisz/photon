using System.Text.Json;
using Avalonia.Input;

namespace Photon.App.Controls;

internal static class ThumbnailDragData
{
    public static DataTransfer Create(IEnumerable<string> paths)
    {
        var data = new DataTransfer();
        data.Add(DataTransferItem.CreateText(JsonSerializer.Serialize(paths)));
        return data;
    }

    public static string[]? Read(DragEventArgs e)
    {
        if (!e.DataTransfer.Formats.Contains(DataFormat.Text)) return null;
        try { return JsonSerializer.Deserialize<string[]>(e.DataTransfer.TryGetText() ?? ""); }
        catch { return null; }
    }
}
