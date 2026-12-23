# Code Rain

A live, animated wallpaper for Windows. Real source code falls down the screen in
colour, gathers into spinning 3D cubes, then blows apart and drifts away.

![A cube of code hanging in the rain](images/cube.jpg)

| Explosion | Drifting apart |
| --- | --- |
| ![A cube exploding](images/explosion.jpg) | ![Fragments drifting](images/drifting.jpg) |

## What it does

- Draws behind your desktop icons, on every screen you have connected.
- Uses real code: its own source, plus samples in Python, Rust, Go, JavaScript and SQL.
- Stops drawing on a screen when a window covers it, and on every screen when the PC is locked.
- Runs at a lower frame rate on battery.
- Recovers by itself when Explorer restarts or a screen is plugged in or unplugged.

## Install

You need Windows and the [.NET 9 SDK](https://dotnet.microsoft.com/download/dotnet/9.0).
In PowerShell:

```powershell
git clone https://github.com/CopperArch/code-rain-wallpaper.git
cd code-rain-wallpaper
dotnet build src -c Release -o app
.\app\CodeRain.exe
```

A `{}` icon appears in the system tray. Right-click it to pause, start with Windows, or exit.

## Remove

Right-click the tray icon, untick **Start with Windows**, choose **Exit**, then delete the
folder. Your normal wallpaper is left as it was.

## Use your own code

Put `.cs`, `.hlsl`, `.py`, `.rs`, `.js`, `.sql` or `.go` files in `src/code` and build again.

## Save still pictures

```powershell
.\app\CodeRain.exe --shot C:\some\folder 1920 1080
```

This saves a set of PNG frames without touching your desktop.

## How it works

C# and Direct3D 11, through [Vortice](https://github.com/amerkoleci/Vortice.Windows).
`Scene.cs` and `Shaders.hlsl` draw the picture, `Desktop.cs` places it behind the icons,
and `CodeText.cs` loads and colours the code.
