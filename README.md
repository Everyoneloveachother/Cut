# Cut 1.4

**[Download Cut 1.4 for Windows](https://github.com/Everyoneloveachother/Cut/raw/refs/heads/main/downloads/1.4/Cut.exe)** · 292 KB · Run `Cut.exe` directly.

[Previous version · Cut 1.2.1](https://github.com/Everyoneloveachother/Cut/raw/refs/heads/main/downloads/1.2.1/Cut.exe)

A tiny, fast screen-capture app for Windows 11. Open it, click **New**, drag over what you want, done.
The capture is copied to the clipboard automatically and stays there after you close the app.
Cut runs only while you use it. There is no tray icon, background listener or global key binding.

## Tabs and viewing

Every **New** capture opens in its own tab. Use **Ctrl+O** or drop files into Cut to open images.
If Cut is already running, opening a file from Explorer adds a tab in the same window.
Cut supports PNG, JPEG, JFIF, BMP and the first frame or page of GIF and TIFF files.

To use Cut as your default viewer, put the EXE in a permanent location or install it.
Choose **⋯ → Default image viewer…** and pick the file types you want in [Windows Settings](https://support.microsoft.com/en-us/windows/apps/change-default-apps-in-windows).
Opening a file skips the capture-on-launch setting and leaves the clipboard alone.
**Save** opens a Save As dialog so you can keep the original.

**Close the window to keep your tabs.** Cut keeps a local copy of each open image and its edits in
`%LOCALAPPDATA%\Cut\Tabs`, even when auto-save to Pictures is off. Text and curves remain editable until
merged into pixels. It restores the active tab, zoom and pan on launch and loads other images when selected.
Undo history is temporary. Large inactive tabs can be unloaded to conserve memory.

**Close a tab to discard its local copy** with its ×, a middle click or **Ctrl+W**. This leaves exported
files and originals alone. Use Quick copy for a capture you only want on the clipboard.

## Select

Click **Select** or press **V**, then drag a box. Drag a corner to adjust the box.
**Ctrl+A** selects the whole image. **Ctrl+C** copies the visible pixels including marks.
**Ctrl+X** cuts them. Switch tabs and **Ctrl+V** to paste, or paste into an empty window to start a tab.

Drag inside the box to move the pixels. Use the arrow keys to nudge one pixel at a time.
**Enter** or **Done** places the result. **Esc** cancels a pending move or paste.
**Ctrl+Z** undoes a committed move, cut or paste. Moves leave white behind in opaque images
and clear the old pixels in images with transparency. A paste stays at its original pixel size
and is clipped to the destination when placed.

## Quick copy

Choose **⋯ → When Cut opens → Select, copy and exit**. Next time you launch Cut,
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
| **Done** / `Enter` while drawing | Keep your marks |
| **Cancel** / `Esc` in Annotate | Restore the picture and history from when you entered Annotate. During a stroke, drag or text edit, `Esc` cancels just that action. |
| **Edit → Crop** / `C` | Drag a box, move it or adjust the edges, then press `Enter` to apply or `Esc` to cancel |
| **Edit** | Resize, skew or rotate interactively. Quarter-turn and flip shortcuts are also available. |
| Mouse wheel or `Ctrl` + `+` / `-` | Zoom up to 3200%. The bottom corner also has zoom buttons. |
| `Shift` + drag or middle button drag | Pan a zoomed picture. Hold Shift before pressing the mouse button. |
| `Ctrl+0` or click the zoom percentage | Fit the capture to the window |
| `Ctrl+Z` / `Ctrl+Y` | Undo / redo a stroke or image edit. `Ctrl+Shift+Z` also redoes. |
| **Copy** / `Ctrl+C` | Copy again (it's already copied after each capture) |
| **Save** / `Ctrl+S` | Save as PNG, JPEG or BMP |
| Drag the picture | Drop it into any app (chat, email, Explorer…) |
| `Ctrl+O` | Open one or more images |
| `Ctrl+Tab` / `Ctrl+Shift+Tab` | Next / previous tab |
| `Ctrl+W` | Close the current tab |
| `Alt+F4` or window ✕ | Close the app and keep open tabs |

With auto-copy on, **Done** and applied image edits update the clipboard. You can also use **Copy** or **Save**
while drawing. Dragging the picture after **Done** includes your marks. A new capture starts a fresh edit history.
Cut keeps up to 12 previous image transforms, fewer for large images, and stores individual marks separately.

## Drawing tools

Open **Annotate**, then use the tool dropdown or a single letter.

| Tool | How to use it |
|---|---|
| Pen (`P`) | Drag freehand or click for a dot. |
| Arrow (`A`) or line (`L`) | Drag between endpoints. Press Shift during the drag to snap to 45° increments. |
| Rectangle (`R`) | Drag between opposite corners. Press Shift during the drag for a square. |
| Curve (`B`) | Drag a line, then drag any of its three interior points. Click a curve with this tool to adjust it again. |
| Text (`T`) | Click, type a label, and press Enter. Labels near the edges shift inward to fit. Drag a label to move it or click to edit. You can also double-click a label outside Annotate. |
| Pick color (`I`) | Click a pixel to copy its HEX code and use it as your drawing color. With auto-copy on, **Done** copies any pending edits. Picking a color alone keeps the HEX code on the clipboard. |

Click the color swatch for the palette and **S / M / L**. Medium is the original width.
The size also changes new text labels. **Fine lines (1 px)** stays in the drawing tool menu.
Pick a size to return to normal line widths. Press `1` through `6` for preset colors.

## Image transforms

Choose **Edit → Resize and skew** to resize, skew or rotate. Use the sliders or type whole numbers.
Rotation accepts angles from −180° to 180°. If a value is invalid, **Apply** stays disabled until you correct it.
Disable **Keep proportions** for independent width and height. Drag the picture to rotate,
holding Shift to snap in 15° steps. **Reset** resets the controls, **Apply** accepts the
result as one undo step, and **Cancel** leaves your picture untouched.

The image dimensions are shown below the picture. Uncovered areas are white.
Done keeps text and curves editable. Applying a pixel edit, crop, flip or transform merges existing marks
into the picture. Undo that operation to edit them again. Cancel does not reverse a file save or explicit copy.

The **mode** button selects a region, full screen or all screens. The **timer** gives you 3, 5 or 10 seconds to open a menu.

It follows your Windows light/dark theme and accent color, and stays sharp at any display scaling.

## Build and install

Cut uses the C# compiler included with Windows (.NET Framework 4.8).

```powershell
.\build.ps1      # Creates bin\Cut.exe
.\install.ps1    # Installs Cut for the current user and adds it to the Start menu
```

You can also run `bin\Cut.exe` directly. Settings live in `%APPDATA%\Cut\settings.ini`.
Close Cut before updating it. Run `.\install.ps1 -Uninstall` to remove the installed EXE, its shortcut
and its viewer registration. This keeps your tabs and settings.

`.\build.ps1 -Test` builds `bin\Cut.SelfTest.exe`, which has extra entry points used to check the app automatically
(UI screenshots, the capture flow, clipboard persistence, startup time).
Run `bin\Cut.SelfTest.exe pen bin\pen.png` to check editing and export on a sample image without changing the clipboard.
Run `bin\Cut.SelfTest.exe editor bin\editor.png` for drawing tools, zoom, auto-save and a simulated quick launch.
Run `bin\Cut.SelfTest.exe workspace bin\tabs.png` for isolated tab recovery, selection, paste, zoom and file-opening tests.
These checks support `--light` and `--dark` and return zero on success.

## Files

- `src\Tabs.cs`, `src\TabDocument.cs`: tab strip, local session files and on-demand loading
- `src\PixelSelection.cs`: region selection, move, cut and paste
- `src\Viewer.cs`, `src\Program.cs`: file handling, Windows registration and forwarding to the open window
- `src\MainForm.cs`: main window (toolbar, preview, copy/save, toast)
- `src\Ink.cs`, `src\Edits.cs`: pen strokes, image transforms and undo history
- `src\DrawingTools.cs`, `src\MarkEditing.cs`, `src\Zoom.cs`: tool and color menus, labels, magnification and panning
- `src\ImageTools.cs`, `src\ResizeDialog.cs`: crop selection and image editing controls
- `src\CaptureOverlay.cs`: the full-screen selection layer over a frozen screenshot
- `src\Imaging.cs`: screen grab, window detection, clipboard, saving
- `src\Popups.cs`: menu styling and the countdown pill
- `src\Theme.cs`, `src\Settings.cs`, `src\Native.cs`
