# Cut

A tiny, fast screen-capture app for Windows 11. Open it, click **New**, drag over what you want, done.
The capture is copied to the clipboard automatically and stays there after you close the app.

## Using it

| Do this | To |
|---|---|
| **New**, `Ctrl+N` or `Enter` | Start a capture |
| Drag | Select an area |
| Click | Capture the window under the cursor (or the whole screen if you click the desktop) |
| `Esc` or right-click | Cancel |
| **Annotate** / `P` | Pick one of six colors and drag to draw. Click for a dot. |
| **Done** / `Enter` / `Esc` while drawing | Keep your marks and return to the normal toolbar |
| **Edit → Crop** / `C` | Drag a box, move it or adjust the edges, then press `Enter` to apply or `Esc` to cancel |
| **Edit** | Rotate 90° left or right, flip horizontally or vertically, or resize and skew |
| `Ctrl+Z` / `Ctrl+Y` | Undo / redo a stroke or image edit. `Ctrl+Shift+Z` also redoes. |
| **Copy** / `Ctrl+C` | Copy again (it's already copied after each capture) |
| **Save** / `Ctrl+S` | Save as PNG, JPEG or BMP |
| Drag the picture | Drop it into any app (chat, email, Explorer…) |
| `Ctrl+W` or ✕ | Close. It never asks to save. |

With auto-copy on, **Done** and applied image edits update the clipboard. You can also use **Copy** or **Save**
while drawing. Dragging the picture after **Done** includes your marks. A new capture starts a fresh edit history.
Cut keeps up to 12 previous image transforms, fewer for large images, and stores individual pen strokes separately.

Under **Edit → Resize and skew**, uncheck **Keep proportions** to stretch width and height independently.
Skew angles are in degrees, with white space around the tilted image. The dialog shows the resulting pixel dimensions.

Toolbar extras: the **mode** button (Region / Full screen / All screens), the **timer** button (3, 5 or 10 second delay,
handy for capturing open menus), and **⋯** (turn off auto-copy, start capturing as soon as the app opens, open your screenshots folder).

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

## Files

- `src\MainForm.cs`: main window (toolbar, preview, copy/save, toast)
- `src\Ink.cs`, `src\Edits.cs`: pen strokes, image transforms and undo history
- `src\ImageTools.cs`, `src\ResizeDialog.cs`: crop selection and image editing controls
- `src\CaptureOverlay.cs`: the full-screen selection layer over a frozen screenshot
- `src\Imaging.cs`: screen grab, window detection, clipboard, saving
- `src\Popups.cs`: menu styling and the countdown pill
- `src\Theme.cs`, `src\Settings.cs`, `src\Native.cs`, `src\Program.cs`
