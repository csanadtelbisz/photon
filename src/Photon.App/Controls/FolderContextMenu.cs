using Avalonia.Controls;
using Avalonia.Input;
using Photon.App.ViewModels;

namespace Photon.App.Controls;

public static class FolderContextMenu
{
    public static void Show(Control anchor, string path, MainViewModel main)
    {
        var actions = main.Actions;
        var isRoot = Path.GetPathRoot(path)?.TrimEnd('\\', '/') == path.TrimEnd('\\', '/');
        var favorite = actions.IsFavorite(path);

        var items = new List<Control>();
        if (!isRoot)
        {
            items.Add(Item("Rename", () => _ = actions.RenameAsync(path), "F2"));
        }

        items.Add(Item(favorite ? "Remove from favorites" : "Add to favorites", () => actions.ToggleFavorite(path)));
        items.Add(new Separator());
        items.Add(Item("Open in file explorer", () => actions.OpenInExplorer(path)));
        items.Add(Item("New folder", () => _ = actions.NewFolderAsync(path)));

        var menu = new ContextMenu { ItemsSource = items };
        menu.Open(anchor);
    }

    private static MenuItem Item(string header, Action action, string? gesture = null)
    {
        var item = new MenuItem { Header = header };
        if (gesture is not null) item.InputGesture = KeyGesture.Parse(gesture);
        item.Click += (_, _) => action();
        return item;
    }
}
