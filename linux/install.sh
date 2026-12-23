#!/bin/sh
# Installs Code Rain for the current user. Works on x86 and ARM.
#   ./install.sh            install or update, then start
#   ./install.sh --remove   take it all away again
set -eu
here=$(cd "$(dirname "$0")" && pwd)
data=${XDG_DATA_HOME:-$HOME/.local/share}
config=${XDG_CONFIG_HOME:-$HOME/.config}
app=$data/coderain
bin=$HOME/.local/bin
menu=$data/applications/io.github.copperarch.CodeRain.desktop
icon=$data/icons/hicolor/scalable/apps/coderain.svg

if [ "${1:-}" = "--remove" ]; then
    [ -x "$bin/coderain" ] && "$bin/coderain" --quit 2>/dev/null || true
    rm -rf "$app"
    rm -f "$bin/coderain" "$menu" "$icon" "$config/autostart/coderain.desktop"
    echo "Code Rain is removed. Your settings are still in $config/coderain; delete that folder too if you like."
    exit 0
fi

ready() {
    python3 - 2>/dev/null <<'PY'
import gi, cairo, numpy, OpenGL
gi.require_version("Gtk", "3.0")
gi.require_foreign("cairo")
from gi.repository import Gtk
gi.require_version("GtkLayerShell", "0.1")
PY
}

if ! ready; then
    fedora="python3-gobject python3-cairo gtk3 gtk-layer-shell python3-pyopengl python3-numpy"
    if [ -e /run/ostree-booted ]; then
        echo "This is an image-based system (such as Bazzite or Silverblue). Run this, restart, then run the installer again:"
        echo "  rpm-ostree install --idempotent $fedora"
        exit 1
    elif command -v apt-get >/dev/null; then
        sudo apt-get update
        sudo apt-get install -y python3-gi python3-gi-cairo gir1.2-gtk-3.0 gir1.2-gtklayershell-0.1 python3-opengl python3-numpy
    elif command -v dnf >/dev/null; then
        # shellcheck disable=SC2086
        sudo dnf install -y $fedora
    elif command -v pacman >/dev/null; then
        sudo pacman -S --needed --noconfirm python-gobject python-cairo gtk3 gtk-layer-shell python-opengl python-numpy
    else
        echo "Please install these for Python 3, then run this again: PyGObject, pycairo, GTK 3, gtk-layer-shell, PyOpenGL, NumPy"
        exit 1
    fi
    ready || { echo "Something Code Rain needs is still missing."; exit 1; }
fi

mkdir -p "$app/code" "$bin" "$(dirname "$menu")" "$(dirname "$icon")"
if [ -x "$bin/coderain" ]; then "$bin/coderain" --quit 2>/dev/null || true; fi
cp "$here/coderain.py" "$here/scene.glsl" "$here/VERSION" "$app/"
cp "$here"/../src/code/* "$app/code/"
cp "$here/coderain.svg" "$icon"
chmod +x "$app/coderain.py"
ln -sf "$app/coderain.py" "$bin/coderain"
cat > "$menu" <<END
[Desktop Entry]
Type=Application
Name=Code Rain
Comment=Live wallpaper made of falling code
Exec="$bin/coderain" --settings
Icon=coderain
Categories=Utility;
Actions=explode;quit;

[Desktop Action explode]
Name=Explode the cubes
Exec="$bin/coderain" --explode

[Desktop Action quit]
Name=Stop the wallpaper
Exec="$bin/coderain" --quit
END
if [ -n "${DISPLAY:-}${WAYLAND_DISPLAY:-}" ]; then
    nohup "$bin/coderain" --settings >/dev/null 2>&1 &
fi
echo "Installed. Open Code Rain from your apps menu to change its settings."
