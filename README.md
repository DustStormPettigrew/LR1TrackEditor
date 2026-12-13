# LR1 Track Editor

LR1 Track Editor combines an Avalonia interface with MonoGame rendering for LEGO Racers track data. It uses adjacent `LibLR1` and `LR1Tools` projects for canonical formats and shared scene projections. See [`docs/architecture.md`](docs/architecture.md) for the ownership and save boundaries.

## Build

Install the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0), clone this repository beside `LibLR1` and `LR1Tools`, and run commands from the `LR1TrackEditor` directory.

```powershell
dotnet build .\LR1TrackEditor.csproj -c Release
```

Windows builds use MonoGame WindowsDX. macOS and Linux builds use MonoGame DesktopGL. The 3D viewer is embedded in the editor on Windows and through X11/XWayland on Linux; the macOS build currently opens it in a separate MonoGame window.

## Course display and screenshots

**General → Texture Transparency** (also in **View**) controls texture, material and vertex opacity. It defaults to on and is saved with your settings. Vertex Colors controls tinting separately, so light rays can remain translucent with vertex tinting off. Turning transparency off shows surfaces as opaque for inspection.

All General display choices are saved as you change them and restored on the next launch. Groups retain the individual layer choices behind a mixed checkbox state. Camera Path visibility is restored when a course with a fly-in camera is loaded; loading another course preserves your powerup and volume visibility choices.

The title and status bars show the loaded course's RAB filename. The status bar also shows camera position and pitch, yaw and roll in degrees (roll is fixed at zero). Choose **File → Save 3D View Screenshot** or press **F12** to save the current 3D view as a PNG in your Pictures folder. Screenshot filenames include the course and timestamp; the status bar and log show the saved file location. Hover over the screenshot status message for the full path.

Choose **File → Copy 3D View to Clipboard** or press **Ctrl+F12** to copy the view as an image for pasting with **Ctrl+V**. Copying does not create a file in Pictures. Both shortcuts work from editor controls and the native 3D view while the editor is focused.

## Troubleshooting logs

Every launch writes a timestamped `track-editor-*.log` in the user's local application data directory under `LR1TrackEditor/Logs` (`%LOCALAPPDATA%\LR1TrackEditor\Logs` on Windows). If that directory is unavailable, the editor tries `LR1TrackEditor/Logs` under the system temporary directory. The console prints the active log path. The newest ten session logs are retained.

Logging is always enabled, including when **Show Console** is off. Logs include console output and errors, Avalonia/Trace diagnostics, timestamps, thread IDs, runtime information, and full exception details for managed crashes on the main/render thread, UI thread, or other threads. Writes are flushed immediately, including messages without a trailing newline. Logging failures do not prevent the editor from running.

After a crash, share the newest log and the action that triggered it. Native graphics/driver crashes and forced process termination may leave only the messages leading up to the failure. This replaces the previous `track-editor-startup-error.log` beside the executable.

## Single-file publishing

Self-contained profiles are included for `win-x64`, `win-arm64`, `linux-x64`, `linux-arm64`, `osx-x64`, and `osx-arm64`. For example:

```powershell
dotnet publish .\LR1TrackEditor.csproj -c Release -p:PublishProfile=SingleFile-win-x64
```

Replace `win-x64` with the required runtime identifier. Output goes to `bin/Publish/SingleFile-<runtime>/`. Profiles select the graphics backend and CPU target from the destination platform, including when publishing from another operating system.

Native libraries and content are bundled for extraction at startup; the target needs a writable extraction directory and its usual graphics/desktop libraries. Trimming is disabled. Publishing does not verify runtime or embedded-viewer behavior on that platform; each OS/architecture still needs a desktop smoke test before distribution.

## macOS Intel release

```powershell
dotnet publish .\LR1TrackEditor.csproj -c Release -r osx-x64 --self-contained true -o .\artifacts\release\osx-x64
```

On macOS, start the editor from the published directory:

```bash
chmod +x LR1TrackEditor
./LR1TrackEditor
```

## Linux x64 release

```powershell
dotnet publish .\LR1TrackEditor.csproj -c Release -r linux-x64 --self-contained true -o .\artifacts\release\linux-x64
```

On Linux, start the editor from the published directory:

```bash
chmod +x LR1TrackEditor
./LR1TrackEditor
```

These release builds are self-contained and do not require the .NET runtime on the target computer. Keep every file in each published directory together when distributing the editor. Linux still requires working OpenGL drivers and the standard desktop libraries expected by Avalonia and MonoGame.
