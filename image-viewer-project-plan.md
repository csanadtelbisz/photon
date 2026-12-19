# Custom Image Viewer: Project Plan

A cross-platform (Windows first) image viewer and organizer meant to replace FastStone Image Viewer, with plugin support, open source, and a modern themeable UI.

## 1. Goals

- **Replace FastStone** with something extensible and open source, since FastStone has no plugin system and missing features cannot be added.
- **Speed first:** full-screen image display and thumbnail loading are the known bottlenecks, so they are the primary performance targets.
- **Stability:** predictable behavior with large folders, huge image files, corrupt files, network drives and unusual Unicode paths.
- **Modern look:** VS Code-like style with dockable panels, rounded "island" panes and full theming.
- **Cross-platform ready:** Windows is the first target, but macOS and Linux should stay possible.
- **Vibe-coded:** the stack should suit AI-generated code (strong typing, popular ecosystem).

## 2. Functional Requirements

### Core viewing
- Folder browser with a virtualized thumbnail grid, small preview panel, and file/image information panels.
- The main panel can have multiple tabs: one tab for the thumbnail view by default; several thumbnail views should be possible to open with different folders as separate tabs. Plugins or the map (see later) can be separate tabs as well.
- Full-screen / single-image viewer with fast next/previous navigation, zoom and pan
- Background prefetching of neighboring images
- Dual monitor behavior: make settings for displaying the full screen view on a separate monitor than the main window, and always visible (when a second monitor is connected) + correct handling of mixed DPI setups
- Wide range of supported formats: JPEG, PNG, HEIC/HEIF, PDF, GIF + common video formats (MP4, MPEG, AVI, HEVC, MOV)

### Metadata (EXIF)
- Reading and editing through **exiftool**, which stays the single source of truth for all formats (no custom EXIF editor)
- Key fields (GPS, date, camera) indexed into a local database for fast search and map queries
- Exiftool should be an external dependency (read from a specified path or from PATH - if exiftool is not available, show a dialog on startup with instructions on how to set up exiftool)

### Map
- Map view showing photo thumbnails at their GPS positions
- Position editing on the map (saving via exiftool)
- Marker clustering, click-through to the photo
- Probably MapLibreGL via webview if no better option
- Providers such as Openfreemap, Openstreetmap, Opentopomap, MAPY (with API key in settings where needed)

### Plugins
- Plugin API for commands, menu items, panels, image and metadata events, and later image filters
- Plugins loaded as separate assemblies
- Optional light scripting for small customizations (e.g., photo filtering, sorting)

### Image editing (later phase)
Mobile-gallery-style editing:
- Rotate and flip, crop with aspect-ratio presets, straighten
- Brightness, contrast, saturation, warmth, sharpness
- Filter presets and auto-enhance
- **Non-destructive:** edits stored as a parameter stack with undo/redo and revert to original
- Lossless JPEG rotation (EXIF Orientation tag or lossless transform) where possible
- Metadata preserved on save; "Save as copy" and "Overwrite" options

## 3. Suggested Software Stack

| Area | Choice | Notes |
|---|---|---|
| Language / runtime | **C# on .NET (LTS)** | Near-native speed, easy native interop, well known to LLMs |
| UI framework | **Avalonia UI** | Skia-based GPU rendering, cross-platform, strong theming |
| Docking / panels | **Dock.Avalonia** | VS Code-style dockable, resizable panels |
| Modern controls | **FluentAvalonia** | Fluent-style controls and theming helpers |
| Thumbnails / decoding | **libvips** (via NetVips) | Streaming, scaled decoding, very fast |
| Editing / rendering | **SkiaSharp** | Same engine as Avalonia; color matrices and SkSL shaders |
| Metadata | **exiftool** as a persistent process | `-stay_open True -@ -`, JSON output, never one process per file |
| Index / cache | **SQLite** | Metadata index and persistent thumbnail cache |
| Map | **Mapsui** | Native .NET map control; web view with MapLibre/Leaflet is the alternative |
| Plugins | `AssemblyLoadContext` + contracts assembly | Optional Roslyn or Lua scripting |
| Architecture | MVVM | Keep UI logic in view models |

### Alternatives considered
- **Plain WPF:** the safest fallback (Windows-only, more custom styling); the C# core carries over if the UI layer stays thin.
- **Kotlin (Compose Desktop / JavaFX):** JVM image decoding, memory overhead and native-library packaging work against the speed goal.
- **Electron / Tauri:** easy VS Code look and a good map story, but moving large decoded images into a webview is a bottleneck, and Electron memory use is high.
- **Rust (egui / Slint):** fastest, but harder to vibe code reliably and with a less mature docking UI ecosystem.
- **Qt (C++/QML):** fast and stable, but C++ is a poor match for generated code that must then be debugged.

## 4. Performance Strategy

- **Scaled JPEG decoding:** decode at 1/2, 1/4 or 1/8 size directly (libjpeg-turbo) for thumbnails.
- **Embedded previews:** use the embedded preview or thumbnail in RAW files and many JPEGs (`exiftool -b -PreviewImage`) instead of decoding.
- **Persistent thumbnail cache:** keyed by path, size and modified time.
- **Virtualized grid:** decode only visible items, with cancellable async work prioritized by viewport.
- **Full-screen prefetch:** decode the next and previous images in the background; keep a bounded LRU cache of decoded bitmaps.
- **Decode at monitor resolution:** use the target screen's real pixel size and scaling.
- **Other formats (HEIC, AVIF, ...):** libvips/ImageMagick, or WIC codecs on Windows.

## 5. Image Editing Pipeline (design notes)

- Edits are a small parameter list rendered on demand, never baked in while the user drags sliders.
- **One shared render pipeline** for preview and export, so the result matches what the user saw.
- Live preview runs on a screen-sized proxy image to keep sliders smooth on very large photos; export runs on full resolution.
- Brightness, contrast, saturation and tint via `SKColorFilter` color matrices; advanced effects (vignette, clarity, curves) via SkSL shaders.
- On save, copy the original's metadata with exiftool (`-tagsFromFile`) and reset the Orientation tag and embedded thumbnail.
- Lossless JPEG crop is only possible on MCU-aligned boundaries; otherwise re-encode and tell the user.
- Edit operations should be defined through a plugin-extensible interface so plugins can contribute filters.

## 6. Proposed Solution Structure

```
/src
  Core                    decoding, thumbnail cache, metadata index, exiftool service
    Imaging               edit-stack model and render pipeline (later phase)
  Plugins.Abstractions    contracts for plugins (commands, panels, filters, events)
  App                     Avalonia UI, view models, window management service
```

A small, testable **window-management service** holds all platform-specific multi-monitor logic (placement, full-screen switching, hot-plug handling).

## 7. Suggested Build Order

1. Solution skeleton, docked layout shell and theming
2. Folder browser and thumbnail pipeline, with a **benchmark harness**
3. Full-screen viewer window with prefetching and dual-monitor handling
4. exiftool integration, metadata index and EXIF editing UI
5. Map view
6. Plugin system
7. Image editing

## 8. Development Advice

- Build the benchmark early (for example thumbnails per second and time to first full-screen render on 5,000+ photos) and let the AI optimize against those numbers.
- Test with messy real-world data: huge files, corrupt JPEGs, network drives, paths with unusual Unicode.
- Test multi-monitor behavior on real hardware early, including mixed DPI.
- Keep the UI layer thin and logic in `Core`, so switching UI frameworks later stays feasible.
- Hotkeys should be possible to associate to every command, and configurable in settings (preferably opened as a tab as well). The same hotkey may be used for several actions (e.g., F2 for rename in the folder tree explorer for renaming a folder or renaming an image in the thumbnail view): so the latest focused panel should also be part of the context for deciding a hotkey action.
