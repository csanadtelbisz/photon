# Photon

A fast photo and video viewer for Windows, built with C# / .NET 10 and Avalonia 12.

## Features

- Folder tree, favorites and tabs, with a thumbnail grid or strip.
- Preview, Info, EXIF and Histogram panels. Keys `i`, `e` and `h` toggle them.
- Full screen view with zoom, name overlay (`n`) and stepping between files.
- Video playback in the preview and in full screen, with frame step (`,` and `.`).
- Sorting by name, date taken or date modified. Favorites, batch rename, compare and folder sync.
- Time zone editor for photos and videos (Tools menu, wrench icon).
- Themes, remappable keys and search in Preferences (gear icon).

## Build

You need the .NET 10 SDK.

```powershell
.\build.ps1
```

This writes a standalone `Photon.exe` to the repository root. It needs no install.

For development:

```powershell
dotnet build Photon.slnx
dotnet test tests\Photon.Core.Tests
```

## Layout

| Path | Content |
| --- | --- |
| `src/Photon.Core` | Metadata, settings, file and tool logic. No UI. |
| `src/Photon.App` | Avalonia app: views, view models, controls, services. |
| `tests/Photon.Core.Tests` | Unit tests for the core library. |

## Requirements

- Windows 10 or newer.
- [ExifTool](https://exiftool.org) for reading and writing metadata.
