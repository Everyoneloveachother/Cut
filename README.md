# Cut 1.2

A tiny, fast screen-capture app for Windows 11. Open it, click **New**, drag over what you want, done.
The capture is copied to the clipboard automatically and stays there after you close the app.
Cut runs only while you use it. There is no tray icon, background listener or global key binding.

## Quick copy

Choose **⋯ → When Cut opens → Select, copy and exit**. Next time you launch Cut from Start,
drag a region or click a window to copy it. Cut exits immediately after a successful copy.
Press **Esc** during selection to access the editor and change this setting.

From an open editor, **Ctrl+Shift+N** copies a new selection and returns to your existing picture.
Quick copy always uses region selection without a timer and copies even when normal auto-copy is off.

**⋯ → Auto-save captures to Pictures** is off by default. Enable it to save the original capture
as a PNG in `Pictures\Screenshots\Cut`, including quick copies. Use **Save** for a version with edits.

## Using it

| Do this | To |
|---|---|
| **New**, `Ctrl+N` or `Enter` | Start a capture |
| Drag | Select an area |
| Click | Capture the window under the cursor (or the whole screen if you click the desktop) |
| `Esc` or right-click | Cancel |
| **Annotate** / `P` | Open the drawing tools. Click the tool name or color to change it. |
| **Done** / `Enter` / `Esc` while drawing | Keep your marks and return to the normal toolbar |
| **Edit → Crop** / `C` | Drag a box, move it or adjust the edges, then press `Enter` to apply or `Esc` to cancel |
| **Edit** | Rotate 90° left or right, flip horizontally or vertically, or resize and skew |
| `Ctrl` + mouse wheel or `Ctrl` + `+` / `-` | Zoom up to 3200%. The bottom corner also has zoom buttons. |
| `Space` + drag or middle button drag | Pan a zoomed picture |
| `Ctrl+0` or click the zoom percentage | Fit the capture to the window |
| `Ctrl+Z` / `Ctrl+Y` | Undo / redo a stroke or image edit. `Ctrl+Shift+Z` also redoes. |
| **Copy** / `Ctrl+C` | Copy again (it's already copied after each capture) |
| **Save** / `Ctrl+S` | Save as PNG, JPEG or BMP |
| Drag the picture | Drop it into any app (chat, email, Explorer…) |
| `Ctrl+W` or ✕ | Close. It never asks to save. |

With auto-copy on, **Done** and applied image edits update the clipboard. You can also use **Copy** or **Save**
while drawing. Dragging the picture after **Done** includes your marks. A new capture starts a fresh edit history.
Cut keeps up to 12 previous image transforms, fewer for large images, and stores individual marks separately.

## Drawing tools

Open **Annotate**, then use the tool dropdown or a single letter.

| Tool | How to use it |
|---|---|
| Pen (`P`) | Drag freehand or click for a dot. |
| Arrow (`A`) or line (`L`) | Drag between endpoints. Hold Shift to snap to 45° increments. |
| Rectangle (`R`) | Drag between opposite corners. Hold Shift for a square. |
| Curve (`B`) | Drag between endpoints, release, then click where the curve should bend. |
| Text (`T`) | Click, type a label, press Enter. Esc cancels. |
| Pick color (`I`) | Click a pixel to copy its HEX code and use it as your drawing color. |

Press `1` through `6` for preset colors. **Fine lines (1 px)** in the tool dropdown keeps strokes
one image pixel wide at any zoom. Zoom affects only the preview.

Under **Edit → Resize and skew**, uncheck **Keep proportions** to stretch width and height independently.
Skew angles are in degrees, with white space around the tilted image. The dialog shows the resulting pixel dimensions.

The **mode** button selects a region, full screen or all screens. The **timer** gives you 3, 5 or 10 seconds to open a menu.

It follows your Windows light/dark theme and accent color, and stays sharp at any display scaling.

## Build and install

No SDK needed. It uses the C# compiler that ships with Windows (.NET Framework 4.8).

```powershell
.\build.ps1      # -> bin\Cut.exe
.\install.ps1    # copies to %LOCALAPPDATA%\Programs\Cut and adds a Start menu entry
```

`.\install.ps1 -Uninstall` removes it. Settings live in `%APPDATA%\Cut\settings.ini`.

Until 2026-12-05 the app was called Capture. `install.ps1` replaces that copy and carries its settings over.

`.\build.ps1 -Test` builds `bin\Cut.SelfTest.exe`, which has extra entry points used to check the app automatically
(UI screenshots, the capture flow, clipboard persistence, startup time).
Run `bin\Cut.SelfTest.exe pen bin\pen.png` to check editing and export on a sample image without changing the clipboard.
Run `bin\Cut.SelfTest.exe editor bin\editor.png` for drawing tools, zoom, auto-save and a simulated quick launch.
Both checks support `--light` and `--dark` and return zero on success.

## Files

- `src\MainForm.cs`: main window (toolbar, preview, copy/save, toast)
- `src\Ink.cs`, `src\Edits.cs`: pen strokes, image transforms and undo history
- `src\DrawingTools.cs`, `src\Zoom.cs`: tool and color menus, labels, magnification and panning
- `src\ImageTools.cs`, `src\ResizeDialog.cs`: crop selection and image editing controls
- `src\CaptureOverlay.cs`: the full-screen selection layer over a frozen screenshot
- `src\Imaging.cs`: screen grab, window detection, clipboard, saving
- `src\Popups.cs`: menu styling and the countdown pill
- `src\Theme.cs`, `src\Settings.cs`, `src\Native.cs`, `src\Program.cs`
