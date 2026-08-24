# LR1 Track Editor

LR1 Track Editor combines an Avalonia interface with MonoGame rendering for LEGO Racers track data. It uses adjacent `LibLR1` and `LR1Tools` projects for canonical formats and shared scene projections. See [`docs/architecture.md`](docs/architecture.md) for the ownership and save boundaries.

## Build

Install the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0), clone this repository beside `LibLR1` and `LR1Tools`, and run commands from the `LR1TrackEditor` directory.

```powershell
dotnet build .\LR1TrackEditor.csproj -c Release
```

Windows builds use MonoGame WindowsDX. macOS and Linux builds use MonoGame DesktopGL. The 3D viewer is embedded in the editor on Windows and through X11/XWayland on Linux; the macOS build currently opens it in a separate MonoGame window.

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
