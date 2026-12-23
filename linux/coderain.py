#!/usr/bin/env python3
"""Code Rain: a live wallpaper for Linux desktops.

    coderain              start the wallpaper (or open its settings if it is running)
    coderain --settings   start it and open the settings
    coderain --explode    blow up the cubes
    coderain --quit       stop it
"""
import colorsys, copy, glob, hashlib, io, json, math, os, random, re, shutil, subprocess, sys, tarfile, tempfile, threading, urllib.request

desktop = os.environ.get("XDG_CURRENT_DESKTOP", "").upper()
if "GDK_BACKEND" not in os.environ:
    # GNOME has no wallpaper layer for programs, but honours the X11 "desktop" window type through XWayland.
    native = os.environ.get("WAYLAND_DISPLAY") and "GNOME" not in desktop
    os.environ["GDK_BACKEND"] = "wayland" if native else "x11"
WAYLAND = os.environ["GDK_BACKEND"] == "wayland"
os.environ.setdefault("PYOPENGL_PLATFORM", "egl" if WAYLAND else "glx")

import gi
gi.require_version("Gtk", "3.0")
gi.require_version("Gdk", "3.0")
from gi.repository import Gdk, Gio, GLib, Gtk


def use_x11():
    """Start again through XWayland when the desktop has no wallpaper layer."""
    os.environ.update(GDK_BACKEND="x11", PYOPENGL_PLATFORM="glx")
    os.execv(sys.executable, [sys.executable] + sys.argv)


LayerShell = None
if WAYLAND:
    try:
        gi.require_version("GtkLayerShell", "0.1")
        from gi.repository import GtkLayerShell as LayerShell
        if not LayerShell.is_supported():
            use_x11()
    except (ImportError, ValueError):
        use_x11()

import cairo
import numpy as np
import OpenGL
OpenGL.ERROR_CHECKING = False
OpenGL.ERROR_LOGGING = False
from OpenGL import GL

HERE = os.path.dirname(os.path.realpath(__file__))
with open(os.path.join(HERE, "VERSION"), encoding="utf-8") as f:
    VERSION = f.read().strip()
CONFIG = os.path.join(GLib.get_user_config_dir(), "coderain", "settings.json")
AUTOSTART = os.path.join(GLib.get_user_config_dir(), "autostart", "coderain.desktop")

# ---------------------------------------------------------------- settings

ORIGINAL, CUSTOM = "Original mix", "My own colours"
KINDS = ["Keywords", "Types", "Functions", "Text", "Numbers", "Names", "Symbols"]
SCHEMES = {
    ORIGINAL: [
        [0xFF4FA3, 0x3DE8FF, 0xFFE14D, 0xFF9D4D, 0xB48CFF, 0x7DFFB0, 0x5FB8A0],
        [0x4D9DFF, 0x4DFFD2, 0xF6FF7A, 0xFF8A5C, 0xC8FF6B, 0x9ADCFF, 0x6C93C7],
        [0x35FF6B, 0xB6FF3D, 0x3DFFE0, 0xFFD23D, 0xFF6BD6, 0x59E88A, 0x3FA868],
        [0xB26BFF, 0xFF6BB5, 0x5CD6FF, 0x9CFF6B, 0xFFB03D, 0xD9B8FF, 0x8A78C9],
        [0xFF7A3D, 0xFFD54D, 0xFF5C7A, 0x6BFFB8, 0x5CC8FF, 0xFFC79A, 0xC08A5A]],
    "Matrix green": [[0x35FF6B, 0x7DFF9A, 0xB6FF8C, 0x1FE05A, 0x59FF59, 0x2BD964, 0x1E9E48]],
    "Ice blue": [[0x4D9DFF, 0x7DE3FF, 0xC8F4FF, 0x5CC8FF, 0x9ADCFF, 0x6CB6FF, 0x4673A8]],
    "Fire": [[0xFF4A1C, 0xFFB03D, 0xFFE14D, 0xFF7A3D, 0xFF2E4D, 0xFF9D4D, 0xA8502A]],
    "Neon": [[0xFF2EC4, 0x2EF2FF, 0xB45CFF, 0xFF5CE1, 0x5C8CFF, 0x5CFFF0, 0x7A4DC9]],
    "Gold": [[0xFFD23D, 0xFFE68C, 0xFFF3C4, 0xE8A82E, 0xFFC44D, 0xF2CF7A, 0x9C7A32]],
    "Purple": [[0xB26BFF, 0xD9B8FF, 0xFF8CF2, 0x8C5CFF, 0xE07DFF, 0xC49AFF, 0x6E4FA8]],
    "White": [[0xFFFFFF, 0xDDE6F0, 0xFFFFFF, 0xC4D0DC, 0xEEF3F8, 0xD0DAE4, 0x7E8A96]],
}
DEFAULTS = dict(
    Rain=True, RainAngle=0, RainTurn=0, RainBothWays=False, TiltLetters=False, RainSpeed=100, RainAmount=100, RainLength=100, RainBright=100, TextSize=100,
    WaveStrength=100, WaveClose=70, WaveSpeed=100, RippleStrength=100, RippleEvery=20,
    CubeCount=3, CubeSize=100, Cube1Size=100, Cube2Size=100, Cube3Size=100, Cube4Size=100, Cube5Size=100, Cube6Size=100,
    Cube1Shape="Cube", Cube2Shape="Cube", Cube3Shape="Cube", Cube4Shape="Cube", Cube5Shape="Cube", Cube6Shape="Cube", CubeSpin=100, CubeMove="Still", CubeSpeed=100, CubeRange=80, BuildTime=10, CubesCollide=True, Explode=True, ExplodeAfter=24, ExplodePower=100, FloatTime=38,
    ViewMove="Drift", ViewSpeed=100, ViewAmount=25,
    Scheme=ORIGINAL, Custom=SCHEMES["Matrix green"][0], LeadColour=0xE0FFED, Background=0x0E131A, ColourCycle=0, Brightness=100, Glow=100, Vignette=100,
    Speed=100, Fps=30, Detail=100, SaveBattery=True, Paused=False, AutoUpdate=True, Randomised=[], RandomEvery=30)
SHAPES = ["Cube", "Oblong", "Cone", "Hexagon", "Cylinder", "Pyramid"]
CUBE_MOVES = [("Stay in place", "Still"), ("Bounce around the screen", "Bounce"), ("Go round in a circle", "Circle"), ("Figure of eight", "FigureEight"),
              ("Side to side", "SideToSide"), ("Up and down", "UpDown"), ("Wander", "Wander")]
VIEW_MOVES = [("Keep still", "Still"), ("Gentle drift", "Drift"), ("Move in a circle", "Circle"), ("Side to side", "SideToSide"), ("Up and down", "UpDown"),
              ("Figure of eight", "FigureEight"), ("Spin right round", "Spin"), ("Rock like a boat", "Sway"), ("Zoom in and out", "Zoom")]
SPEEDS = [("Smoothest (60 frames a second)", 60), ("Balanced (30)", 30), ("Lightest on the PC (15)", 15)]
DETAIL = [("Full", 100), ("Medium, less graphics work", 75), ("Low, least graphics work", 50)]
# label, setting, unit, smallest, largest, step
RAIN = [("Exact direction", "RainAngle", "°", 0, 359, 1), ("Keep turning direction", "RainTurn", "°/s", -45, 45, 1), ("Speed", "RainSpeed", "%", 0, 500, 5),
        ("Amount", "RainAmount", "%", 5, 250, 5), ("Trail length", "RainLength", "%", 30, 200, 5), ("Letter size", "TextSize", "%", 50, 300, 5), ("Brightness", "RainBright", "%", 10, 300, 5)]
WAVES = [("Wave strength", "WaveStrength", "%", 0, 200, 5), ("How close waves come", "WaveClose", "%", 0, 100, 5), ("Wave speed", "WaveSpeed", "%", 0, 500, 10),
         ("Ripple strength", "RippleStrength", "%", 0, 200, 5), ("New ripple every (0 = never)", "RippleEvery", " s", 0, 120, 1)]
CUBES = [("Number of cubes", "CubeCount", "", 0, 6, 1), ("Size of all cubes", "CubeSize", "%", 30, 200, 5),
         *((f"Size of cube {i}", f"Cube{i}Size", "%", 30, 200, 5) for i in range(1, 7)),
         ("Spin speed", "CubeSpin", "%", 0, 800, 10),
         ("Movement speed", "CubeSpeed", "%", 0, 800, 10), ("How far they travel", "CubeRange", "%", 0, 100, 5), ("Time to build", "BuildTime", " s", 1, 30, 1)]
BLAST = [("Time until it explodes", "ExplodeAfter", " s", 3, 300, 1), ("Explosion power", "ExplodePower", "%", 10, 500, 10), ("Time pieces float", "FloatTime", " s", 3, 120, 1)]
VIEW = [("Movement speed", "ViewSpeed", "%", 0, 800, 10), ("Movement size", "ViewAmount", "%", 0, 100, 1)]
COLOUR = [("Colour changing speed", "ColourCycle", "°/s", 0, 180, 1), ("Brightness", "Brightness", "%", 10, 300, 5), ("Glow", "Glow", "%", 0, 400, 5), ("Dark edges", "Vignette", "%", 0, 200, 5)]
GENERAL = [("Speed of everything", "Speed", "%", 10, 400, 5)]
PRESETS = {
    "Original": {},
    "Calm": dict(RainSpeed=35, RainAmount=60, CubeCount=1, CubeSpin=50, ExplodeAfter=90, ExplodePower=50, Scheme="Ice blue", ViewAmount=40, WaveStrength=50, WaveClose=30),
    "Storm": dict(RainAngle=25, RainSpeed=300, RainAmount=180, CubeMove="Bounce", CubeSpeed=300, CubeSpin=300, BuildTime=4, ExplodeAfter=10, ExplodePower=250, FloatTime=12, Glow=150),
    "Classic green": dict(Scheme="Matrix green", CubeCount=0, RainAmount=160, Background=0),
    "Ocean": dict(Scheme="Ice blue", CubeCount=0, RainSpeed=50, RainAmount=160, WaveStrength=160, WaveClose=80, RippleEvery=6),
    "Bouncing cubes": dict(CubeCount=5, CubeSize=60, CubeMove="Bounce", CubeSpeed=250, CubeRange=100, Explode=False, RainBright=60),
    "Shapes": dict(CubeCount=6, CubeMove="Wander", ExplodeAfter=60, **{f"Cube{i + 1}Shape": name for i, name in enumerate(SHAPES)}),
    "Merry-go-round": dict(ViewMove="Circle", ViewAmount=50, CubeCount=4, CubeSize=70, CubeMove="Circle", ExplodeAfter=60, Scheme="Neon"),
    "Hyperspace": dict(RainAngle=90, RainSpeed=400, RainLength=200, RainBothWays=True, ViewMove="Spin", ColourCycle=20),
    "Party": dict(ColourCycle=90, CubeCount=6, CubeSize=70, CubeMove="Wander", CubeSpeed=250, BuildTime=4, ExplodeAfter=9, FloatTime=12, ExplodePower=200, RainTurn=10, Glow=180),
}
RANDOM = [("New values every", "RandomEvery", " s", 5, 600, 5)]


def colour(richness, darkest, lightest):
    r, g, b = colorsys.hsv_to_rgb(random.random(), richness, random.uniform(darkest, lightest))
    return int(r * 255) << 16 | int(g * 255) << 8 | int(b * 255)


# how each setting is left to chance; numbers stay in the part of their range that looks good
CHANCE = {key: lambda low=low, high=high, step=step: low + random.randint(0, (high - low) // step) * step for key, low, high, step in (
    ("RainAngle", 0, 359, 1), ("RainTurn", -15, 15, 1), ("RainSpeed", 30, 350, 5), ("RainAmount", 40, 200, 5), ("RainLength", 50, 200, 5), ("TextSize", 60, 180, 5), ("RainBright", 60, 180, 5),
    ("WaveStrength", 30, 180, 5), ("WaveClose", 20, 90, 5), ("WaveSpeed", 40, 250, 10), ("RippleStrength", 40, 180, 5), ("RippleEvery", 4, 40, 1),
    ("CubeCount", 1, 6, 1), ("CubeSize", 50, 140, 5), *((f"Cube{i}Size", 40, 180, 5) for i in range(1, 7)), ("CubeSpin", 30, 400, 10), ("CubeSpeed", 30, 400, 10), ("CubeRange", 30, 100, 5), ("BuildTime", 2, 12, 1),
    ("ExplodeAfter", 8, 60, 1), ("ExplodePower", 50, 400, 10), ("FloatTime", 6, 40, 1), ("ViewSpeed", 20, 250, 10), ("ViewAmount", 5, 60, 1),
    ("ColourCycle", 0, 60, 1), ("Brightness", 80, 150, 5), ("Glow", 50, 250, 5), ("Vignette", 0, 200, 5), ("Speed", 50, 200, 5))}
CHANCE.update(
    Rain=lambda: random.random() < 7 / 8, RainBothWays=lambda: random.random() < 1 / 3, TiltLetters=lambda: random.random() < 1 / 2, CubesCollide=lambda: random.random() < 3 / 4, Explode=lambda: random.random() < 3 / 4,
    CubeMove=lambda: random.choice(CUBE_MOVES)[1], ViewMove=lambda: random.choice(VIEW_MOVES)[1], Scheme=lambda: random.choice(list(SCHEMES)),
    Custom=lambda: [colour(0.45, 1, 1) for _ in KINDS], Background=lambda: colour(0.6, 0, 0.16), LeadColour=lambda: colour(0.25, 1, 1))
CHANCE.update({f"Cube{i}Shape": lambda: random.choice(SHAPES) for i in range(1, 7)})
EVERYTHING = [k for k in CHANCE if k != "Custom"]  # own colours only count with their own colour set
PRESETS["Everything random"] = dict(Randomised=EVERYTHING)
PC_WIDE = ("Fps", "SaveBattery", "Paused", "AutoUpdate")
KEPT = (*PC_WIDE, "Detail", "RandomEvery")  # left alone when a ready-made look is chosen


def tidy(raw):
    """Fill gaps, drop unknown names and pull numbers back into range."""
    s = copy.deepcopy(DEFAULTS)
    if isinstance(raw, dict):
        s.update({k: v for k, v in raw.items() if k in DEFAULTS and (type(v) is type(DEFAULTS[k]) or type(v) is float and type(DEFAULTS[k]) is int)})
    for _, key, _, low, high, _ in RAIN + WAVES + CUBES + BLAST + VIEW + COLOUR + GENERAL + RANDOM:
        s[key] = int(min(max(s[key], low), high))
    for key, allowed in (("CubeMove", [v for _, v in CUBE_MOVES]), ("ViewMove", [v for _, v in VIEW_MOVES]), ("Scheme", [*SCHEMES, CUSTOM]), ("Fps", [15, 30, 60]), *((f"Cube{i}Shape", SHAPES) for i in range(1, 7)), ("Detail", [50, 75, 100])):
        if s[key] not in allowed:
            s[key] = DEFAULTS[key]
    if len(s["Custom"]) != 7 or not all(type(c) is int for c in s["Custom"]):
        s["Custom"] = DEFAULTS["Custom"]
    s["Randomised"] = [k for k in s["Randomised"] if k in CHANCE.keys()]
    s["Paused"] = False
    return s


class Store:
    """The shared settings plus those of displays that have their own. Dictionaries are replaced, never altered."""

    def __init__(self):
        self.all, self.displays, self.bursts, self.pending, self.shown, self.due = tidy({}), {}, 0, 0, {}, {}
        try:
            with open(CONFIG, encoding="utf-8") as f:
                raw = json.load(f)
            self.all = tidy(raw.get("All"))
            self.displays = {k: tidy(v) for k, v in (raw.get("Displays") or {}).items()}
        except (OSError, ValueError, AttributeError):
            pass
        self.show()

    def of(self, display):
        """The settings on screen: the chosen ones with the random values filled in."""
        return self.shown.get(display) or self.shown[""]

    def show(self, again=()):
        before, self.shown = self.shown, {}
        for key, chosen in (("", self.all), *self.displays.items()):
            old = before.get(key)
            kept = old["Randomised"] if old and key not in again else ()
            rolled = {k: old[k] if k in kept else CHANCE[k]() for k in chosen["Randomised"]}
            self.shown[key] = {**chosen, **rolled} if rolled else chosen

    def tick(self):
        """Called every second; gives random settings new values when their time is up."""
        now, late = GLib.get_monotonic_time() / 1e6, []
        self.due = {k: min(self.due.get(k, now + s["RandomEvery"]), now + s["RandomEvery"]) for k, s in self.shown.items() if s["Randomised"]}
        for key, when in self.due.items():
            if now >= when:
                late.append(key)
                self.due[key] = now + self.shown[key]["RandomEvery"]
        if late:
            self.show(late)
        return True

    def change(self, display, **new):
        if not display or any(k in PC_WIDE for k in new):
            self.all = {**self.all, **new}
            self.displays = {k: {**v, **new} for k, v in self.displays.items()}
        else:
            self.displays = {**self.displays, display: {**self.chosen(display), **new}}
        self.show()
        self.save_soon()

    def chosen(self, display):
        return self.displays.get(display, self.all)

    def replace(self, display, look):
        old = self.chosen(display)
        new = {**copy.deepcopy(DEFAULTS), "Custom": old["Custom"], **look, **{k: old[k] for k in KEPT}}
        if display:
            self.displays = {**self.displays, display: new}
        else:
            self.all, self.displays = new, {}
        self.show()
        self.save_soon()

    def forget(self, display):
        self.displays = {k: v for k, v in self.displays.items() if k != display}
        self.show()
        self.save_soon()

    def save_soon(self):
        if self.pending:
            GLib.source_remove(self.pending)
        self.pending = GLib.timeout_add(400, self.save)

    def save(self):
        self.pending = 0
        try:
            os.makedirs(os.path.dirname(CONFIG), exist_ok=True)
            with open(CONFIG + ".tmp", "w", encoding="utf-8") as f:
                json.dump({"All": self.all, "Displays": self.displays}, f, indent=2)
            os.replace(CONFIG + ".tmp", CONFIG)
        except OSError as e:
            print("Could not save settings:", e, file=sys.stderr)
        return False


# ---------------------------------------------------------------- code to show

WORDS = set((
    "abstract as async await bool break byte case catch chan char class const continue def default defer delete do double elif else enum except export extends "
    "false finally float for foreach from func function get go if impl import in int interface internal is lambda let long loop lock match mut namespace new nil "
    "none not null or out override package private protected public pub range readonly record ref return sealed select self set static string struct super switch "
    "this throw true try type uint union unsafe use using var void while with yield where and vec2 vec3 vec4 uniform fn group by order having join left on insert "
    "into values update create index limit recursive all desc interval over auto template typename constexpr inline explicit operator").split())
TOKEN = re.compile(r'"(?:\\.|[^"\\])*"?|`[^`]*`?|\'[^\']*\'|\d[\w.]*|[^\W\d]\w*|.')


class Code:
    """Real source files (its own included), cut into cells of character, kind and word number."""

    def __init__(self):
        folders = [os.path.join(HERE, "code"), os.path.join(HERE, "..", "src", "code"), HERE]
        files = [f for d in folders for f in sorted(glob.glob(os.path.join(d, "*"))) if f.endswith((".py", ".cpp", ".rs", ".js", ".sql", ".go", ".glsl"))]
        read = [(os.path.splitext(f)[1], s) for f, s in zip(files, map(self.read, files)) if len(s[0])]
        self.sources = [s for _, s in read]
        # the rain is this project: its workings written in C++, and the source of this very program
        self.cpp = [s for kind, s in read if kind == ".cpp"] or self.sources
        self.own = [self.read(os.path.join(HERE, f)) for f in ("coderain.py", "scene.glsl")]

    @staticmethod
    def read(path):
        comment = {".py": "#", ".sql": "--"}.get(os.path.splitext(path)[1], "//")
        cells, token = [], 0
        with open(path, encoding="utf-8", errors="replace") as f:
            for line in map(str.strip, f):
                if not line or line.startswith(comment):
                    continue
                for m in TOKEN.finditer(line):
                    word, after = m[0], line[m.end():m.end() + 1]
                    c = word[0]
                    kind = (3 if c in "\"`'" and len(word) > 1 else 4 if c.isdigit() else 6 if not (c.isalpha() or c == "_")
                            else 0 if word.lower() in WORDS else 2 if after == "(" else 1 if c.isupper() else 5)
                    for i, ch in enumerate(word):
                        cells.append(((ord(ch) if " " <= ch <= "~" else 32) | kind << 8, token + i // 14))
                    token += 1 + len(word) // 14
                cells.append((32, token))
                token += 1
        table = np.array(cells or np.empty((0, 2)), dtype=np.int64).reshape(-1, 2)
        return table[:, 0], table[:, 1]

    def take(self, count, rain=False):
        packed, token = random.choice(self.sources if not rain else random.choice((self.cpp, self.own)))
        where = np.arange(count) + random.randrange(len(packed))
        return packed.take(where, mode="wrap") | random.randrange(5) << 16, token.take(where, mode="wrap")


# ---------------------------------------------------------------- drawing

FOV = 2.4142  # 1 / tan(45 / 2)
LAYERS = [(17.0, 0.75), (23.0, 0.5), (31.0, 0.32)]
ROWS, COLS, HALF, MAX_CUBES = 18, 32, 2.15, 6
GLYPH = (2 * HALF / COLS, 2 * HALF / ROWS)


def linear(rgb, turn=0):
    r, g, b = (rgb >> 16 & 255) / 255, (rgb >> 8 & 255) / 255, (rgb & 255) / 255
    if turn:
        high, low = max(r, g, b), min(r, g, b)
        span = high - low
        if span:
            hue = (g - b) / span if high == r else 2 + (b - r) / span if high == g else 4 + (r - g) / span
            r, g, b = (high - span * min(max(min((n + hue + turn / 60) % 6, 4 - (n + hue + turn / 60) % 6), 0), 1) for n in (5, 3, 1))
    return r ** 2.2, g ** 2.2, b ** 2.2


def undo_exposure(v):
    return -math.log(1 - min(v, 0.98)) / 1.5


class Program:
    def __init__(self, vertex, fragment):
        self.id = GL.glCreateProgram()
        for kind, text in ((GL.GL_VERTEX_SHADER, vertex), (GL.GL_FRAGMENT_SHADER, fragment)):
            shader = GL.glCreateShader(kind)
            GL.glShaderSource(shader, "#version 330 core\n" + text)
            GL.glCompileShader(shader)
            if not GL.glGetShaderiv(shader, GL.GL_COMPILE_STATUS):
                raise RuntimeError(GL.glGetShaderInfoLog(shader).decode())
            GL.glAttachShader(self.id, shader)
        GL.glLinkProgram(self.id)
        if not GL.glGetProgramiv(self.id, GL.GL_LINK_STATUS):
            raise RuntimeError(GL.glGetProgramInfoLog(self.id).decode())
        self.places = {}

    def use(self, **values):
        GL.glUseProgram(self.id)
        for name, v in values.items():
            if name not in self.places:
                self.places[name] = GL.glGetUniformLocation(self.id, name)
            at = self.places[name]
            if at < 0:
                continue
            if isinstance(v, int):
                GL.glUniform1i(at, v)
            elif isinstance(v, float):
                GL.glUniform1f(at, v)
            elif isinstance(v, np.ndarray):
                GL.glUniform4fv(at, len(v), v)
            elif len(v) == 2:
                GL.glUniform2f(at, *v)
            else:
                GL.glUniform3f(at, *v)


def texture(filter_, wrap=GL.GL_CLAMP_TO_EDGE):
    t = GL.glGenTextures(1)
    GL.glBindTexture(GL.GL_TEXTURE_2D, t)
    GL.glTexParameteri(GL.GL_TEXTURE_2D, GL.GL_TEXTURE_MIN_FILTER, filter_)
    GL.glTexParameteri(GL.GL_TEXTURE_2D, GL.GL_TEXTURE_MAG_FILTER, GL.GL_NEAREST if filter_ == GL.GL_NEAREST else GL.GL_LINEAR)
    GL.glTexParameteri(GL.GL_TEXTURE_2D, GL.GL_TEXTURE_WRAP_S, wrap)
    GL.glTexParameteri(GL.GL_TEXTURE_2D, GL.GL_TEXTURE_WRAP_T, wrap)
    return t


class Table:
    """An array the shaders can read: four numbers per texel, 1024 texels per row."""

    def __init__(self):
        self.id, self.rows = texture(GL.GL_NEAREST), 0

    def fill(self, data):
        rows = max(1, -(-len(data) // 1024))
        if len(data) != rows * 1024:
            full = np.zeros((rows * 1024, 4), np.float32)
            full[:len(data)] = data
            data = full
        GL.glBindTexture(GL.GL_TEXTURE_2D, self.id)
        if rows != self.rows:
            GL.glTexImage2D(GL.GL_TEXTURE_2D, 0, GL.GL_RGBA32F, 1024, rows, 0, GL.GL_RGBA, GL.GL_FLOAT, data)
            self.rows = rows
        else:
            GL.glTexSubImage2D(GL.GL_TEXTURE_2D, 0, 0, 0, 1024, rows, GL.GL_RGBA, GL.GL_FLOAT, data)

    def free(self):
        GL.glDeleteTextures([self.id])


class Layer:
    """A picture to draw into and read back."""

    def __init__(self, w, h, depth=False):
        self.w, self.h = max(1, w), max(1, h)
        self.tex = texture(GL.GL_NEAREST if depth else GL.GL_LINEAR)
        inside, kind, number = (GL.GL_DEPTH_COMPONENT24, GL.GL_DEPTH_COMPONENT, GL.GL_UNSIGNED_INT) if depth else (GL.GL_R11F_G11F_B10F, GL.GL_RGB, GL.GL_FLOAT)
        GL.glTexImage2D(GL.GL_TEXTURE_2D, 0, inside, self.w, self.h, 0, kind, number, None)
        self.fbo = GL.glGenFramebuffers(1)
        GL.glBindFramebuffer(GL.GL_FRAMEBUFFER, self.fbo)
        GL.glFramebufferTexture2D(GL.GL_FRAMEBUFFER, GL.GL_DEPTH_ATTACHMENT if depth else GL.GL_COLOR_ATTACHMENT0, GL.GL_TEXTURE_2D, self.tex, 0)
        if depth:
            GL.glDrawBuffer(GL.GL_NONE)
            GL.glReadBuffer(GL.GL_NONE)

    def free(self):
        GL.glDeleteFramebuffers(1, [self.fbo])
        GL.glDeleteTextures([self.tex])


def bind(unit, tex):
    GL.glActiveTexture(GL.GL_TEXTURE0 + unit)
    GL.glBindTexture(GL.GL_TEXTURE_2D, tex)


class Shape:
    """What a cube looks like and how it bumps into things. Every shape is a ring of corners joined to another ring, or to a point, above it.
    Sizes are measured in half cubes, from the centre of the weight."""
    MESH = 64  # where the triangles start in the table; before that is which way each side's text runs and which way it stands

    def __init__(self, n, bottom, top, low, high, stretch=1.0):
        angle = math.tau * (np.arange(n) + 0.5) / n
        rings = [np.column_stack((np.sin(angle) * r * stretch, np.full(n, y), np.cos(angle) * r)) for r, y in ((bottom, low), (top, high)) if r]
        self.corners = np.concatenate(rings if top else (*rings, [(0, high, 0)]))
        ring = [(k, (k + 1) % n) for k in range(n)]
        sides = [(a, b, n + b, n + a) if top else (a, b, n) for a, b in ring] + [tuple(range(n))] + ([tuple(range(n, 2 * n))] if top else [])
        edges = np.array(ring + [(k, n + k if top else n) for k in range(n)] + ([(n + a, n + b) for a, b in ring] if top else []))
        self.starts, self.ends = self.corners[edges[:, 0]], self.corners[edges[:, 1]]
        flat = [self.side(corners) for corners in sides]  # facing, text direction, up
        self.out = np.array([f[0] for f in flat])
        self.far = np.array([way @ self.corners[c[0]] for way, c in zip(self.out, sides)])
        self.side_ways = self.different(self.out)
        self.edge_ways = self.different((self.ends - self.starts) / np.linalg.norm(self.ends - self.starts, axis=1)[:, None])
        self.radius = float(np.linalg.norm(self.corners, axis=1).max())
        self.bulk = n * math.sin(math.tau / n) * stretch * (high - low) * (bottom * bottom + bottom * top + top * top) / 48  # weight compared with a cube

        rows = [self.lines(self.corners[list(c)], *f, i) for i, (c, f) in enumerate(zip(sides, flat))]
        # on a round shape the lines run right round it; otherwise each side has its own text
        blocks = [[np.concatenate([rows[k][r] for k in reversed(range(n))]) for r in range(len(rows[0]))], *rows[n:]] if n > 8 else rows
        # each letter: place, side; and the number of its line, for each block
        self.text = [(np.concatenate(lines), np.repeat(np.arange(len(lines)), [len(line) for line in lines])) for lines in blocks]
        mesh = [self.corners[c[j]] for c in sides for i in range(2, len(c)) for j in (0, i - 1, i)]
        self.count = len(mesh)
        self.texels = np.zeros((self.MESH + len(mesh), 4), np.float32)
        self.texels[:2 * len(flat), :3] = [v for _, right, up in flat for v in (right, up)]
        self.texels[self.MESH:, :3] = mesh

    def side(self, corners):
        a, b, c = self.corners[list(corners[:3])]
        way = np.cross(b - a, c - a)
        way /= math.copysign(np.linalg.norm(way), way @ a)
        up = np.array((0, 0, math.copysign(1, way[1]))) if abs(way[1]) > 0.9 else np.array((0, 1, 0)) - way * way[1]
        up /= np.linalg.norm(up)
        return way, np.cross(way, up), up

    @staticmethod
    def different(ways):
        kept = []
        for way in ways:
            if all(abs(way @ k) < 0.9999 for k in kept):
                kept.append(way)
        return np.array(kept)

    @staticmethod
    def lines(corners, way, right, up, number):
        """Places for as many letters as fit on a side, line by line."""
        wide, tall = 2 / COLS, 2 / ROWS
        points = [(float(c @ right), float(c @ up)) for c in corners]
        high = max(y for _, y in points)
        height = high - min(y for _, y in points)

        def span(y):
            xs = [ax + (bx - ax) * (y - ay) / (by - ay) for (ax, ay), (bx, by) in zip(points, points[1:] + points[:1])
                  if abs(ay - by) > 1e-4 and min(ay, by) - 1e-4 <= y <= max(ay, by) + 1e-4]
            return min(xs), max(xs)
        count, found = int(height / tall + 0.01), []
        for row in range(count):
            y = high - (height - count * tall) / 2 - (row + 0.5) * tall
            above, below = span(y + tall / 2), span(y - tall / 2)
            left, end = max(above[0], below[0]), min(above[1], below[1])
            fit = max(0, int((end - left) / wide + 0.01))
            x = (left + end) / 2 + (np.arange(fit) + 0.5 - fit / 2) * wide
            found.append(np.column_stack((way * (way @ corners[0]) + up * y + right * x[:, None], np.full(fit, number))))
        return found


SOLIDS = dict(zip(SHAPES, (Shape(4, 1.41422, 1.41422, -1, 1), Shape(4, 1.0225, 1.0225, -0.723, 0.723, 1.946), Shape(16, 1.2, 0, -0.575, 1.725),
                           Shape(6, 1.2, 1.2, -0.95, 0.95), Shape(16, 0.962, 0.962, -1.1, 1.1), Shape(4, 1.556, 0, -0.525, 1.575))))


class Cube:
    """Assembles, turns, travels, explodes, drifts away, then is reborn with new code."""

    def __init__(self, code, age, kind, solids):
        self.code, self.kind, self.solids, self.age, self.table, self.places, self.travel, self.size, self.reach = code, kind, solids, age, Table(), Table(), 0.0, 1.0, 1.0
        self.reset()

    def reset(self):
        r = random.uniform
        self.home = r(-0.7, 0.7), r(-1.3, 1.3), r(15, 18.5)  # a little out of line, so a row of cubes looks natural
        axis = np.array((r(-0.6, 0.6), random.choice((-1, 1)), r(-0.35, 0.35)))
        self.spin = [float(v) for v in axis / np.linalg.norm(axis) * 1e-3]  # along the axis, in radians a second
        self.omega, self.exploded, self.placed, self.blast = r(0.2, 0.32), False, False, 0.0
        self.free = 99.0  # seconds since another cube last knocked it
        self.nearest, self.squeezed = 99.0, 0.0  # how near it may come now, and how long a wave has pressed it against the screen
        self.pos, self.vel, self.turn = list(self.home), [0.0, 0.0, 0.0], (0.0, 0.0, 0.0, 1.0)
        way = [r(low, low + 0.4) * random.choice((-1, 1)) for low in (0.5, 0.4, 0.4)]
        self.heading = [v / math.hypot(*way) for v in way]
        self.write()

    def write(self):
        """Covers its sides with new code."""
        self.shape = SOLIDS[self.kind]
        parts, words, number = [], [], 0
        for cells, line in self.shape.text:
            packed, token = self.code.take(len(cells))
            # each word is one rigid fragment, so it stays readable as it floats away
            first = np.ones(len(cells), bool)
            first[1:] = (line[1:] != line[:-1]) | (token[1:] != token[:-1])
            word = np.cumsum(first) - 1
            place = cells[:, :3] * HALF
            middle = np.column_stack([np.bincount(word, place[:, i]) for i in range(3)]) / np.bincount(word)[:, None]
            rnd = np.random.rand(len(middle), 4)
            glyph = np.column_stack((place, packed, middle[word], cells[:, 3] + 32 * (number + word), rnd[word]))
            words.append(np.column_stack((middle, rnd)))
            number += len(middle)
            parts.append(glyph[(packed & 255) != 32])
        data = np.concatenate(parts).astype(np.float32)
        self.count = len(data)
        self.table.fill(data.reshape(-1, 4))
        self.words = np.concatenate(words)
        self.places.fill(np.zeros((len(self.words), 4), np.float32))

    @staticmethod
    def build(s):
        return min(s["BuildTime"], s["ExplodeAfter"] * 0.8) if s["Explode"] else float(s["BuildTime"])

    def step(self, dt, s, burst, slot, aspect, sea):
        """True at the moment it explodes."""
        self.age += dt
        scale, self.reach = fit(s, aspect)
        self.size = size_of(s, slot) * scale
        if self.kind != s[f"Cube{slot + 1}Shape"] and not self.exploded:
            self.kind = s[f"Cube{slot + 1}Shape"]
            self.write()
        if self.age < 0:
            return False
        if self.exploded:
            # the pieces keep the cube's momentum for a while
            self.pos = [p + v * dt for p, v in zip(self.pos, self.vel)]
            self.vel = [v * math.exp(-dt * 0.5) for v in self.vel]
            if self.age > self.blast + s["FloatTime"]:
                self.age, self.kind = 0.0, s[f"Cube{slot + 1}Shape"]
                self.reset()
            return False
        self.rotate(dt, self.omega * s["CubeSpin"] / 100)
        self.move(dt, s, slot, aspect)
        crushed = self.ride(sea, dt)
        if (s["Explode"] and self.age >= s["ExplodeAfter"]) or ((burst or crushed) and self.age >= self.build(s)):
            self.exploded, self.blast = True, self.age
            self.burst(s["ExplodePower"] / 100)
        return self.exploded

    def ride(self, sea, dt):
        """A wave lifts the corners it gets under, which also tips the cube over. True once it has been squeezed against the screen."""
        half, lifted, deepest = HALF * self.size, False, 0.0
        for x, y in ((-1, -1), (1, -1), (-1, 1), (1, 1)) if sea.moves() else ():
            arm = x * 0.45 * half, y * 0.45 * half, 0.45 * half
            under = self.pos[2] + half - sea.depth(self.pos[0] + arm[0], self.pos[1] + arm[1])
            deepest = max(deepest, under)
            push = 18 * min(under, 3) + 5 * self.vel[2]
            if under > 0 and push > 0:
                lifted = True
                self.vel[2] -= push * dt / 4
                self.spin = [v + t * 1.5 / half ** 2 for v, t in zip(self.spin, cross(arm, (0, 0, -push * dt / 4)))]
        # it may come nearer than on its own path while a wave carries it, and backs off slowly afterwards
        wall = self.wall()
        self.nearest = wall if lifted else self.nearest + 3 * dt
        self.squeezed = self.squeezed + dt if lifted and deepest > 0.5 and self.pos[2] < wall + 0.4 else 0.0
        return self.squeezed > 0.1

    def wall(self):
        """The nearest it can get to the screen."""
        return 4.5 + 3 * self.size

    def burst(self, power):
        """Every word gets its own way to fly, on top of what the cube was doing. Measured from the centre, in cube sizes."""
        rnd = self.words[:, 3:]
        self.place = self.words[:, :3] @ self.sides() * 0.91
        way = self.place + (rnd[:, :3] - 0.5) * 2.4
        way /= np.linalg.norm(way, axis=1)[:, None]
        self.drift = (way * (0.22 + 0.5 * rnd[:, 3] ** 2 + 0.12 * rnd[:, 0])[:, None] + np.cross(self.spin, self.place) * 0.6) * power - (0, 0, 0.1)
        self.rush = way * (power * (0.65 + 1.43 * rnd[:, 2]))[:, None]
        self.turned, self.rate = np.zeros(len(way)), (rnd[:, 1] - 0.5) * 0.9

    def scatter(self, cubes, dt, s):
        """Moves the parts. They bounce off cubes that are still whole, and push them a little."""
        self.place += (self.drift + self.rush) * dt
        self.rush *= math.exp(-dt * 1.3)
        self.turned += self.rate * dt
        weight = self.weight() / len(self.place)
        for cube in cubes:
            half, skin = HALF * cube.size, 0.12 * self.size
            block = half * cube.cover(s) if s["CubesCollide"] else 0
            if block <= 0:
                continue
            sides, arm = cube.sides(), self.place * self.size + np.subtract(self.pos, cube.pos)
            hit = np.nonzero((arm * arm).sum(1) < (cube.shape.radius * block + 2 * skin) ** 2)[0]
            # each leaves through the side it is nearest to
            out = cube.shape.out @ sides
            gaps = arm[hit] @ out.T - cube.shape.far * block
            gap = gaps.max(1)
            close = gap < skin
            hit = hit[close]
            if not len(hit):
                continue
            arm, normal = arm[hit], out[gaps[close].argmax(1)]
            self.place[hit] += normal * (np.minimum(skin - gap[close], 10 * dt) / self.size)[:, None]
            speed = np.array(self.vel) + (self.drift[hit] + self.rush[hit]) * self.size - cube.vel - np.cross(cube.spin, arm)
            closing = np.minimum((speed * normal).sum(1), 0)
            back = np.where(closing < 0, np.maximum(-1.6 * (self.rush[hit] * normal).sum(1), 0), 0)
            self.rush[hit] += normal * back[:, None]
            self.drift[hit] += normal * (-1.6 * closing / self.size - back)[:, None]
            rate = self.rate[hit]
            self.rate[hit] = np.where(closing < 0, -np.copysign(np.minimum(3, np.abs(rate) - 0.5 * closing), rate), rate)
            push = normal * (1.6 * weight * closing)[:, None]
            cube.vel = [float(v) for v in cube.vel + push.sum(0) / cube.weight()]
            cube.spin = [float(v) for v in cube.spin + np.cross(arm, push).sum(0) * 1.5 / (cube.weight() * half ** 2)]
        self.places.fill(np.column_stack((self.place, self.turned)).astype(np.float32))

    def weight(self):
        return (HALF * self.size) ** 3 * self.shape.bulk

    def cover(self, s):
        """How much of the solid block inside is there: it grows as the code settles and is gone after the blast."""
        if self.age < 0 or self.exploded:
            return 0.0
        charge = min(max((self.age - s["ExplodeAfter"]) / 1.8 + 1, 0.0), 1.0) if s["Explode"] else 0.0
        return min(max(self.age / self.build(s) * 4 - 3, 0.0), 1.0) * (1 - 0.09 * charge * charge * (3 - 2 * charge))

    def room(self, z, aspect):
        """How far a cube may go to the sides at a given distance."""
        return [max(0.0, v - 2.7 * self.size) * self.reach for v in (z / FOV * aspect, z / FOV)]

    def rotate(self, dt, usual):
        """A hit changes the spin at once; the cube then slowly gets back to its usual rate, about its new axis."""
        rate = math.hypot(*self.spin)
        if rate < 1e-5:
            return
        now = min(6.0, usual + (rate - usual) * math.exp(-dt * 0.25) if self.placed else usual)
        self.spin = [v / rate * now for v in self.spin]
        if now < 1e-5:
            return
        h, d, (x, y, z, w) = math.sin(now * dt / 2) / now, math.cos(now * dt / 2), self.turn
        a, b, c = (v * h for v in self.spin)
        q = d * x + a * w + b * z - c * y, d * y - a * z + b * w + c * x, d * z + a * y - b * x + c * w, d * w - a * x - b * y - c * z
        size = math.hypot(*q)
        self.turn = tuple(v / size for v in q)

    def move(self, dt, s, slot, aspect):
        speed, total, how = s["CubeSpeed"] / 100, max(1, s["CubeCount"]), s["CubeMove"]
        near = max(17 - 6 * self.reach, 7 + 3.7 * self.size)
        far = max(near, 17 + 9 * self.reach)
        rest = ((slot + 0.5) / total * 2 - 1) * 3.5 * aspect + self.home[0], self.home[1], self.home[2]
        self.travel += dt * speed * 0.25
        if how == "Bounce":
            if not self.placed:
                self.pos, self.vel, self.placed = list(rest), [v * speed * 1.2 for v in self.heading], True
            self.bounce(dt, speed * 1.2, aspect, near, far)
            self.goal = tuple(self.pos)
            return
        # towards you and away again, each cube in its own time
        depth = near + (far - near) * (0.5 + 0.5 * math.sin(self.travel * 0.8 + slot * 2.4))
        rx, ry = self.room(depth, aspect)
        a, sin, cos = self.travel + slot * math.tau / total, math.sin, math.cos
        if how == "Circle":
            target = cos(a) * rx, sin(a) * ry, depth
        elif how == "FigureEight":
            target = sin(a) * rx, sin(2 * a) * ry, depth
        elif how == "SideToSide":
            target = sin(a) * rx, rest[1], depth
        elif how == "UpDown":
            target = rest[0], sin(a) * ry, depth
        elif how == "Wander":
            target = (sin(a * 0.9) * 0.6 + sin(a * 1.7 + slot * 2) * 0.4) * rx, (cos(a * 1.3) * 0.6 + sin(a * 0.7 + slot) * 0.4) * ry, depth
        else:
            target = rest
        if not self.placed:
            self.pos, self.goal, self.placed = list(target), target, True
        # drawn along the path as if by a spring; a knocked cube flies wherever the hit sent it before that takes hold again
        self.free += dt
        hold = min(1.0, self.free / 5) ** 2
        along = [min(max((t - g) / dt, -6), 6) if dt > 0 else 0.0 for t, g in zip(target, self.goal)]
        self.goal = target
        self.vel = [v + ((t - p) * 1.5 + (w - v) * 2) * hold * dt for v, t, p, w in zip(self.vel, target, self.pos, along)]
        self.pos = [p + v * dt for p, v in zip(self.pos, self.vel)]
        self.stay(dt, aspect, near, far)

    def bounce(self, dt, usual, aspect, near, far):
        """Straight on, in all three directions, until a wall or another cube is in the way."""
        # a knock can take nearly all of a cube's speed, so it picks up again
        pace = math.hypot(*self.vel)
        gain = 1 + (usual / pace - 1) * (1 - math.exp(-dt)) if pace >= 0.01 else 0
        self.vel = [v * gain for v in self.vel] if gain else [0.0, 0.0, usual]
        self.pos = [p + v * dt for p, v in zip(self.pos, self.vel)]
        self.stay(dt, aspect, near, far)

    def stay(self, dt, aspect, near, far):
        place = self.pos
        rx, ry = self.room(min(max(place[2], near), far), aspect)
        if place[2] < near:  # carried by a wave: stay in sight
            pull = (near - place[2]) * 0.3 * dt
            self.vel = [self.vel[0] - place[0] * pull, self.vel[1] - place[1] * pull, self.vel[2]]
            near = min(max(self.nearest, self.wall()), near)
        for i, (low, high) in enumerate(((-rx, rx), (-ry, ry), (near, far))):
            if not low <= place[i] <= high:
                self.vel[i] = math.copysign(self.vel[i], 1 if place[i] < low else -1)
                # glides back in if a changed setting has left it far outside
                place[i] += min(max(min(max(place[i], low), high) - place[i], -12 * dt), 12 * dt)

    def sides(self):
        """The directions its three pairs of faces point in."""
        x, y, z, w = self.turn
        return np.array(((1 - 2 * (y * y + z * z), 2 * (x * y + z * w), 2 * (x * z - y * w)), (2 * (x * y - z * w), 1 - 2 * (x * x + z * z), 2 * (y * z + x * w)),
                         (2 * (x * z + y * w), 2 * (y * z - x * w), 1 - 2 * (x * x + y * y))))

    def free_tables(self):
        self.table.free()
        self.places.free()

    def place_now(self):
        """Where it is and how it is turned, for the shaders."""
        x, y, z, w = self.turn
        sin = math.hypot(x, y, z)
        return dict(center=tuple(self.pos), axis=(x / sin, y / sin, z / sin) if sin > 1e-5 else (0.0, 1.0, 0.0), angle=2 * math.atan2(sin, w), size=float(self.size))

    def draw_box(self, program, s):
        """Draws the block that dims what is behind the cube. All cubes do this before anything else is drawn."""
        cover = self.cover(s)
        if cover:
            bind(4, self.solids[self.kind].id)
            program.use(**self.place_now(), cover=float(cover), flash=2)
            GL.glDrawArrays(GL.GL_TRIANGLES, 0, self.shape.count)

    def draw(self, program, s):
        if self.age < 0:
            return
        blast = self.blast if self.exploded else float(s["ExplodeAfter"]) if s["Explode"] else self.age + 1000
        bind(1, self.places.id)
        bind(0, self.table.id)
        bind(4, self.solids[self.kind].id)
        program.use(**self.place_now(), age=float(self.age), explodeAt=float(blast),
                    lifeEnd=float(blast + s["FloatTime"]), power=s["ExplodePower"] / 100,
                    build=float(self.build(s)), fade=float(min(7, s["FloatTime"] * 0.4)), flash=1)
        GL.glDrawArraysInstanced(GL.GL_TRIANGLE_STRIP, 0, 4, 1)
        program.use(flash=0)
        GL.glDrawArraysInstanced(GL.GL_TRIANGLE_STRIP, 0, 4, self.count)


def size_of(s, slot):
    """The size a cube is drawn at, where 1 is normal."""
    return min(max(s["CubeSize"] * s[f"Cube{slot + 1}Size"] / 10000, 0.15), 2.5)


def fit(s, aspect):
    """Cubes that bounce off each other need space, so a crowd gets more room to move in and shrinks if the screen still cannot hold it."""
    reach, count = s["CubeRange"] / 100, int(s["CubeCount"])
    if count < 2 or not s["CubesCollide"]:
        return 1.0, reach
    load = (sum(size_of(s, i) ** 3 for i in range(count)) / (8 * min(max(aspect, 0.4), 2))) ** (1 / 3)
    return 1 / max(1.0, load), max(reach, min(1.0, load))


def touch(a, b, p, q):
    """Whether two turned cubes touch: (direction from a to b, how far they are inside each other) or None."""
    one, two = a.shape, b.shape
    if math.dist(a.pos, b.pos) > HALF * (one.radius * a.size + two.radius * b.size):
        return None  # corners cannot reach
    # two solid shapes are apart exactly when a direction one of their sides faces, or one square to an edge of both, shows a gap
    u, v = (one.edge_ways @ p)[:, None], (two.edge_ways @ q)[None]
    both = np.stack((u[..., 1] * v[..., 2] - u[..., 2] * v[..., 1], u[..., 2] * v[..., 0] - u[..., 0] * v[..., 2], u[..., 0] * v[..., 1] - u[..., 1] * v[..., 0]), -1).reshape(-1, 3)
    length = np.sqrt((both * both).sum(1))
    square = length > 0.01  # parallel edges say nothing new
    ways = np.concatenate((one.side_ways @ p, two.side_ways @ q, both[square] / length[square, None]))
    first, second = (one.corners @ p * (HALF * a.size) + a.pos) @ ways.T, (two.corners @ q * (HALF * b.size) + b.pos) @ ways.T
    ahead, behind = first.max(0) - second.min(0), second.max(0) - first.min(0)
    inside = np.minimum(ahead, behind)
    least = int(inside.argmin())
    if inside[least] <= 0:
        return None
    return [float(w) if ahead[least] <= behind[least] else -float(w) for w in ways[least]], float(inside[least])


def dot(p, q):
    return p[0] * q[0] + p[1] * q[1] + p[2] * q[2]


def cross(p, q):
    return p[1] * q[2] - p[2] * q[1], p[2] * q[0] - p[0] * q[2], p[0] * q[1] - p[1] * q[0]


def edges_inside(cube, sides, other, axes):
    """The ends of the parts of one cube's edges that are inside the other."""
    one, two = (ends @ sides * (HALF * cube.size) + cube.pos for ends in (cube.shape.starts, cube.shape.ends))
    out = other.shape.out @ axes
    room, run = other.shape.far * (HALF * other.size) - (one - other.pos) @ out.T, (two - one) @ out.T
    flat = np.abs(run) < 1e-6
    at = room / np.where(flat, 1, run)
    low = np.where(run < 0, at, 0).max(1, where=~flat, initial=0)
    high = np.where(run > 0, at, 1).min(1, where=~flat, initial=1)
    real = (low <= high) & ~(flat & (room < 0)).any(1)
    way = two - one
    return np.concatenate([(one + way * t[:, None])[real] for t in (low, high)])


def hit(a, b, most):
    """Knocks two touching cubes apart. Where they touch decides how the hit changes their spin."""
    p, q = a.sides(), b.sides()
    found = touch(a, b, p, q)
    if not found:
        return
    way, depth = found
    ends = np.concatenate((edges_inside(a, p, b, q), edges_inside(b, q, a, p)))
    place = [float(v) for v in (ends if len(ends) else np.array((a.pos, b.pos))).mean(0)]
    parts = []
    for cube, sign in ((a, -1), (b, 1)):
        half = HALF * cube.size
        ease = 1 / cube.weight()  # the bigger one is heavier, so it gives way less
        parts.append((cube, sign, ease, 1.5 * ease / half ** 2, [v - c for v, c in zip(place, cube.pos)]))

    def give(along):
        return sum(ease + turn * dot(c, c) for _, _, ease, turn, arm in parts for c in (cross(arm, along),))

    def push(along, much):
        for cube, sign, ease, turn, arm in parts:
            cube.vel = [v + sign * much * ease * w for v, w in zip(cube.vel, along)]
            cube.spin = [v + sign * much * turn * c for v, c in zip(cube.spin, cross(arm, along))]

    def slide():
        one, two = ([v + c for v, c in zip(cube.vel, cross(cube.spin, arm))] for cube, _, _, _, arm in parts)
        return [u - v for u, v in zip(one, two)]

    closing = dot(slide(), way)
    if closing > 0.2:
        a.free = b.free = 0.0
    if closing > 0:
        much = (1.95 if closing > 0.2 else 1) * closing / give(way)  # cubes that only lean on each other do not rattle
        push(way, much)
        # the surfaces rub, which turns a glancing hit into spin
        left = slide()
        straight = dot(left, way)
        rub = [v - straight * w for v, w in zip(left, way)]
        pace = math.hypot(*rub)
        if pace > 1e-4:
            rub = [v / pace for v in rub]
            push(rub, min(pace / give(rub), 0.35 * much))
    # cubes that appear inside each other slide apart instead of jumping
    apart = min(depth, most) / (parts[0][2] + parts[1][2])
    for cube, sign, ease, _, _ in parts:
        cube.pos = [v + sign * apart * ease * w for v, w in zip(cube.pos, way)]


def collide(cubes, dt, s):
    """Solid cubes, however they move, knock each other away and set each other spinning."""
    most = 2 * (s["CubeSpeed"] / 100 * 1.2 + 2) * dt
    solid = [c for c in cubes if s["CubesCollide"] and c.age >= 0 and not c.exploded]
    for i, a in enumerate(solid):
        for b in solid[i + 1:]:
            hit(a, b, most)
    for cube in cubes:
        if cube.exploded:
            cube.scatter(cubes, dt, s)


class Sea:
    """The surface the rain runs over. Waves swell towards you, and every blast or ripple sends a ring across it. scene.glsl draws the same surface."""
    STILL = 28

    def __init__(self):
        self.rings = []  # where it started, how old it is, how strong it was
        self.strength = self.front = self.ripple = self.phase = self.wait = 0.0

    def moves(self):
        return self.strength > 0 or self.ripple > 0 and self.rings

    def step(self, dt, s, aspect):
        self.strength, self.front, self.ripple = s["WaveStrength"] / 100, 16 - 12 * s["WaveClose"] / 100, s["RippleStrength"] / 100
        self.phase = (self.phase + dt * s["WaveSpeed"] / 100) % (20 * math.pi)  # the waves repeat after this, so the numbers stay small
        self.rings = [(x, y, age + dt, power) for x, y, age, power in self.rings if age < 9]
        self.wait += dt
        if s["RippleEvery"] and self.wait >= s["RippleEvery"]:
            self.wait = 0.0
            self.ring(random.uniform(-5, 5) * aspect, random.uniform(-5, 5), 1.0)

    def ring(self, x, y, power):
        self.rings = [*self.rings[1 - MAX_CUBES:], (x, y, 0.0, power)]

    def rings_now(self):
        """Where each started, how wide it is now and how strong it still is."""
        return [(x, y, age * 4.2, power * math.exp(-age * 0.6)) for x, y, age, power in self.rings]

    def lift(self, x, y):
        t, sin = self.phase, math.sin
        swell = 0.5 + 0.34 * sin(x * 0.30 + y * 0.13 - t * 0.9) + 0.09 * sin(y * 0.26 - x * 0.17 - t * 0.6 + 1.7) + 0.07 * sin(x * 0.08 - y * 0.41 - t * 1.1 + 4)
        lift = math.tanh(2 * self.strength * swell ** 3)
        for a, b, radius, power in self.rings_now():
            off = math.hypot(x - a, y - b) - radius
            lift += self.ripple * power * 0.45 * math.exp(-off * off / 2.5) * math.cos(off * 1.2)
        return min(max(lift, -0.15), 1.0)

    def depth(self, x, y):
        """How far off the surface is behind a point."""
        # the shader draws a crest together, so what is seen here started a little further out
        near = self.STILL + (self.front - self.STILL) * self.lift(x, y)
        together = 1 + (near / self.STILL - 1) * 0.35
        return self.STILL + (self.front - self.STILL) * self.lift(x / together, y / together)


class Scene:
    """The whole picture for one screen."""

    def __init__(self, store, display, code):
        self.store, self.display, self.code = store, display, code
        with open(os.path.join(HERE, "scene.glsl"), encoding="utf-8") as f:
            part = dict(re.findall(r"^//# (\w+)\n(.*?)(?=^//# |\Z)", f.read(), re.M | re.S))
        self.rain = Program(part["common"] + part["glyph"] + part["rain"], part["ink"])
        self.cube = Program(part["common"] + part["glyph"] + part["cube"], part["ink"])
        self.down, self.blur, self.final = (Program(part["full"], part[n]) for n in ("down", "blur", "final"))
        self.vao = GL.glGenVertexArrays(1)
        self.atlas = self.draw_atlas()
        text = np.concatenate([code.take(180, rain=True)[0] for _ in range(160)])
        text = text[(text & 255) != 32]
        self.text_len = len(text)
        self.letters, self.columns = Table(), Table()
        self.letters.fill(np.column_stack((text, text, text, text)).astype(np.float32))
        self.size, self.layers, self.cubes = None, [], None
        self.seed = random.randrange(1 << 30)
        self.layout, self.sea = None, Sea()
        self.solids = {name: Table() for name in SOLIDS}
        for name, solid in self.solids.items():
            solid.fill(SOLIDS[name].texels)
        self.settings, self.bursts = store.of(display), store.bursts
        self.time = self.turned = self.phase = self.hue = 0.0
        self.now, self.jump = self.view(self.settings), np.zeros(4)

    @staticmethod
    def draw_atlas():
        cw, ch = 72, 128
        pic = cairo.ImageSurface(cairo.FORMAT_A8, cw * 16, ch * 6)
        c = cairo.Context(pic)
        c.select_font_face("monospace", cairo.FONT_SLANT_NORMAL, cairo.FONT_WEIGHT_BOLD)
        c.set_font_size(104)
        up, down, _, wide, _ = c.font_extents()
        c.set_font_size(104 * min(1, 70 / wide, 124 / (up + down)))
        up, down, _, wide, _ = c.font_extents()
        for i in range(1, 95):
            letter = chr(32 + i)
            c.move_to(i % 16 * cw + (cw - c.text_extents(letter).x_advance) / 2, i // 16 * ch + (ch + up - down) / 2)
            c.show_text(letter)
        pic.flush()
        data = np.frombuffer(pic.get_data(), np.uint8).reshape(ch * 6, pic.get_stride())
        t = texture(GL.GL_LINEAR_MIPMAP_LINEAR)
        GL.glTexParameteri(GL.GL_TEXTURE_2D, GL.GL_TEXTURE_MAX_LEVEL, 4)
        GL.glPixelStorei(GL.GL_UNPACK_ALIGNMENT, 1)
        GL.glTexImage2D(GL.GL_TEXTURE_2D, 0, GL.GL_R8, cw * 16, ch * 6, 0, GL.GL_RED, GL.GL_UNSIGNED_BYTE, data[:, :cw * 16].copy())
        GL.glGenerateMipmap(GL.GL_TEXTURE_2D)
        return t

    def resize(self, w, h):
        self.size, self.aspect, self.layout = (w, h, self.settings["Detail"]), w / h, None
        for layer in self.layers:
            layer.free()
        w, h = w * self.settings["Detail"] // 100, h * self.settings["Detail"] // 100  # drawn at this size, scaled up at the end
        self.layers = [Layer(w, h)] + [Layer(w // n, h // n) for n in (4, 4, 16, 16)] + [Layer(w, h, depth=True)]
        if self.cubes is None:
            # spread the cubes through the cycle so their explosions take turns
            s, self.cubes = self.settings, []
            cycle, phase = s["ExplodeAfter"] + s["FloatTime"], random.random() * min(6, s["ExplodeAfter"] / 4)
            for i in range(s["CubeCount"]):
                age = i * min(cycle / s["CubeCount"], 25) if s["Explode"] else -i * 2
                if s["Explode"] and age > s["ExplodeAfter"]:
                    age -= cycle
                self.cubes.append(Cube(self.code, age - phase, s[f"Cube{i + 1}Shape"], self.solids))

    @staticmethod
    def shift(s):
        """Furthest the view slides sideways, in world units."""
        return 0 if s["ViewMove"] in ("Still", "Spin", "Sway", "Zoom") else s["ViewAmount"] / 25 * (0.7 if s["ViewMove"] == "Drift" else 1)

    def view(self, s):
        """Slide x and y, turn in radians, zoom."""
        p, size, how, sin = self.phase, self.shift(s), s["ViewMove"], math.sin
        a = p * 0.4
        return np.array({
            "Drift": (sin(p * 0.07) * size, sin(p * 0.053) * size * 0.57, 0, 1),
            "Circle": (math.cos(a) * size, sin(a) * size, 0, 1),
            "SideToSide": (sin(a) * size, 0, 0, 1),
            "UpDown": (0, sin(a) * size, 0, 1),
            "FigureEight": (sin(a) * size, sin(2 * a) * size * 0.6, 0, 1),
            "Spin": (0, 0, p * 0.1, 1),
            "Sway": (0, 0, sin(a) * s["ViewAmount"] / 100 * 0.8, 1),
            "Zoom": (0, 0, 0, 1 + (1 - math.cos(a)) * s["ViewAmount"] / 100),
        }.get(how, (0, 0, 0, 1)), float)

    def row_step(self, s):
        a = math.radians(s["RainAngle"] + self.turned)
        return self.cell * (0.88 * abs(math.cos(a)) + 0.6 * abs(math.sin(a)))

    def lay_rain(self, s):
        """Fill the view with lanes of rain, wide enough for its direction and for how far the view moves."""
        key = tuple(s[k] for k in ("RainAngle", "RainAmount", "RainLength", "TextSize", "RainBothWays", "ViewMove", "ViewAmount")) + (s["RainTurn"] != 0,)
        if key == self.layout:
            return
        self.layout = key
        r = np.random.default_rng(self.seed)  # same pattern each time, so dragging a slider does not flicker
        self.cell, self.max_len = 0.36 * s["TextSize"] / 100, max(4, int(44 * s["RainLength"] / 100))
        shift, a, near = 0.4 + self.shift(s), math.radians(s["RainAngle"]), LAYERS[0][0]
        cos, sin = abs(math.cos(a)), abs(math.sin(a))
        wide, tall = self.aspect / FOV + shift / near, 1 / FOV + shift / near
        across, self.half_run = cos * wide + sin * tall, sin * wide + cos * tall
        if s["RainTurn"] or s["ViewMove"] in ("Spin", "Sway"):
            across = self.half_run = math.hypot(wide, tall)
        drops = 0.62 * s["RainAmount"] / 100 * self.half_run / tall  # longer runs need more drops to look equally full
        parts = []
        for z, gain in LAYERS:
            x = np.arange(-across * z, across * z, self.cell * 0.95)
            x = np.repeat(x, int(drops) + (r.random(len(x)) < drops % 1))
            c = np.zeros((len(x), 8), np.float32)  # x z head len text gain way -
            c[:, 0], c[:, 1], c[:, 5] = x, z, gain
            c[:, 6] = np.where(r.random(len(x)) < 0.5, -1, 1) if s["RainBothWays"] else 1
            parts.append(c)
        self.drops = np.concatenate(parts)
        n = len(self.drops)
        self.fall = np.zeros(n, np.float32)
        self.respawn(np.arange(n), r)
        self.drops[:, 2] = r.random(n) * (2 * self.half_run * self.drops[:, 1] / self.row_step(s) + self.drops[:, 3])

    def respawn(self, which, r=np.random.default_rng()):
        n, d = len(which), self.drops
        d[which, 2] = -25 * r.random(n)
        d[which, 3] = np.maximum(3, (12 + 31 * r.random(n)) * self.max_len / 44)
        d[which, 4] = r.integers(self.text_len, size=n)
        self.fall[which] = 3.5 + 7 * r.random(n)

    def step(self, dt):
        s = self.store.of(self.display)
        dt *= s["Speed"] / 100
        self.time += dt
        self.hue = (self.hue + s["ColourCycle"] * dt) % 360 if s["ColourCycle"] else 0
        self.turned = (self.turned + s["RainTurn"] * dt) % 360 if s["RainTurn"] else 0
        self.phase += dt * s["ViewSpeed"] / 100
        target = self.view(s)
        if s is not self.settings:
            self.jump = self.now - target  # leftover from a settings change, eased away
            self.jump[2] = math.remainder(self.jump[2], math.tau)
            self.settings = s
        self.lay_rain(s)
        self.jump *= math.exp(-dt * 3)
        self.now = target + self.jump

        d = self.drops
        d[:, 2] += self.fall * (dt * s["RainSpeed"] / 100)
        done = np.nonzero(d[:, 2] > 2 * self.half_run * d[:, 1] / self.row_step(s) + d[:, 3])[0]
        if len(done):
            self.respawn(done)

        while len(self.cubes) > s["CubeCount"]:
            self.cubes.pop().free_tables()
        while len(self.cubes) < s["CubeCount"]:
            self.cubes.append(Cube(self.code, 0.0, s[f"Cube{len(self.cubes) + 1}Shape"], self.solids))
        self.sea.step(dt, s, self.aspect)
        burst, self.bursts = self.bursts != self.store.bursts, self.store.bursts
        for i, cube in enumerate(self.cubes):
            if cube.step(dt, s, burst, i, self.aspect, self.sea):
                self.sea.ring(cube.pos[0], cube.pos[1], min(2.0, s["ExplodePower"] / 100))
        collide(self.cubes, dt, s)

    def draw(self, w, h, dt):
        output = GL.glGetIntegerv(GL.GL_FRAMEBUFFER_BINDING)
        GL.glActiveTexture(GL.GL_TEXTURE0)
        if self.size is None or self.size != (w, h, self.settings["Detail"]):
            self.resize(w, h)
        self.step(dt)
        s = self.settings
        self.columns.fill(self.drops.reshape(-1, 4))

        themes = [s["Custom"]] if s["Scheme"] == CUSTOM else SCHEMES[s["Scheme"]]
        palette = np.array([(*linear(c, self.hue), 1) for t in range(5) for c in themes[t % len(themes)]], np.float32)
        rings = np.zeros((MAX_CUBES, 4), np.float32)
        for i, ring in enumerate(self.sea.rings_now()):
            rings[i] = ring
        x, y, roll, zoom = map(float, self.now)
        shared = dict(scale=(FOV / self.aspect * zoom, FOV * zoom), cam=(x, y), roll=(math.cos(roll), math.sin(roll)), time=self.time % 600, palette=palette, atlas=2, blocks=3)
        a = math.radians(s["RainAngle"] + self.turned)
        flow = math.sin(a), -math.cos(a)

        full, a1, a2, b1, b2, blocks = self.layers
        GL.glBindVertexArray(self.vao)
        GL.glEnable(GL.GL_DEPTH_TEST)
        GL.glDepthFunc(GL.GL_LESS)
        GL.glDepthMask(GL.GL_TRUE)
        GL.glDisable(GL.GL_CULL_FACE)
        GL.glEnable(GL.GL_BLEND)
        GL.glBlendFunc(GL.GL_ONE, GL.GL_ONE)
        GL.glBindFramebuffer(GL.GL_FRAMEBUFFER, blocks.fbo)
        GL.glViewport(0, 0, full.w, full.h)
        GL.glClear(GL.GL_DEPTH_BUFFER_BIT)
        bind(3, 0)
        bind(2, self.atlas)
        self.cube.use(**shared, glyphs=0, parts=1, solid=4, glyphSize=GLYPH)
        for cube in self.cubes:
            cube.draw_box(self.cube, s)
        GL.glDisable(GL.GL_DEPTH_TEST)
        GL.glBindFramebuffer(GL.GL_FRAMEBUFFER, full.fbo)
        GL.glClearColor(0, 0, 0, 1)
        GL.glClear(GL.GL_COLOR_BUFFER_BIT)
        bind(3, blocks.tex)
        if s["Rain"]:
            bind(1, self.columns.id)
            bind(0, self.letters.id)
            self.rain.use(**shared, letters=0, columns=1, textLen=self.text_len, maxLen=self.max_len, rings=rings, sea=np.array([[self.sea.strength, self.sea.front, self.sea.ripple, self.sea.phase]], np.float32), flowDir=flow, lane=(-flow[1], flow[0]),
                          cellH=self.cell, rowStep=self.row_step(s), halfRun=self.half_run, tilt=float(s["TiltLetters"]), rainGain=s["RainBright"] / 100,
                          lead=linear(s["LeadColour"], self.hue))
            GL.glDrawArraysInstanced(GL.GL_TRIANGLE_STRIP, 0, 4, len(self.drops) * self.max_len)
        for cube in self.cubes:
            cube.draw(self.cube, s)

        GL.glDisable(GL.GL_BLEND)
        if s["Glow"]:
            self.run(self.down, full, a1, 1 / full.w, 1 / full.h)
            self.run(self.blur, a1, a2, 1 / a1.w, 0)
            self.run(self.blur, a2, a1, 0, 1 / a1.h)
            self.run(self.down, a1, b1, 1 / a1.w, 1 / a1.h)
            for _ in range(2):
                self.run(self.blur, b1, b2, 1 / b1.w, 0)
                self.run(self.blur, b2, b1, 0, 1 / b1.h)
        GL.glBindFramebuffer(GL.GL_FRAMEBUFFER, output)
        GL.glViewport(0, 0, w, h)
        for unit, layer in enumerate((full, a1, b1)):
            bind(unit, layer.tex)
        self.final.use(src=0, glowA=1, glowB=2, back=tuple(map(undo_exposure, linear(s["Background"]))), seed=(random.random() * 50, random.random() * 50),
                       bright=s["Brightness"] / 100, glow=s["Glow"] / 100, edges=s["Vignette"] / 100)
        GL.glDrawArrays(GL.GL_TRIANGLES, 0, 3)
        GL.glActiveTexture(GL.GL_TEXTURE0)

    def run(self, program, source, target, sx, sy):
        GL.glBindFramebuffer(GL.GL_FRAMEBUFFER, target.fbo)
        GL.glViewport(0, 0, target.w, target.h)
        bind(0, source.tex)
        program.use(src=0, stepUV=(sx, sy))
        GL.glDrawArrays(GL.GL_TRIANGLES, 0, 3)


# ---------------------------------------------------------------- windows

def on_battery():
    for path in glob.glob("/sys/class/power_supply/*/online"):
        try:
            with open(path) as f:
                if f.read().strip() == "1":
                    return False
        except OSError:
            pass
    return bool(glob.glob("/sys/class/power_supply/BAT*"))


class Wallpaper(Gtk.Window):
    """One screen's wallpaper, kept beneath every other window and letting clicks through."""

    def __init__(self, app, monitor, display):
        super().__init__(title="Code Rain wallpaper", decorated=False, accept_focus=False, skip_taskbar_hint=True, skip_pager_hint=True)
        self.app, self.display, self.scene, self.last = app, display, None, 0
        box = monitor.get_geometry()
        if LayerShell:
            LayerShell.init_for_window(self)
            LayerShell.set_monitor(self, monitor)
            LayerShell.set_namespace(self, "coderain")
            # Plasma's own wallpaper fills the lowest layer, so sit one above it
            LayerShell.set_layer(self, LayerShell.Layer.BOTTOM if "KDE" in desktop else LayerShell.Layer.BACKGROUND)
            LayerShell.set_exclusive_zone(self, -1)
            for edge in (LayerShell.Edge.LEFT, LayerShell.Edge.RIGHT, LayerShell.Edge.TOP, LayerShell.Edge.BOTTOM):
                LayerShell.set_anchor(self, edge, True)
        else:
            self.set_type_hint(Gdk.WindowTypeHint.DESKTOP)
            self.set_keep_below(True)
            self.stick()
            self.move(box.x, box.y)
        self.set_default_size(box.width, box.height)
        self.area = Gtk.GLArea(auto_render=False, has_alpha=False)
        self.area.set_required_version(3, 3)
        self.area.connect("render", self.render)
        self.area.connect("unrealize", lambda *_: setattr(self, "scene", None))
        self.area.add_tick_callback(self.tick)
        self.add(self.area)
        self.connect("realize", lambda *_: self.input_shape_combine_region(cairo.Region()))
        self.show_all()

    def tick(self, area, clock):
        s = self.app.store.of(self.display)
        fps = min(s["Fps"], 30) if s["SaveBattery"] and self.app.battery else s["Fps"]
        if not s["Paused"] and (clock.get_frame_time() - self.last) / 1e6 >= 1 / fps - 0.004:
            area.queue_render()
        return True

    def render(self, area, _context):
        if area.get_error():
            print("Code Rain needs OpenGL 3.3:", area.get_error().message, file=sys.stderr)
            self.app.quit()
            return True
        if self.scene is None:
            try:
                self.scene = Scene(self.app.store, self.display, self.app.code)
            except Exception:
                self.app.quit()  # it would only fail again on the next frame
                raise
        now = area.get_frame_clock().get_frame_time()
        dt, self.last = min((now - self.last) / 1e6, 0.1), now
        scale = area.get_scale_factor()
        self.scene.draw(area.get_allocated_width() * scale, area.get_allocated_height() * scale, dt)
        return True


class SettingsWindow(Gtk.ApplicationWindow):
    def __init__(self, app):
        super().__init__(application=app, title="Code Rain settings", default_width=820, default_height=640, window_position=Gtk.WindowPosition.CENTER, icon_name="coderain")
        self.app, self.store, self.display, self.filling, self.refresh = app, app.store, "", False, []
        root = Gtk.Box(orientation=Gtk.Orientation.VERTICAL)
        top = Gtk.Grid(row_spacing=8, column_spacing=12, margin=14)
        self.which = Gtk.ComboBoxText()
        self.which.append("", "All displays")
        for key, label, _ in app.monitors():
            self.which.append(key, label)
        self.which.set_active_id("")
        self.which.connect("changed", self.pick_display)
        same = Gtk.Button(label="Use the all-displays settings", no_show_all=True)
        same.connect("clicked", lambda *_: (self.store.forget(self.display), self.fill()))
        self.refresh.append(lambda s: same.set_visible(self.display in self.store.displays))
        looks = Gtk.ComboBoxText()
        looks.append_text("Choose a look…")
        for name in PRESETS:
            looks.append_text(name)
        looks.set_active(0)
        looks.connect("changed", lambda c: c.get_active() > 0 and self.look(PRESETS[c.get_active_text()]))
        for i, (text, widget) in enumerate((("Change settings for", self.which), ("Ready-made looks", looks))):
            top.attach(Gtk.Label(label=text, xalign=0), 0, i, 1, 1)
            top.attach(widget, 1, i, 1, 1)
        top.attach(same, 2, 0, 1, 1)
        root.pack_start(top, False, False, 0)

        self.stack = Gtk.Stack()
        middle = Gtk.Box()
        middle.pack_start(Gtk.StackSidebar(stack=self.stack), False, False, 0)
        middle.pack_start(self.stack, True, True, 0)
        root.pack_start(middle, True, True, 0)

        p = self.page("Background rain")
        self.check(p, "Show the rain", "Rain")
        arrows = Gtk.Box(spacing=4)
        for text, angle in (("↓", 0), ("↑", 180), ("←", 270), ("→", 90), ("↘", 45), ("↙", 315), ("↗", 135), ("↖", 225)):
            b = Gtk.Button(label=text)
            b.set_tooltip_text({0: "Down", 180: "Up", 270: "Left", 90: "Right"}.get(angle, "Diagonal"))
            b.connect("clicked", lambda _, a=angle: self.change(RainAngle=a, RainTurn=0))
            arrows.pack_start(b, True, True, 0)
        self.row(p, "Direction", arrows)
        self.sliders(p, RAIN)
        self.sliders(p, WAVES)
        self.check(p, "Half the rain goes the other way", "RainBothWays")
        self.check(p, "Tilt the letters to match the direction", "TiltLetters")

        p = self.page("Cubes")
        self.choice(p, "How they move", "CubeMove", CUBE_MOVES)
        self.sliders(p, CUBES)
        self.check(p, "Cubes and flying pieces bounce off each other", "CubesCollide")
        self.check(p, "Cubes explode", "Explode")
        self.sliders(p, BLAST)

        p = self.page("Whole screen")
        self.choice(p, "Movement", "ViewMove", VIEW_MOVES)
        self.sliders(p, VIEW)

        p = self.page("Colours")
        self.choice(p, "Colour set", "Scheme", [(n, n) for n in (*SCHEMES, CUSTOM)])
        swatches = Gtk.Grid(column_spacing=8, row_spacing=6)
        for i, name in enumerate(KINDS):
            self.swatch(swatches, i, name, lambda s, i=i: self.shown(s)[i], lambda v, i=i: self.own_colour(i, v))
        self.row(p, "Pick your own", swatches, ["Custom"])
        others = Gtk.Grid(column_spacing=8, row_spacing=6)
        self.swatch(others, 0, "Background", lambda s: s["Background"], lambda v: self.change(Background=v))
        self.swatch(others, 1, "Falling tip", lambda s: s["LeadColour"], lambda v: self.change(LeadColour=v))
        self.row(p, "Other colours", others, ["Background", "LeadColour"])
        self.sliders(p, COLOUR)

        p = self.page("Random")
        self.wide(p, Gtk.Label(label="Press the dice beside any setting and it keeps picking new values by itself. Press it again, or change the setting, to choose for yourself.",
                               wrap=True, max_width_chars=60, xalign=0))
        self.sliders(p, RANDOM)
        buttons = Gtk.Box(spacing=8)
        for text, action in (("Make everything random", lambda: self.change(Randomised=EVERYTHING)), ("Turn all random off", lambda: self.change(Randomised=[])), ("Surprise me once", self.surprise)):
            b = Gtk.Button(label=text)
            b.connect("clicked", lambda _, a=action: a())
            buttons.pack_start(b, False, False, 0)
        self.wide(p, buttons)

        p = self.page("General")
        self.sliders(p, GENERAL)
        self.choice(p, "Smoothness", "Fps", SPEEDS)
        self.choice(p, "Sharpness", "Detail", DETAIL)
        self.check(p, "Use less power when on battery", "SaveBattery")
        self.check(p, "Pause", "Paused")
        start = Gtk.CheckButton(label="Start when I log in", active=os.path.exists(AUTOSTART))
        start.connect("toggled", lambda b: app.autostart(b.get_active()))
        self.wide(p, start)
        self.check(p, "Install new versions from GitHub by itself", "AutoUpdate")
        look = Gtk.Button(label="Check for a new version now", halign=Gtk.Align.START)
        look.connect("clicked", lambda *_: app.updater.look())
        self.wide(p, look)
        status = Gtk.Label(xalign=0, wrap=True, max_width_chars=60)
        self.refresh.append(lambda s: status.set_text(f"Version {VERSION}. {app.updater.status}"))
        self.wide(p, status)

        bottom = Gtk.Box(spacing=8, margin=12)
        for text, action in (("Stop the wallpaper", app.quit), ("Close", self.close), ("Reset everything", lambda: self.look({})), ("Explode the cubes now", app.explode), ("Surprise me", self.surprise)):
            b = Gtk.Button(label=text)
            b.connect("clicked", lambda _, a=action: a())
            (bottom.pack_start if text.startswith("Stop") else bottom.pack_end)(b, False, False, 0)
        root.pack_start(bottom, False, False, 0)
        self.add(root)
        self.show_all()
        self.fill()
        clock = GLib.timeout_add(1000, self.fill)  # random settings move by themselves
        self.connect("destroy", lambda *_: GLib.source_remove(clock))

    def fill(self):
        self.filling = True
        s = self.store.of(self.display)
        for f in self.refresh:
            f(s)
        self.filling = False
        return True

    def change(self, **new):
        if not self.filling:
            # choosing a value by hand takes that setting back from chance
            new.setdefault("Randomised", [k for k in self.store.chosen(self.display)["Randomised"] if k not in new])
            if set(new) <= {"Randomised", *PC_WIDE}:
                del new["Randomised"]
            self.store.change(self.display, **new)
            self.fill()

    def look(self, preset):
        self.store.replace(self.display, preset)
        self.fill()

    def surprise(self):
        self.look({k: CHANCE[k]() for k in EVERYTHING})

    def random(self, keys, on):
        now = [k for k in self.store.chosen(self.display)["Randomised"] if k not in keys]
        if on and "Custom" in keys:
            now = [k for k in now if k != "Scheme"]
            self.store.change(self.display, Scheme=CUSTOM)
        self.store.change(self.display, Randomised=now + keys if on else now)
        self.fill()

    def dice(self, grid, keys):
        """The button at the end of a row that leaves its setting to chance."""
        button = Gtk.ToggleButton(label="🎲", tooltip_text="Random: keep picking a new value for this", valign=Gtk.Align.CENTER)
        button.connect("toggled", lambda b: self.filling or self.random(keys, b.get_active()))
        self.refresh.append(lambda s: button.set_active(all(k in s["Randomised"] for k in keys)))
        grid.attach(button, 2, grid.rows, 1, 1)

    def pick_display(self, combo):
        self.display = combo.get_active_id() or ""
        self.fill()

    @staticmethod
    def shown(s):
        return s["Custom"] if s["Scheme"] == CUSTOM else SCHEMES[s["Scheme"]][0]

    def own_colour(self, i, value):
        colours = list(self.shown(self.store.of(self.display)))
        colours[i] = value
        self.change(Custom=colours, Scheme=CUSTOM)

    def page(self, name):
        grid = Gtk.Grid(row_spacing=8, column_spacing=14, margin=18)
        grid.rows = 0
        scroll = Gtk.ScrolledWindow(hscrollbar_policy=Gtk.PolicyType.NEVER)
        scroll.add(grid)
        self.stack.add_titled(scroll, name, name)
        return grid

    def row(self, grid, text, widget, keys=()):
        widget.set_hexpand(True)
        grid.attach(Gtk.Label(label=text, xalign=0), 0, grid.rows, 1, 1)
        grid.attach(widget, 1, grid.rows, 1, 1)
        if keys:
            self.dice(grid, keys)
        grid.rows += 1

    @staticmethod
    def wide(grid, widget):
        grid.attach(widget, 0, grid.rows, 2, 1)
        grid.rows += 1

    def sliders(self, grid, table):
        for text, key, unit, low, high, step in table:
            bar = Gtk.Scale.new_with_range(Gtk.Orientation.HORIZONTAL, low, high, step)
            bar.set_value_pos(Gtk.PositionType.RIGHT)
            bar.connect("format-value", lambda _, v, u=unit: f"{v:.0f}{u}")
            bar.connect("value-changed", lambda b, k=key: self.change(**{k: int(round(b.get_value()))}))
            self.refresh.append(lambda s, b=bar, k=key: b.set_value(s[k]))
            self.row(grid, text, bar, [key] if key in CHANCE else ())
            if re.fullmatch(r"Cube\dSize", key):
                n = int(key[4])
                self.only_if_there(grid, n)
                self.choice(grid, f"Shape of cube {n}", f"Cube{n}Shape", [(name, name) for name in SHAPES])
                self.only_if_there(grid, n)

    def only_if_there(self, grid, n):
        """Hides the last row while there are fewer cubes."""
        row = [grid.get_child_at(c, grid.rows - 1) for c in range(3)]
        self.refresh.append(lambda s: [w.set_visible(n <= s["CubeCount"]) for w in row])

    def check(self, grid, text, key):
        box = Gtk.CheckButton(label=text)
        box.connect("toggled", lambda b: self.change(**{key: b.get_active()}))
        self.refresh.append(lambda s: box.set_active(s[key]))
        if key in CHANCE:
            self.dice(grid, [key])
        self.wide(grid, box)

    def choice(self, grid, text, key, options):
        combo = Gtk.ComboBoxText()
        for label, _ in options:
            combo.append_text(label)
        combo.connect("changed", lambda c: self.change(**{key: options[c.get_active()][1]}))
        self.refresh.append(lambda s: combo.get_property("popup-shown") or combo.set_active([v for _, v in options].index(s[key])))
        self.row(grid, text, combo, [key] if key in CHANCE else ())

    def swatch(self, grid, i, name, get, put):
        button = Gtk.ColorButton(title=name)

        def show(s):
            v = get(s)
            button.set_rgba(Gdk.RGBA((v >> 16 & 255) / 255, (v >> 8 & 255) / 255, (v & 255) / 255, 1))

        def picked(b):
            c = b.get_rgba()
            put(round(c.red * 255) << 16 | round(c.green * 255) << 8 | round(c.blue * 255))
        button.connect("color-set", picked)
        self.refresh.append(show)
        grid.attach(button, i % 4, i // 4 * 2, 1, 1)
        grid.attach(Gtk.Label(label=name), i % 4, i // 4 * 2 + 1, 1, 1)


class Updater:
    """Looks for a newer release on GitHub at every start and once a day, and swaps the installed files for it."""

    LATEST = "https://api.github.com/repos/CopperArch/code-rain-wallpaper-windows-linux/releases/latest"

    def __init__(self, app):
        self.app, self.status, self.busy, self.ready = app, "", False, False
        self.daily()

    def daily(self):
        if self.app.store.all["AutoUpdate"]:
            self.look()
        GLib.timeout_add_seconds(24 * 3600, self.daily)
        return False

    def look(self):
        if not os.path.isdir(os.path.join(HERE, "code")):
            self.status = "This copy runs from its source folder, so it does not update itself."
        elif not self.busy and not self.ready:
            self.busy, self.status = True, "Looking for a newer version…"
            threading.Thread(target=self.work, daemon=True).start()

    def work(self):
        retry = False
        try:
            text = self.update()
        except OSError as e:  # also covers no network, as at sign-in
            text, retry = f"Could not update: {e}", True
        except Exception as e:
            text = f"Could not update: {e}"
        GLib.idle_add(self.done, text, retry)

    def done(self, text, retry):
        self.busy, self.status = False, text
        print("Update:", text, flush=True)
        if self.ready:
            GLib.timeout_add(1000, self.restart)
        elif retry:
            GLib.timeout_add_seconds(300, lambda: self.app.store.all["AutoUpdate"] and self.look())
        return False

    def restart(self):
        if self.app.window:
            return True  # not while the settings are in use
        self.app.quit()
        return False

    @staticmethod
    def fetch(url):
        with urllib.request.urlopen(urllib.request.Request(url, headers={"User-Agent": "CodeRain"}), timeout=30) as r:
            return r.read()

    def update(self):
        release = json.loads(self.fetch(self.LATEST))
        tag = release["tag_name"]
        if version(tag) <= version(VERSION):
            return "This is the newest version."
        asset = next((a for a in release["assets"] if a["name"] == "CodeRain-linux.tar.gz"), None)
        if not asset:
            return f"{tag} has no download for Linux yet."
        data = self.fetch(asset["browser_download_url"])
        if asset["digest"] != "sha256:" + hashlib.sha256(data).hexdigest():
            return f"The download of {tag} was damaged, so it was not installed."
        with tempfile.TemporaryDirectory(dir=os.path.dirname(HERE)) as new:
            os.mkdir(os.path.join(new, "code"))
            with tarfile.open(fileobj=io.BytesIO(data)) as tar:
                for item in tar:
                    # only plain files from the two folders that get installed, and only their names, never their paths
                    folder, name = os.path.split(item.name.removeprefix("code-rain/"))
                    if item.isfile() and folder in ("linux", "src/code"):
                        with open(os.path.join(new, "code" if folder == "src/code" else "", name), "wb") as f:
                            f.write(tar.extractfile(item).read())
            script = os.path.join(new, "coderain.py")
            os.chmod(script, 0o755)
            if subprocess.run([sys.executable, script, "--version"], timeout=60, capture_output=True).returncode:
                return f"{tag} needs something this PC does not have. Run the new installer from GitHub to add it."
            # the program itself goes last, so a half-finished update still runs
            files = [os.path.relpath(os.path.join(d, f), new) for d, _, fs in os.walk(new) for f in fs]
            for f in sorted(files, key=lambda f: f == "coderain.py"):
                os.replace(os.path.join(new, f), os.path.join(HERE, f))
        self.ready = True
        return f"Installed {tag}. It starts as soon as the settings are closed."


def version(text):
    return tuple(int(n) for n in text.strip().lstrip("v").split("."))


class App(Gtk.Application):
    def __init__(self):
        super().__init__(application_id="io.github.copperarch.CodeRain", flags=Gio.ApplicationFlags.HANDLES_COMMAND_LINE)
        self.walls, self.window, self.rebuilding, self.battery, self.updater = [], None, 0, False, None

    def do_startup(self):
        Gtk.Application.do_startup(self)
        Gtk.Settings.get_default().set_property("gtk-application-prefer-dark-theme", True)
        self.store, self.code = Store(), Code()
        self.updater = Updater(self)
        GLib.timeout_add_seconds(1, self.store.tick)
        self.hold()
        self.check_battery()
        GLib.timeout_add_seconds(10, self.check_battery)
        screen = Gdk.Screen.get_default()
        screen.connect("monitors-changed", self.screens_changed)
        screen.connect("size-changed", self.screens_changed)
        self.build()

    def do_command_line(self, line):
        args = line.get_arguments()[1:]
        if "--quit" in args:
            self.quit()
        elif "--explode" in args:
            self.explode()
        elif "--settings" in args or line.get_is_remote():
            if self.window is None:
                self.window = SettingsWindow(self)
                self.window.connect("destroy", lambda *_: setattr(self, "window", None))
            self.window.present()
        return 0

    def do_shutdown(self):
        if self.store.pending:
            self.store.save()
        Gtk.Application.do_shutdown(self)

    def check_battery(self):
        self.battery = on_battery()
        return True

    def explode(self):
        self.store.bursts += 1

    @staticmethod
    def monitors():
        """Key, label and monitor for each screen, from left to right."""
        d = Gdk.Display.get_default()
        found = sorted((d.get_monitor(i) for i in range(d.get_n_monitors())), key=lambda m: (m.get_geometry().x, m.get_geometry().y))
        out, seen = [], {}
        for i, m in enumerate(found):
            key = f"{m.get_manufacturer() or ''} {m.get_model() or 'screen'}".strip()
            seen[key] = seen.get(key, 0) + 1
            if seen[key] > 1:
                key += f" #{seen[key]}"
            box, scale = m.get_geometry(), m.get_scale_factor()
            out.append((key, f"Display {i + 1}: {key} ({box.width * scale} × {box.height * scale})", m))
        return out

    def screens_changed(self, *_):
        if self.rebuilding:
            GLib.source_remove(self.rebuilding)
        self.rebuilding = GLib.timeout_add(1000, self.build)

    def build(self):
        self.rebuilding = 0
        for w in self.walls:
            w.destroy()
        self.walls = [Wallpaper(self, m, key) for key, _, m in self.monitors()]
        return False

    @staticmethod
    def autostart(on):
        if on:
            os.makedirs(os.path.dirname(AUTOSTART), exist_ok=True)
            command = shutil.which("coderain") or os.path.realpath(__file__)
            with open(AUTOSTART, "w", encoding="utf-8") as f:
                f.write(f"[Desktop Entry]\nType=Application\nName=Code Rain wallpaper\nExec=\"{command}\"\nIcon=coderain\nX-GNOME-Autostart-enabled=true\n")
        elif os.path.exists(AUTOSTART):
            os.remove(AUTOSTART)


if __name__ == "__main__":
    if "--version" in sys.argv:
        print(VERSION)
        sys.exit()
    import signal
    os.nice(10)  # other programs come first
    app = App()
    GLib.unix_signal_add(GLib.PRIORITY_DEFAULT, signal.SIGTERM, app.quit)
    GLib.unix_signal_add(GLib.PRIORITY_DEFAULT, signal.SIGINT, app.quit)
    code = app.run(sys.argv)
    if app.updater and app.updater.ready:
        os.execv(sys.executable, [sys.executable, os.path.abspath(__file__)])
    sys.exit(code)
