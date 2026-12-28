# Shortcut guide

[Español](shortcuts.md) · **English**

You can change the global shortcuts in **Settings → Hotkeys**. The rest are fixed.

## At any time

| Shortcut | What it does |
|---|---|
| `Print Screen` or `Ctrl+Shift+S` | Capture a region |
| `Alt+Print Screen` | Capture a window |
| `Ctrl+Print Screen` | Capture the monitor the mouse is on |
| `Shift+Print Screen` | Repeat the last region |
| `Ctrl+Shift+T` | Capture a region with a timer |
| `Ctrl+Shift+O` | Copy the text in a region (OCR) |
| `Ctrl+Shift+H` | Open the history |

Clicking the icon in the notification area also captures a region. Right-click it to open the full menu.

Opening SnapTools shows its main window, where you choose what to capture and how long to wait first. `Ctrl+N` starts the
capture. If you close it, SnapTools stays in the notification area so that the shortcuts keep working. To make it exit
completely, turn off **Settings → General → Keep SnapTools in the notification area when its window is closed**.

If `Print Screen` opens Snipping Tool, turn off *Use the Print screen key to open screen capture* in Windows. It is in
*Settings → Bluetooth & devices → Keyboard* or, in earlier versions, in *Accessibility → Keyboard*. SnapTools detects it
and takes you there.

## When choosing what to capture

The bar at the top has a button for each mode. It disappears as soon as you start marking a region, and you can remove it
in **Settings → Capture**; the keys still work.

| Key or mouse | What it does |
|---|---|
| `1` · `2` | Region mode · window mode |
| `3` · `4` | Capture this monitor · all monitors |
| `5` | Wait a few seconds (set in the settings) and choose again |
| Drag | Mark a region |
| Click | Choose the window or monitor underneath |
| `Tab`, `Shift+Tab` | Go through the visible windows and the monitors |
| Arrows | Move the selection 1 px (`Shift`: 10 px). With no selection, they move the mouse |
| `Ctrl`+arrows | Resize the selection |
| `Alt` while dragging | Do not snap to window edges |
| `Space` | Switch between region and window |
| `Enter` or double click | Confirm |
| `E` | Open in the editor |
| `Ctrl+C` · `Ctrl+S` | Copy · Save |
| `T` | Copy the text (OCR) |
| `P` | Pin to the screen |
| `C` | Copy the color under the cursor |
| Right click | Clear the selection; with no selection, cancel |
| `Esc` | Cancel |

## Editor

### Tools

| Key | Tool | Key | Tool |
|---|---|---|---|
| `V` | Select | `T` | Text |
| `A` | Arrow | `B` | Redact |
| `L` | Line | `N` | Numbered step |
| `R` | Rectangle | `F` | Spotlight |
| `E` | Ellipse | `X` | Eraser |
| `P` | Pen | `C` | Crop |
| `H` | Highlighter | `I` | Eyedropper |

Holding `Shift` while drawing makes lines at 45° angles, perfect squares and circles, and straight highlights.

### Actions

| Shortcut | What it does |
|---|---|
| `Ctrl+N` | New capture. The editor is minimized to stay out of it and comes back if you cancel |
| `Ctrl+C` | Copy the final image |
| `Ctrl+S` | Save to the captures folder |
| `F12` or `Ctrl+Shift+S` | Save as… (if `Ctrl+Shift+S` is your capture shortcut, use `F12`) |
| `Ctrl+O` | Open an image or a project |
| `Ctrl+Z` · `Ctrl+Y` or `Ctrl+Shift+Z` | Undo · Redo |
| `Ctrl+R` · `Ctrl+Shift+R` | Rotate right · left |
| `Ctrl+A` | Select all objects |
| `Delete` | Delete what is selected |

### Objects from the keyboard

With the Select tool:

| Key | What it does |
|---|---|
| `Tab`, `Shift+Tab` | Go to the next or previous object. After the last one, focus moves on to the buttons |
| Arrows | Move 1 px (`Shift`: 10 px) |
| `Ctrl`+arrows | Resize |
| `Esc` | Clear the selection. From a button, go back to the image |

With the mouse, `Shift`+click adds or removes objects from the selection, `Shift` while moving keeps them in a straight line,
and on a handle it keeps the aspect ratio. Double click a text to edit it.

While typing a text, `Esc` or `Ctrl+Enter` finishes it. While cropping, `Enter` applies and `Esc` cancels.

### View

| Shortcut | What it does |
|---|---|
| `Ctrl`+wheel, `Ctrl++`, `Ctrl+-` | Zoom in and out |
| `Ctrl+0` · `Ctrl+1` | Fit to window · Actual size |
| Wheel, `Shift`+wheel | Scroll vertically, horizontally |
| `Space`+drag, middle button | Move the view |

## Image pinned to the screen

| Key or mouse | What it does |
|---|---|
| Drag, arrows (`Shift`: 10 px) | Move |
| Wheel, `+`, `-` | Resize |
| `0` | Actual size |
| `Ctrl`+wheel | Change the opacity |
| `Ctrl+C` · `Ctrl+S` | Copy · Save |
| Double click, `Esc` | Close |

## History

| Key | What it does |
|---|---|
| Arrows | Move through the captures |
| `Enter` | Open in the editor |
| `Ctrl+C` | Copy |
| `Delete` | Delete |
| `Shift+F10` | Capture menu |

## Command line

```text
SnapTools.exe               Open the main window
SnapTools.exe --capture region|window|screen|all|timer|last|ocr
SnapTools.exe --open "C:\path\image.png"
SnapTools.exe --paste       Edit the image on the clipboard
SnapTools.exe --history     Open the history
SnapTools.exe --settings    Open the settings
SnapTools.exe --exit        Exit SnapTools
```

With the MSIX installed, the command is `snaptools`.
