# Code Rain: a live wallpaper for Windows-Linux

A little side programme, made just for fun.

Real source code falls down your desktop in colour: this project's own, and its workings written in C++. It gathers into spinning 3D cubes, then
blows apart and drifts away. You can change nearly everything about it.

![Code Rain running](images/live.webp)

**[Try it live in your browser](https://copperarch.github.io/code-rain-wallpaper-windows-linux/)**

## Screenshots

| | |
| --- | --- |
| ![A cube of code in the original colours](images/cube.jpg) | ![The pieces of an exploded cube flying round another cube](images/explosion.jpg) |
| ![Waves of code swelling towards the screen](images/waves.jpg) | ![All six shapes: cube, oblong, cone, hexagon, cylinder and pyramid](images/shapes.jpg) |
| ![Matrix green](images/green.jpg) | ![Neon, with the rain running sideways and cubes circling](images/neon.jpg) |
| ![Fire, falling diagonally](images/fire.jpg) | ![The settings window on Linux beside the wallpaper](images/linux.jpg) |

![The settings window on Windows](images/settings.png)

## What you can change

- **Rain:** direction (up, down, left, right or any angle), speed, amount, trail length, letter size and brightness.
- **Waves and ripples:** the code swells towards you in waves. Choose how strong they are, how close they come and how fast they roll. A wave that hits a cube pushes it at the screen, and a cube that gets squeezed there explodes and sends a ripple through the code. Ripples also come by themselves as often as you like, even with no cubes at all.
- **Cubes:** how many, the size and shape of each one (cube, oblong, cone, hexagon, cylinder or pyramid), how fast they spin, and how they move: bounce, circle, figure of eight, wander and more. They come towards you and grow, then go away and shrink. They are solid: when two meet, where and how hard they hit decides which way each one flies and how it spins. You can also let them pass through each other.
- **Explosions:** how long until a cube explodes, how powerful it is, how long the pieces float, or no explosions at all. The pieces bounce off the other cubes.
- **Whole screen:** drift, circle, side to side, up and down, spin, rock or zoom, at any speed.
- **Colours:** eight ready-made sets, or pick every colour yourself. Colours can also change over time.
- **Displays:** give each display its own settings, or use the same for all.
- **Random:** press the 🎲 beside any of these and it keeps picking new values by itself, or make everything random at once. **Surprise me** picks one new look.
- **Ready-made looks:** Calm, Storm, Classic green, Ocean, Bouncing cubes, Shapes, Merry-go-round, Hyperspace and Party.

## Windows

Download the zip for your PC from [Releases](https://github.com/CopperArch/code-rain-wallpaper-windows-linux/releases),
unzip it and run `CodeRain.exe`. Nothing else needs installing.

- **x64** is for most PCs (Intel and AMD).
- **arm64** is for ARM PCs, such as those with a Snapdragon processor.

Windows may warn that it does not recognise the app, because it is not signed. Choose **More info**, then **Run anyway**.

For the settings, click the `{}` icon in the system tray (it may be behind the small up arrow). Right-click it for the settings too, or to pause or exit.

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

## Updates

From version 1.1 it looks for a new version here on GitHub each time it starts and once a day, and installs it by itself.
A download that is damaged or does not run on your computer is not installed. To turn this off, open **General** in the settings
and untick **Install new versions from GitHub by itself**. If you have version 1.0, download 1.1 once yourself.

A copy you built yourself on Windows, or that runs straight from its source folder on Linux, never updates itself.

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
