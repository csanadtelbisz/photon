using Avalonia.Input;
using Photon.Core.Settings;

namespace Photon.App.Services;

public static class Contexts
{
    public const string Global = "global";
    public const string Folders = "folders";
    public const string Favorites = "favorites";
    public const string Thumbnails = "thumbnails";
    public const string Map = "map";
    public const string FullScreen = "fullscreen";
    public const string Video = "video";
}

public static class Commands
{
    public const string RenameFolder = "folder.rename";
    public const string RenameFile = "file.rename";
    public const string DeleteFiles = "file.delete";
    public const string CopyFiles = "file.copy";
    public const string PasteFiles = "file.paste";
    public const string HistoryBack = "history.back";
    public const string HistoryForward = "history.forward";
    public const string Refresh = "view.refresh";
    public const string OpenViewer = "view.fullscreen";
    public const string ToggleDualMonitor = "view.dualMonitor";
    public const string PanelPreview = "panel.preview";
    public const string SelectAll = "selection.all";
    public const string NewTab = "tab.new";
    public const string CloseTab = "tab.close";
    public const string NextTab = "tab.next";
    public const string PrevTab = "tab.prev";
    public const string ParentFolder = "folder.up";
    public const string ToggleTag = "file.toggleTag";
    public const string FocusCurrentFolder = "folder.focusCurrent";
    public const string OpenPreferences = "preferences.open";
    public const string ViewerNext = "viewer.next";
    public const string ViewerPrev = "viewer.prev";
    public const string ViewerFirst = "viewer.first";
    public const string ViewerLast = "viewer.last";
    public const string ViewerZoomIn = "viewer.zoomIn";
    public const string ViewerZoomOut = "viewer.zoomOut";
    public const string ViewerFit = "viewer.fit";
    public const string ViewerActual = "viewer.actual";
    public const string ViewerClose = "viewer.close";
    public const string ViewerInfo = "viewer.info";
    public const string ViewerShowInfo = "viewer.showInfo";
    public const string ViewerShowExif = "viewer.showExif";
    public const string ViewerShowHistogram = "viewer.showHistogram";
    public const string PanelInfo = "panel.info";
    public const string PanelExif = "panel.exif";
    public const string PanelHistogram = "panel.histogram";
    public const string VideoPlayPause = "video.playPause";
    public const string VideoSeekBack = "video.seekBack";
    public const string VideoSeekForward = "video.seekForward";
    public const string VideoStepBack = "video.stepBack";
    public const string VideoStepForward = "video.stepForward";
    public const string VideoVolumeUp = "video.volumeUp";
    public const string VideoVolumeDown = "video.volumeDown";
    public const string VideoMute = "video.mute";
}

public sealed class HotkeyService
{
    private sealed record Binding(string Command, string Context, KeyGesture? Gesture, string? Symbol, string Text);

    private static readonly Dictionary<string, string> Titles = new()
    {
        [Commands.RenameFolder] = "Rename folder",
        [Commands.RenameFile] = "Rename file",
        [Commands.DeleteFiles] = "Delete selected files",
        [Commands.CopyFiles] = "Copy selected files",
        [Commands.PasteFiles] = "Paste files into current folder",
        [Commands.HistoryBack] = "Go back in application history",
        [Commands.HistoryForward] = "Go forward in application history",
        [Commands.Refresh] = "Refresh",
        [Commands.OpenViewer] = "Open full screen viewer",
        [Commands.ToggleDualMonitor] = "Toggle dual monitor mode",
        [Commands.PanelPreview] = "Show Preview panel",
        [Commands.SelectAll] = "Select all",
        [Commands.NewTab] = "New tab",
        [Commands.CloseTab] = "Close tab",
        [Commands.NextTab] = "Next tab",
        [Commands.PrevTab] = "Previous tab",
        [Commands.ParentFolder] = "Go to parent folder",
        [Commands.ToggleTag] = "Tag or untag selected photo",
        [Commands.FocusCurrentFolder] = "Focus current folder in folder tree",
        [Commands.OpenPreferences] = "Open preferences",
        [Commands.ViewerNext] = "Viewer: next image",
        [Commands.ViewerPrev] = "Viewer: previous image",
        [Commands.ViewerFirst] = "Viewer: first image",
        [Commands.ViewerLast] = "Viewer: last image",
        [Commands.ViewerZoomIn] = "Viewer: zoom in",
        [Commands.ViewerZoomOut] = "Viewer: zoom out",
        [Commands.ViewerFit] = "Viewer: fit to screen",
        [Commands.ViewerActual] = "Viewer: actual size",
        [Commands.ViewerClose] = "Viewer: close",
        [Commands.ViewerInfo] = "Viewer: show file name",
        [Commands.ViewerShowInfo] = "Viewer: show file information",
        [Commands.ViewerShowExif] = "Viewer: show EXIF panel",
        [Commands.ViewerShowHistogram] = "Viewer: show histogram",
        [Commands.PanelInfo] = "Show Info panel",
        [Commands.PanelExif] = "Show EXIF panel",
        [Commands.PanelHistogram] = "Show Histogram panel",
        [Commands.VideoPlayPause] = "Video: play / pause",
        [Commands.VideoSeekBack] = "Video: back 5 seconds",
        [Commands.VideoSeekForward] = "Video: forward 5 seconds",
        [Commands.VideoStepBack] = "Video: previous frame",
        [Commands.VideoStepForward] = "Video: next frame",
        [Commands.VideoVolumeUp] = "Video: volume up",
        [Commands.VideoVolumeDown] = "Video: volume down",
        [Commands.VideoMute] = "Video: mute",
    };

    public static string TitleOf(string command) => Titles.GetValueOrDefault(command, command);

    public static IReadOnlyList<string> AllCommands => [.. Titles.Keys];

    public static IReadOnlyList<string> ContextsOf(string command) =>
        [.. Defaults.Where(d => d.Command == command).Select(d => d.Context).Distinct()];

    public static string ContextLabel(string context) => context switch
    {
        Contexts.Global => "Everywhere",
        Contexts.Folders => "Folder tree",
        Contexts.Favorites => "Favorites",
        Contexts.Thumbnails => "Thumbnails",
        Contexts.Map => "Map",
        Contexts.FullScreen => "Full screen",
        Contexts.Video => "Video player",
        _ => context,
    };

    public static IReadOnlyList<KeyBindingSetting> DefaultBindings =>
        Defaults.Select(d => new KeyBindingSetting { Command = d.Command, Gesture = d.Gesture, Context = d.Context }).ToList();

    private static readonly (string Command, string Gesture, string Context)[] Defaults =
    [
        (Commands.RenameFolder, "F2", Contexts.Folders),
        (Commands.RenameFolder, "F2", Contexts.Favorites),
        (Commands.RenameFile, "F2", Contexts.Thumbnails),
        (Commands.DeleteFiles, "Delete", Contexts.Thumbnails),
        (Commands.CopyFiles, "Ctrl+C", Contexts.Thumbnails),
        (Commands.PasteFiles, "Ctrl+V", Contexts.Thumbnails),
        (Commands.Refresh, "F5", Contexts.Global),
        (Commands.OpenViewer, "F", Contexts.Thumbnails),
        (Commands.OpenViewer, "Enter", Contexts.Thumbnails),
        (Commands.OpenViewer, "F", Contexts.Map),
        (Commands.OpenViewer, "Enter", Contexts.Map),
        (Commands.ToggleDualMonitor, "Ctrl+Shift+D", Contexts.Thumbnails),
        (Commands.ToggleDualMonitor, "Ctrl+Shift+D", Contexts.FullScreen),
        (Commands.SelectAll, "Ctrl+A", Contexts.Thumbnails),
        (Commands.NewTab, "Ctrl+T", Contexts.Global),
        (Commands.CloseTab, "Ctrl+W", Contexts.Global),
        (Commands.NextTab, "Ctrl+Tab", Contexts.Global),
        (Commands.PrevTab, "Ctrl+Shift+Tab", Contexts.Global),
        (Commands.ParentFolder, "Alt+Up", Contexts.Global),
        (Commands.ParentFolder, "Back", Contexts.Global),
        (Commands.ToggleTag, "Q", Contexts.Thumbnails),
        (Commands.ToggleTag, "Q", Contexts.FullScreen),
        (Commands.DeleteFiles, "Delete", Contexts.FullScreen),
        (Commands.RenameFile, "F2", Contexts.FullScreen),
        (Commands.CopyFiles, "Ctrl+C", Contexts.FullScreen),
        (Commands.FocusCurrentFolder, "Alt+D1", Contexts.Thumbnails),
        (Commands.OpenPreferences, "F12", Contexts.Global),
        (Commands.ViewerNext, "Right", Contexts.FullScreen),
        (Commands.ViewerNext, "PageDown", Contexts.FullScreen),
        (Commands.ViewerNext, "Space", Contexts.FullScreen),
        (Commands.ViewerPrev, "Left", Contexts.FullScreen),
        (Commands.ViewerPrev, "PageUp", Contexts.FullScreen),
        (Commands.ViewerPrev, "Back", Contexts.FullScreen),
        (Commands.ViewerFirst, "Home", Contexts.FullScreen),
        (Commands.ViewerLast, "End", Contexts.FullScreen),
        (Commands.ViewerZoomIn, "Add", Contexts.FullScreen),
        (Commands.ViewerZoomIn, "OemPlus", Contexts.FullScreen),
        (Commands.ViewerZoomIn, "symbol:+", Contexts.FullScreen),
        (Commands.ViewerZoomOut, "Subtract", Contexts.FullScreen),
        (Commands.ViewerZoomOut, "OemMinus", Contexts.FullScreen),
        (Commands.ViewerZoomOut, "symbol:-", Contexts.FullScreen),
        (Commands.ViewerFit, "D0", Contexts.FullScreen),
        (Commands.ViewerFit, "NumPad0", Contexts.FullScreen),
        (Commands.ViewerActual, "D1", Contexts.FullScreen),
        (Commands.ViewerActual, "NumPad1", Contexts.FullScreen),
        (Commands.ViewerInfo, "N", Contexts.FullScreen),
        (Commands.ViewerShowInfo, "I", Contexts.FullScreen),
        (Commands.ViewerShowExif, "E", Contexts.FullScreen),
        (Commands.ViewerShowHistogram, "H", Contexts.FullScreen),
        (Commands.PanelInfo, "I", Contexts.Thumbnails),
        (Commands.PanelExif, "E", Contexts.Thumbnails),
        (Commands.PanelHistogram, "H", Contexts.Thumbnails),
        (Commands.PanelPreview, "P", Contexts.Thumbnails),
        (Commands.PanelInfo, "I", Contexts.Map),
        (Commands.PanelExif, "E", Contexts.Map),
        (Commands.PanelHistogram, "H", Contexts.Map),
        (Commands.PanelPreview, "P", Contexts.Map),
        (Commands.VideoPlayPause, "Space", Contexts.Video),
        (Commands.VideoPlayPause, "Space", Contexts.Thumbnails),
        (Commands.HistoryBack, "Alt+Left", Contexts.Global),
        (Commands.HistoryForward, "Alt+Right", Contexts.Global),
        (Commands.VideoSeekBack, "Ctrl+Left", Contexts.Video),
        (Commands.VideoSeekForward, "Ctrl+Right", Contexts.Video),
        (Commands.VideoStepBack, "OemComma", Contexts.Video),
        (Commands.VideoStepBack, "symbol:,", Contexts.Video),
        (Commands.VideoStepForward, "OemPeriod", Contexts.Video),
        (Commands.VideoStepForward, "symbol:.", Contexts.Video),
        (Commands.VideoVolumeUp, "Up", Contexts.Video),
        (Commands.VideoVolumeDown, "Down", Contexts.Video),
        (Commands.VideoMute, "M", Contexts.Video),
        (Commands.ViewerClose, "Escape", Contexts.FullScreen),
        (Commands.ViewerClose, "F", Contexts.FullScreen),
        (Commands.ViewerClose, "Enter", Contexts.FullScreen),
    ];

    private readonly List<Binding> _bindings = [];
    private readonly Dictionary<(string Command, string Context), Func<bool>> _handlers = new();

    public HotkeyService(IEnumerable<KeyBindingSetting> overrides) => ApplyOverrides(overrides);

    public void ApplyOverrides(IEnumerable<KeyBindingSetting> overrides)
    {
        var custom = overrides.ToList();
        var overridden = custom.Select(c => c.Command).ToHashSet();
        _bindings.Clear();
        foreach (var d in Defaults.Where(d => !overridden.Contains(d.Command)))
            Add(d.Command, d.Gesture, d.Context);
        foreach (var c in custom)
            Add(c.Command, c.Gesture, c.Context);
    }

    public IReadOnlyList<KeyBindingSetting> CurrentBindings() =>
        _bindings.Select(b => new KeyBindingSetting { Command = b.Command, Gesture = b.Text, Context = b.Context }).ToList();

    public string CurrentContext { get; set; } = Contexts.Global;

    public void Register(string command, string context, Action handler) =>
        _handlers[(command, context)] = () =>
        {
            handler();
            return true;
        };

    /// <summary>The handler returns false when it did nothing, so the key can go on to its normal use.</summary>
    public void Register(string command, string context, Func<bool> handler) => _handlers[(command, context)] = handler;

    public void Register(string command, Action handler)
    {
        foreach (var ctx in _bindings.Where(b => b.Command == command).Select(b => b.Context).Distinct())
            Register(command, ctx, handler);
    }

    public bool TryHandle(KeyEventArgs e, params string[] contexts)
    {
        foreach (var ctx in contexts.Append(Contexts.Global).Distinct())
        {
            foreach (var b in _bindings.Where(b => b.Context == ctx && Matches(b, e)))
            {
                if (!_handlers.TryGetValue((b.Command, ctx), out var handler)) continue;
                if (!handler()) continue;
                e.Handled = true;
                return true;
            }
        }

        return false;
    }

    private void Add(string command, string gesture, string context)
    {
        if (string.IsNullOrWhiteSpace(gesture)) return;
        try
        {
            if (gesture.StartsWith("symbol:", StringComparison.OrdinalIgnoreCase))
                _bindings.Add(new Binding(command, context, null, gesture[7..], gesture));
            else
                _bindings.Add(new Binding(command, context, KeyGesture.Parse(gesture), null, gesture));
        }
        catch (Exception e) when (e is FormatException or ArgumentException)
        {
        }
    }

    private static bool Matches(Binding b, KeyEventArgs e)
    {
        if (b.Gesture is not null) return b.Gesture.Matches(e);
        return (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Alt)) == 0 && e.KeySymbol == b.Symbol;
    }
}
