# Code Rain: a live wallpaper for Windows-Linux

A little side programme, made just for fun.

Real source code falls down your desktop in colour, gathers into spinning 3D cubes, then
blows apart and drifts away. You can change nearly everything about it.

![Code Rain running](images/live.webp)

**[Try it live in your browser](https://copperarch.github.io/code-rain-wallpaper-windows-linux/)**

## Screenshots

| | |
| --- | --- |
| ![A cube of code in the original colours](images/cube.jpg) | ![A cube exploding](images/explosion.jpg) |
| ![Matrix green](images/green.jpg) | ![Neon, with the rain running sideways and cubes circling](images/neon.jpg) |
| ![Fire, falling diagonally](images/fire.jpg) | ![The settings window on Linux beside the wallpaper](images/linux.jpg) |

![The settings window on Windows](images/settings.png)

## What you can change

- **Rain:** direction (up, down, left, right or any angle), speed, amount, trail length, letter size and brightness.
- **Cubes:** how many, how big, how fast they spin, and how they move: bounce, circle, figure of eight, wander and more.
- **Explosions:** how long until a cube explodes, how powerful it is, how long the pieces float, or no explosions at all.
- **Whole screen:** drift, circle, side to side, up and down, spin, rock or zoom, at any speed.
- **Colours:** eight ready-made sets, or pick every colour yourself. Colours can also change over time.
- **Displays:** give each display its own settings, or use the same for all.
- **Ready-made looks:** Calm, Storm, Classic green, Bouncing cubes, Merry-go-round, Hyperspace and Party.

## Windows

Download the zip for your PC from [Releases](https://github.com/CopperArch/code-rain-wallpaper-windows-linux/releases),
unzip it and run `CodeRain.exe`. Nothing else needs installing.

- **x64** is for most PCs (Intel and AMD).
- **arm64** is for ARM PCs, such as those with a Snapdragon processor.

Windows may warn that it does not recognise the app, because it is not signed. Choose **More info**, then **Run anyway**.

For the settings, click the `{}` icon in the system tray (it may be behind the small up arrow). Right-click it to pause or exit.

To remove it, untick **Start with Windows**, choose **Exit** and delete the file. Your normal wallpaper is left as it was.

## Linux

Works on x86 and ARM, on Wayland and X11. The installer knows Ubuntu and Debian, Fedora, and Arch:

```sh
git clone https://github.com/CopperArch/code-rain-wallpaper-windows-linux.git
cd code-rain-wallpaper-windows-linux
./linux/install.sh
```

Open **Code Rain** from your apps menu to change the settings. `./linux/install.sh --remove` takes it away again.

It has been tested on Ubuntu 24.04 with Sway (Wayland) and with GNOME's window manager on X11. Other desktops
should work but are untested. On GNOME and KDE Plasma the wallpaper may cover the icons on the desktop.
Wayland desktops need the "layer shell" feature, which most have; on GNOME it runs through XWayland instead.

## Going easy on your computer

It runs at 30 frames a second, at low priority, and on Windows it stops drawing on any display that is covered by a window.
To use even less, open **General** in the settings and lower the smoothness or sharpness.

## Build it yourself

Windows, with the [.NET 9 SDK](https://dotnet.microsoft.com/download/dotnet/9.0): `dotnet build src -c Release -o app`

Any code you put in `src/code` (`.cs`, `.py`, `.rs`, `.js`, `.sql`, `.go`) joins the rain.

The Windows version is C# and Direct3D 11, through [Vortice](https://github.com/amerkoleci/Vortice.Windows).
The Linux version is Python, GTK and OpenGL. The browser demo uses the Linux version's shaders.

## License

[GPL-3.0](LICENSE)
