// Browser demo of Code Rain. The shaders are the Linux wallpaper's own; this file does the moving parts.
const FOV = 2.4142, LAYERS = [[17, 0.75], [23, 0.5], [31, 0.32]], ROWS = 18, COLS = 32, HALF = 2.15, TAU = Math.PI * 2;
const GLYPH = [2 * HALF / COLS, 2 * HALF / ROWS];
const FACE_R = [[1, 0, 0], [-1, 0, 0], [0, 0, 1], [0, 0, -1], [1, 0, 0], [1, 0, 0]];
const FACE_U = [[0, 1, 0], [0, 1, 0], [0, 1, 0], [0, 1, 0], [0, 0, 1], [0, 0, -1]];
const SCHEMES = {
  "Original mix": [
    [0xff4fa3, 0x3de8ff, 0xffe14d, 0xff9d4d, 0xb48cff, 0x7dffb0, 0x5fb8a0], [0x4d9dff, 0x4dffd2, 0xf6ff7a, 0xff8a5c, 0xc8ff6b, 0x9adcff, 0x6c93c7],
    [0x35ff6b, 0xb6ff3d, 0x3dffe0, 0xffd23d, 0xff6bd6, 0x59e88a, 0x3fa868], [0xb26bff, 0xff6bb5, 0x5cd6ff, 0x9cff6b, 0xffb03d, 0xd9b8ff, 0x8a78c9],
    [0xff7a3d, 0xffd54d, 0xff5c7a, 0x6bffb8, 0x5cc8ff, 0xffc79a, 0xc08a5a]],
  "Matrix green": [[0x35ff6b, 0x7dff9a, 0xb6ff8c, 0x1fe05a, 0x59ff59, 0x2bd964, 0x1e9e48]],
  "Ice blue": [[0x4d9dff, 0x7de3ff, 0xc8f4ff, 0x5cc8ff, 0x9adcff, 0x6cb6ff, 0x4673a8]],
  "Fire": [[0xff4a1c, 0xffb03d, 0xffe14d, 0xff7a3d, 0xff2e4d, 0xff9d4d, 0xa8502a]],
  "Neon": [[0xff2ec4, 0x2ef2ff, 0xb45cff, 0xff5ce1, 0x5c8cff, 0x5cfff0, 0x7a4dc9]],
  "Gold": [[0xffd23d, 0xffe68c, 0xfff3c4, 0xe8a82e, 0xffc44d, 0xf2cf7a, 0x9c7a32]],
};
const s = { scheme: "Original mix", angle: 0, speed: 100, amount: 100, cubes: 3, size1: 100, size2: 100, size3: 100, size4: 100, size5: 100, size6: 100, cubeMove: "Bounce", cubeSpeed: 100, collide: 1, explode: 24, power: 100, view: "Drift", viewSpeed: 100, glow: 100 };
const FIELDS = [
  ["scheme", "Colours", Object.keys(SCHEMES).map((n) => [n, n])],
  ["angle", "Rain direction", [["Down", 0], ["Up", 180], ["Left", 270], ["Right", 90], ["Diagonal", 45]]],
  ["speed", "Rain speed", 0, 500], ["amount", "Rain amount", 5, 250],
  ["cubes", "Number of cubes", 0, 6],
  ...[1, 2, 3, 4, 5, 6].map((n) => [`size${n}`, `Size of cube ${n}`, 30, 200]),
  ["cubeMove", "Cube movement", [["Stay in place", "Still"], ["Bounce around", "Bounce"], ["Circle", "Circle"], ["Figure of eight", "Eight"]]],
  ["collide", "When cubes meet", [["They bounce off", 1], ["They pass through", 0]]],
  ["cubeSpeed", "Cube speed", 0, 800], ["explode", "Seconds until they explode", 6, 60], ["power", "Explosion power", 10, 500],
  ["view", "Whole screen", [["Keep still", "Still"], ["Gentle drift", "Drift"], ["Move in a circle", "Circle"], ["Rock like a boat", "Sway"], ["Spin", "Spin"]]],
  ["viewSpeed", "Screen speed", 0, 800], ["glow", "Glow", 0, 400],
];
// the part of each range that looks good, which random picks from
const GOOD = { speed: [30, 350], amount: [40, 200], cubes: [1, 6], ...Object.fromEntries([1, 2, 3, 4, 5, 6].map((n) => [`size${n}`, [40, 180]])), cubeSpeed: [30, 400], explode: [8, 60], power: [50, 400], viewSpeed: [20, 250], glow: [50, 250] };
const EVERY = 15, randomised = new Set();
const FLOAT_TIME = 25, BUILD = 5;
const rand = (a = 0, b = 1) => a + Math.random() * (b - a), pick = (list) => list[Math.floor(Math.random() * list.length)];
const cross = (a, b) => [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]];
const dot = (a, b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
const linear = (c) => [c >> 16 & 255, c >> 8 & 255, c & 255].map((v) => (v / 255) ** 2.2);
const clamp = (v, r) => Math.max(-r, Math.min(r, v));

// ---- code to show ----
const WORDS = new Set(("async await break case catch chan class const continue def defer else enum except export for from func function go if impl import in int is let match " +
  "mut new nil none not null or return select self set struct switch this throw true try type uint uniform use var vec2 vec3 vec4 void while with float and as by create fn group having index insert into " +
  "join left limit on order over recursive union update values where auto template typename constexpr inline explicit operator").split(" "));

function readCode(text, comment) {
  const packed = [], token = [];
  let n = 0;
  for (const line of text.split("\n").map((l) => l.trim())) {
    if (!line || line.startsWith(comment)) continue;
    for (const m of line.matchAll(/"(?:\\.|[^"\\])*"?|`[^`]*`?|'[^']*'|\d[\w.]*|[A-Za-z_]\w*|./g)) {
      const word = m[0], c = word[0], after = line[m.index + word.length];
      const kind = /["'`]/.test(c) && word.length > 1 ? 3 : /\d/.test(c) ? 4 : !/[A-Za-z_]/.test(c) ? 6 : WORDS.has(word.toLowerCase()) ? 0 : after === "(" ? 2 : /[A-Z]/.test(c) ? 1 : 5;
      for (let i = 0; i < word.length; i++) {
        const code = word.charCodeAt(i);
        packed.push((code >= 32 && code < 127 ? code : 32) | kind << 8);
        token.push(n + Math.floor(i / 14));
      }
      n += 1 + Math.floor(word.length / 14);
    }
    packed.push(32); token.push(n++);
  }
  return { packed, token };
}

let sources, cpp, own;
function take(count, rain) {
  const src = pick(!rain ? sources : pick([cpp, own])), start = Math.floor(rand(0, src.packed.length)), theme = Math.floor(rand(0, 5)) << 16;
  return Array.from({ length: count }, (_, i) => {
    const at = (start + i) % src.packed.length;
    return [src.packed[at] | theme, src.token[at]];
  });
}

// ---- WebGL ----
const canvas = document.getElementById("view");
const gl = canvas.getContext("webgl2", { alpha: false, antialias: false, powerPreference: "low-power" });

function program(vertex, fragment) {
  const id = gl.createProgram(), places = {};
  for (const [kind, text] of [[gl.VERTEX_SHADER, vertex], [gl.FRAGMENT_SHADER, fragment]]) {
    const shader = gl.createShader(kind);
    gl.shaderSource(shader, "#version 300 es\nprecision highp float;\nprecision highp int;\nprecision highp sampler2D;\n" + text);
    gl.compileShader(shader);
    if (!gl.getShaderParameter(shader, gl.COMPILE_STATUS)) throw new Error(gl.getShaderInfoLog(shader));
    gl.attachShader(id, shader);
  }
  gl.linkProgram(id);
  if (!gl.getProgramParameter(id, gl.LINK_STATUS)) throw new Error(gl.getProgramInfoLog(id));
  const INTS = new Set(["src", "glowA", "glowB", "atlas", "letters", "columns", "glyphs", "parts", "blocks", "textLen", "maxLen", "flash"]);
  return (values) => {
    gl.useProgram(id);
    for (const [name, v] of Object.entries(values)) {
      const at = places[name] ??= gl.getUniformLocation(id, name);
      if (INTS.has(name)) gl.uniform1i(at, v);
      else if (typeof v === "number") gl.uniform1f(at, v);
      else if (v instanceof Float32Array) gl.uniform4fv(at, v);
      else if (v.length === 2) gl.uniform2fv(at, v);
      else gl.uniform3fv(at, v);
    }
  };
}

function texture(min, mag) {
  const t = gl.createTexture();
  gl.bindTexture(gl.TEXTURE_2D, t);
  gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, min);
  gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MAG_FILTER, mag);
  gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE);
  gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE);
  return t;
}
const bind = (unit, t) => { gl.activeTexture(gl.TEXTURE0 + unit); gl.bindTexture(gl.TEXTURE_2D, t); };

function table() {
  const id = texture(gl.NEAREST, gl.NEAREST);
  return { id, fill(data) {
    const rows = Math.max(1, Math.ceil(data.length / 4096)), full = new Float32Array(rows * 4096);
    full.set(data);
    gl.bindTexture(gl.TEXTURE_2D, id);
    gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA32F, 1024, rows, 0, gl.RGBA, gl.FLOAT, full);
  } };
}

function layer(w, h, depth) {
  w = Math.max(1, w | 0); h = Math.max(1, h | 0);
  const filter = depth ? gl.NEAREST : gl.LINEAR, tex = texture(filter, filter), fbo = gl.createFramebuffer();
  gl.texStorage2D(gl.TEXTURE_2D, 1, depth ? gl.DEPTH_COMPONENT24 : gl.R11F_G11F_B10F, w, h);
  gl.bindFramebuffer(gl.FRAMEBUFFER, fbo);
  gl.framebufferTexture2D(gl.FRAMEBUFFER, depth ? gl.DEPTH_ATTACHMENT : gl.COLOR_ATTACHMENT0, gl.TEXTURE_2D, tex, 0);
  if (depth) gl.drawBuffers([gl.NONE]);
  return { w, h, tex, fbo, free() { gl.deleteTexture(tex); gl.deleteFramebuffer(fbo); } };
}

function drawAtlas() {
  const cw = 72, ch = 128, pic = document.createElement("canvas");
  pic.width = cw * 16; pic.height = ch * 6;
  const c = pic.getContext("2d");
  c.fillStyle = "#000"; c.fillRect(0, 0, pic.width, pic.height);
  c.fillStyle = "#fff"; c.textAlign = "center"; c.textBaseline = "middle";
  c.font = "bold 104px 'Cascadia Mono', Consolas, 'DejaVu Sans Mono', Menlo, monospace";
  for (let i = 1; i < 95; i++) c.fillText(String.fromCharCode(32 + i), (i % 16 + 0.5) * cw, (Math.floor(i / 16) + 0.5) * ch, cw - 2);
  const t = texture(gl.LINEAR_MIPMAP_LINEAR, gl.LINEAR);
  gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MAX_LEVEL, 4);
  gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA, gl.RGBA, gl.UNSIGNED_BYTE, pic);
  gl.generateMipmap(gl.TEXTURE_2D);
  return t;
}

// ---- moving parts ----
let aspect = 1;

class Cube {
  constructor(age) { this.table = table(); this.places = table(); this.age = age; this.travel = 0; this.reset(); }

  reset() {
    this.home = [rand(-0.7, 0.7), rand(-1.3, 1.3), rand(15, 18.5)]; // a little out of line, so a row of cubes looks natural
    const a = [rand(-0.6, 0.6), pick([-1, 1]), rand(-0.35, 0.35)], len = Math.hypot(...a), way = [0.5, 0.4, 0.4].map((v) => rand(v, v + 0.4) * pick([-1, 1]));
    this.omega = rand(0.2, 0.32); this.spin = a.map((v) => v / len * this.omega); this.turn = [0, 0, 0, 1];
    this.exploded = this.placed = false; this.free = 99; this.pos = [...this.home]; this.vel = [0, 0, 0];
    this.heading = way.map((v) => v / Math.hypot(...way));
    const data = [];
    this.parts = [];
    for (let face = 0; face < 6; face++) {
      const R = FACE_R[face], U = FACE_U[face], N = cross(U, R), cells = take(ROWS * COLS);
      for (let row = 0; row < ROWS; row++) for (let col = 0; col < COLS;) {
        // each word is one rigid fragment, so it stays readable as it floats away
        const cell = (c) => cells[row * COLS + c], at = (c) => [0, 1, 2].map((i) => N[i] * HALF + R[i] * ((c + 0.5) * GLYPH[0] - HALF) + U[i] * (HALF - (row + 0.5) * GLYPH[1]));
        let end = col;
        while (end < COLS && cell(end)[1] === cell(col)[1]) end++;
        const middle = at((col + end - 1) / 2), rnd = [rand(), rand(), rand(), rand()];
        for (; col < end; col++) if ((cell(col)[0] & 255) !== 32) data.push(...at(col), cell(col)[0], ...middle, face + 8 * this.parts.length, ...rnd);
        this.parts.push({ from: middle, rnd });
      }
    }
    this.count = data.length / 12;
    this.table.fill(data);
    this.places.fill([0]);
  }

  step(dt, slot, burst) {
    this.age += dt;
    this.size = s[`size${slot + 1}`] / 100 * fit();
    if (this.age < 0) return;
    if (this.exploded) {
      this.pos = this.pos.map((p, i) => p + this.vel[i] * dt);
      this.vel = this.vel.map((v) => v * Math.exp(-dt * 0.5));
      if (this.age > this.blast + FLOAT_TIME) { this.age = 0; this.reset(); }
      return;
    }
    this.rotate(dt);
    const near = Math.max(11.6, 7 + 3.7 * this.size), far = Math.max(near, 25), speed = s.cubeSpeed / 100, rest = [((slot + 0.5) / s.cubes * 2 - 1) * 3.5 * aspect + this.home[0], this.home[1], this.home[2]];
    this.travel += dt * speed * 0.25;
    if (s.cubeMove === "Bounce") {
      if (!this.placed) { this.pos = rest; this.vel = this.heading.map((v) => v * speed * 1.2); this.placed = true; }
      this.bounce(dt, speed * 1.2, near, far);
      this.goal = [...this.pos];
    } else {
      const a = this.travel + slot * TAU / s.cubes, depth = near + (far - near) * (0.5 + 0.5 * Math.sin(this.travel * 0.8 + slot * 2.4)), reach = this.room(depth); // towards you and away again
      const target = s.cubeMove === "Circle" ? [Math.cos(a) * reach[0], Math.sin(a) * reach[1], depth] : s.cubeMove === "Eight" ? [Math.sin(a) * reach[0], Math.sin(2 * a) * reach[1], depth] : rest;
      if (!this.placed) { this.pos = [...target]; this.goal = target; this.placed = true; }
      // drawn along the path as if by a spring; a knocked cube flies wherever the hit sent it before that takes hold again
      this.free += dt;
      const hold = Math.min(1, this.free / 5) ** 2;
      const along = target.map((t, i) => dt > 0 ? clamp((t - this.goal[i]) / dt, 6) : 0);
      this.goal = target;
      this.vel = this.vel.map((v, i) => v + ((target[i] - this.pos[i]) * 1.5 + (along[i] - v) * 2) * hold * dt);
      this.pos = this.pos.map((p, i) => p + this.vel[i] * dt);
      this.stay(dt, near, far);
    }
    if (this.age >= s.explode || (burst && this.age >= BUILD)) { this.exploded = true; this.blast = this.age; this.burst(); }
  }

  /// How far a cube may go to the sides at a given distance.
  room(z) { return [z / FOV * aspect, z / FOV].map((v) => Math.max(0, v - 2.7 * this.size) * 0.9); }

  /// A hit changes the spin at once; the cube then slowly gets back to its usual rate, about its new axis.
  rotate(dt) {
    const rate = Math.hypot(...this.spin), now = Math.min(6, this.omega + (rate - this.omega) * Math.exp(-dt * 0.25));
    if (rate < 1e-5) return;
    this.spin = this.spin.map((v) => v / rate * now);
    const h = Math.sin(now * dt / 2) / now, [a, b, c] = this.spin.map((v) => v * h), d = Math.cos(now * dt / 2), [x, y, z, w] = this.turn;
    const q = [d * x + a * w + b * z - c * y, d * y - a * z + b * w + c * x, d * z + a * y - b * x + c * w, d * w - a * x - b * y - c * z], size = Math.hypot(...q);
    this.turn = q.map((v) => v / size);
  }

  /// Straight on, in all three directions, until a wall or another cube is in the way.
  bounce(dt, usual, near, far) {
    // a knock can take nearly all of a cube's speed, so it picks up again
    const pace = Math.hypot(...this.vel), gain = 1 + (usual / pace - 1) * (1 - Math.exp(-dt));
    this.vel = pace < 0.01 ? [0, 0, usual] : this.vel.map((v) => v * gain);
    this.pos = this.pos.map((p, i) => p + this.vel[i] * dt);
    this.stay(dt, near, far);
  }

  stay(dt, near, far) {
    const [x, y] = this.room(Math.max(near, Math.min(far, this.pos[2])));
    [[-x, x], [-y, y], [near, far]].forEach(([low, high], i) => {
      const p = this.pos[i];
      if (p >= low && p <= high) return;
      this.vel[i] = Math.abs(this.vel[i]) * (p < low ? 1 : -1);
      this.pos[i] += clamp(Math.max(low, Math.min(high, p)) - p, 12 * dt); // glides back in from far outside
    });
  }

  /// Every word gets its own way to fly, on top of what the cube was doing. Measured from the centre, in cube sizes.
  burst() {
    const sides = this.sides(), power = s.power / 100;
    for (const part of this.parts) {
      const [x, y, z, w] = part.rnd;
      part.place = [0, 1, 2].map((i) => 0.91 * (part.from[0] * sides[0][i] + part.from[1] * sides[1][i] + part.from[2] * sides[2][i]));
      const way = part.place.map((v, i) => v + (part.rnd[i] - 0.5) * 2.4), len = Math.hypot(...way), whirl = cross(this.spin, part.place);
      part.drift = way.map((v, i) => (v / len * (0.22 + 0.5 * w * w + 0.12 * x) + whirl[i] * 0.6) * power - (i === 2 ? 0.1 : 0));
      part.rush = way.map((v) => v / len * power * (0.65 + 1.43 * z));
      part.turned = 0; part.rate = (y - 0.5) * 0.9;
    }
  }

  /// Moves the parts. They bounce off cubes that are still whole, and push them a little.
  scatter(cubes, dt) {
    const slow = Math.exp(-dt * 1.3), size = this.size, weight = (HALF * size) ** 3 / this.parts.length;
    for (const part of this.parts) {
      for (let i = 0; i < 3; i++) { part.place[i] += (part.drift[i] + part.rush[i]) * dt; part.rush[i] *= slow; }
      part.turned += part.rate * dt;
    }
    for (const cube of cubes) {
      const half = HALF * cube.size, cover = cube.cover(), block = half * cover + 0.12 * size, sides = cube.sides();
      if (cover <= 0 || !s.collide) continue;
      for (const part of this.parts) {
        const arm = part.place.map((v, i) => this.pos[i] + v * size - cube.pos[i]), inside = sides.map((way) => dot(arm, way)), far = inside.map(Math.abs), most = Math.max(...far);
        if (most >= block) continue;
        const side = far.indexOf(most), normal = sides[side].map((v) => inside[side] < 0 ? -v : v), out = Math.min(block - most, 10 * dt) / size;
        const turning = cross(cube.spin, arm), closing = dot(normal, normal.map((_, i) => this.vel[i] + (part.drift[i] + part.rush[i]) * size - cube.vel[i] - turning[i]));
        for (let i = 0; i < 3; i++) part.place[i] += normal[i] * out;
        if (closing >= 0) continue;
        const back = Math.max(0, -1.6 * dot(part.rush, normal)), push = normal.map((v) => v * 1.6 * closing * weight), twist = cross(arm, push);
        for (let i = 0; i < 3; i++) {
          part.rush[i] += normal[i] * back;
          part.drift[i] += normal[i] * (-1.6 * closing / size - back);
          cube.vel[i] += push[i] / half ** 3;
          cube.spin[i] += twist[i] * 1.5 / half ** 5;
        }
        part.rate = Math.min(3, Math.abs(part.rate) - 0.5 * closing) * (part.rate < 0 ? 1 : -1);
      }
    }
    this.places.fill(this.parts.flatMap((part) => [...part.place, part.turned]));
  }

  /// How much of the solid block inside is there: it grows as the code settles and is gone after the blast.
  cover() {
    if (this.age < 0 || this.exploded) return 0;
    const charge = Math.max(0, Math.min(1, (this.age - s.explode) / 1.8 + 1));
    return Math.max(0, Math.min(1, this.age / BUILD * 4 - 3)) * (1 - 0.09 * charge * charge * (3 - 2 * charge));
  }

  /// The directions its three pairs of faces point in.
  sides() {
    const [x, y, z, w] = this.turn;
    return [[1 - 2 * (y * y + z * z), 2 * (x * y + z * w), 2 * (x * z - y * w)], [2 * (x * y - z * w), 1 - 2 * (x * x + z * z), 2 * (y * z + x * w)], [2 * (x * z + y * w), 2 * (y * z - x * w), 1 - 2 * (x * x + y * y)]];
  }

  wave() {
    const t = this.age - this.blast;
    return this.exploded ? [this.pos[0] / this.pos[2] * 14, this.pos[1] / this.pos[2] * 14, t * 3.5, Math.exp(-t * 0.6) * Math.min(2, s.power / 100)] : [0, 0, 0, 0];
  }

  /// Where it is and how it is turned, for the shaders.
  shape() {
    const [x, y, z, w] = this.turn, sin = Math.hypot(x, y, z);
    return { center: this.pos, axis: sin > 1e-5 ? [x / sin, y / sin, z / sin] : [0, 1, 0], angle: 2 * Math.atan2(sin, w), size: this.size };
  }

  /// Draws the block that dims what is behind the cube. All cubes do this before anything else is drawn.
  drawBox(use) {
    const cover = this.cover();
    if (cover <= 0) return;
    use({ ...this.shape(), cover, flash: 2 });
    gl.drawArrays(gl.TRIANGLE_STRIP, 0, 14);
  }

  draw(use) {
    if (this.age < 0) return;
    const blast = this.exploded ? this.blast : s.explode;
    bind(1, this.places.id); bind(0, this.table.id);
    use({ ...this.shape(), age: this.age, explodeAt: blast, lifeEnd: blast + FLOAT_TIME, power: s.power / 100, build: BUILD, fade: 7, flash: 1 });
    gl.drawArraysInstanced(gl.TRIANGLE_STRIP, 0, 4, 1);
    use({ flash: 0 });
    gl.drawArraysInstanced(gl.TRIANGLE_STRIP, 0, 4, this.count);
  }
}

/// Cubes that bounce off each other need space, so a crowd shrinks if the screen cannot hold it.
function fit() {
  if (s.cubes < 2 || !s.collide) return 1;
  let load = 0;
  for (let n = 1; n <= s.cubes; n++) load += (s[`size${n}`] / 100) ** 3;
  return 1 / Math.max(1, Math.cbrt(load / (8 * Math.max(0.4, Math.min(2, aspect)))));
}

/// Whether two turned cubes touch: the direction from a to b and how far they are inside each other.
function touch(between, a, b, halfA, halfB) {
  if (dot(between, between) > 3 * (halfA + halfB) ** 2) return null; // corners cannot reach
  let best = null;
  // two boxes are apart exactly when one of these 15 directions shows a gap
  for (const way of [...a, ...b, ...a.flatMap((p) => b.map((q) => cross(p, q)))]) {
    const length = Math.hypot(...way);
    if (length < 0.01) continue; // parallel edges say nothing new
    const w = way.map((v) => v / length), along = dot(between, w), sum = (list) => list.reduce((t, v) => t + Math.abs(dot(w, v)), 0);
    const depth = sum(a) * halfA + sum(b) * halfB - Math.abs(along);
    if (depth <= 0) return null;
    if (!best || depth < best.depth) best = { depth, way: along < 0 ? w.map((v) => -v) : w };
  }
  return best;
}

/// The ends of the parts of one cube's edges that are inside the other.
function edgesInside(from, sides, other, axes, ends) {
  const h = HALF * from.size, H = HALF * other.size;
  for (let edge = 0; edge < 12; edge++) {
    const k = edge >> 2, p = (edge & 1) * 2 - 1, q = (edge & 2) - 1, way = sides[k].map((v) => 2 * h * v);
    const one = from.pos.map((c, i) => c + h * (-sides[k][i] + p * sides[(k + 1) % 3][i] + q * sides[(k + 2) % 3][i])), off = one.map((v, i) => v - other.pos[i]);
    let low = 0, high = 1;
    for (const axis of axes) {
      const start = dot(off, axis), run = dot(way, axis);
      if (Math.abs(run) < 1e-6) { if (Math.abs(start) > H) high = -1; continue; }
      const u = (-H - start) / run, v = (H - start) / run;
      low = Math.max(low, Math.min(u, v)); high = Math.min(high, Math.max(u, v));
    }
    if (low <= high) for (const t of [low, high]) ends.push(one.map((v, i) => v + way[i] * t));
  }
}

/// Solid cubes, however they move, knock each other away, and where they touch decides how the hit changes their spin.
function collide(cubes, dt) {
  const solid = cubes.filter((c) => s.collide && c.age >= 0 && !c.exploded), most = 2 * (s.cubeSpeed / 100 * 1.2 + 2) * dt;
  solid.forEach((a, i) => solid.slice(i + 1).forEach((b) => {
    const p = a.sides(), q = b.sides(), hit = touch(b.pos.map((v, k) => v - a.pos[k]), p, q, HALF * a.size, HALF * b.size);
    if (!hit) return;
    const ends = [];
    edgesInside(a, p, b, q, ends); edgesInside(b, q, a, p, ends);
    const place = [0, 1, 2].map((k) => ends.length ? ends.reduce((t, e) => t + e[k], 0) / ends.length : (a.pos[k] + b.pos[k]) / 2);
    // the bigger one is heavier, so it gives way less
    const side = [[a, -1], [b, 1]].map(([cube, sign]) => { const h = HALF * cube.size, ease = 1 / h ** 3; return { cube, sign, ease, turn: 1.5 * ease / h ** 2, arm: place.map((v, k) => v - cube.pos[k]) }; });
    const ease = (way) => side.reduce((t, o) => { const c = cross(o.arm, way); return t + o.ease + o.turn * dot(c, c); }, 0);
    const slide = () => { const [u, v] = side.map((o) => { const c = cross(o.cube.spin, o.arm); return o.cube.vel.map((x, k) => x + c[k]); }); return u.map((x, k) => x - v[k]); };
    const push = (way, much) => side.forEach((o) => {
      const c = cross(o.arm, way);
      o.cube.vel = o.cube.vel.map((v, k) => v + o.sign * much * o.ease * way[k]);
      o.cube.spin = o.cube.spin.map((v, k) => v + o.sign * much * o.turn * c[k]);
    });
    const closing = dot(slide(), hit.way);
    if (closing > 0.2) a.free = b.free = 0;
    if (closing > 0) {
      const much = (closing > 0.2 ? 1.95 : 1) * closing / ease(hit.way); // cubes that only lean on each other do not rattle
      push(hit.way, much);
      // the surfaces rub, which turns a glancing hit into spin
      const left = slide(), straight = dot(left, hit.way), rub = left.map((v, k) => v - straight * hit.way[k]), pace = Math.hypot(...rub);
      if (pace > 1e-4) { const way = rub.map((v) => v / pace); push(way, Math.min(pace / ease(way), 0.35 * much)); }
    }
    const apart = Math.min(hit.depth, most) / (side[0].ease + side[1].ease); // cubes that appear inside each other slide apart instead of jumping
    side.forEach((o) => { o.cube.pos = o.cube.pos.map((v, k) => v + o.sign * apart * o.ease * hit.way[k]); });
  }));
  cubes.forEach((c) => { if (c.exploded) c.scatter(cubes, dt); });
}

const CELL = 0.36, MAX_LEN = 44;
let drops, fall, halfRun, layout, textLen;
const rowStep = () => { const a = s.angle * Math.PI / 180; return CELL * (0.88 * Math.abs(Math.cos(a)) + 0.6 * Math.abs(Math.sin(a))); };
const shift = () => ({ Drift: 0.7, Circle: 1.5 })[s.view] ?? 0;

function respawn(i) {
  drops[i * 8 + 2] = -rand(0, 25); drops[i * 8 + 3] = 12 + rand(0, 31); drops[i * 8 + 4] = Math.floor(rand(0, textLen));
  fall[i] = rand(3.5, 10.5);
}
const rows = (i) => 2 * halfRun * drops[i * 8 + 1] / rowStep() + drops[i * 8 + 3];

/// Fills the view with lanes of rain, wide enough for its direction and for how far the view moves.
function layRain() {
  const key = [s.angle, s.amount, s.view, aspect].join();
  if (key === layout) return;
  layout = key;
  const a = s.angle * Math.PI / 180, cos = Math.abs(Math.cos(a)), sin = Math.abs(Math.sin(a)), extra = (0.4 + shift()) / 17;
  const wide = aspect / FOV + extra, tall = 1 / FOV + extra;
  let across = cos * wide + sin * tall;
  halfRun = sin * wide + cos * tall;
  if (s.view === "Spin" || s.view === "Sway") across = halfRun = Math.hypot(wide, tall);
  const list = [], many = 0.62 * s.amount / 100 * halfRun / tall;
  for (const [z, gain] of LAYERS) for (let x = -across * z; x < across * z; x += CELL * 0.95)
    for (let n = Math.floor(many + rand()); n > 0; n--) list.push(x, z, 0, 0, 0, gain, 1, 0);
  drops = new Float32Array(list); fall = new Float32Array(list.length / 8);
  for (let i = 0; i < fall.length; i++) { respawn(i); drops[i * 8 + 2] = rand(0, rows(i)); }
}

function view(p) {
  const a = p * 0.4, r = shift();
  return ({
    Drift: [Math.sin(p * 0.07) * r, Math.sin(p * 0.053) * r * 0.57, 0], Circle: [Math.cos(a) * r, Math.sin(a) * r, 0],
    Sway: [0, 0, Math.sin(a) * 0.2], Spin: [0, 0, p * 0.1],
  })[s.view] ?? [0, 0, 0];
}

async function start() {
  if (!gl || !gl.getExtension("EXT_color_buffer_float")) throw new Error("This demo needs WebGL 2, which this browser or graphics card does not offer.");
  const get = async (path) => { const r = await fetch(path); if (!r.ok) throw new Error(`Could not load ${path}`); return r.text(); };
  const files = ["scene.glsl", "rain.js", "code/events.js", "code/graph.py", "code/lexer.rs", "code/pool.go", "code/report.sql",
    ...["solid", "rain", "chance", "colour", "reader", "updater"].map((name) => `code/${name}.cpp`)];
  const texts = await Promise.all(files.map(get));
  sources = texts.map((t, i) => readCode(t, files[i].endsWith(".py") ? "#" : files[i].endsWith(".sql") ? "--" : "//"));
  // the rain is this project: its workings written in C++, and the source of this very page
  cpp = sources.filter((_, i) => files[i].endsWith(".cpp"));
  own = sources.slice(0, 2);
  const part = Object.fromEntries([...texts[0].matchAll(/^\/\/# (\w+)\r?\n([\s\S]*?)(?=^\/\/# |(?![\s\S]))/gm)].map((m) => [m[1], m[2]]));
  const rain = program(part.common + part.glyph + part.rain, part.ink), cube = program(part.common + part.glyph + part.cube, part.ink);
  const [down, blur, final] = ["down", "blur", "final"].map((n) => program(part.full, part[n]));
  const atlas = drawAtlas(), letters = table(), columns = table();
  const text = Array.from({ length: 160 }, () => take(180, true)).flat().map((c) => c[0]).filter((c) => (c & 255) !== 32);
  textLen = text.length;
  letters.fill(text.flatMap((c) => [c, c, c, c]));
  gl.bindVertexArray(gl.createVertexArray());

  let layers = [], bursts = 0, seen = 0, last = 0, time = 0, phase = 0, now = [0, 0, 0], jump = [0, 0, 0], viewWas = s.view, cubes = null;
  function resize() {
    const ratio = Math.min(devicePixelRatio, 1.5), w = Math.max(1, Math.round(innerWidth * ratio)), h = Math.max(1, Math.round(innerHeight * ratio));
    if (canvas.width === w && canvas.height === h && layers.length) return;
    canvas.width = w; canvas.height = h; aspect = w / h;
    layers.forEach((l) => l.free());
    layers = [layer(w, h), layer(w / 4, h / 4), layer(w / 4, h / 4), layer(w / 16, h / 16), layer(w / 16, h / 16), layer(w, h, true)];
  }
  const run = (use, from, to, x, y) => {
    gl.bindFramebuffer(gl.FRAMEBUFFER, to.fbo); gl.viewport(0, 0, to.w, to.h); bind(0, from.tex);
    use({ src: 0, stepUV: [x, y] }); gl.drawArrays(gl.TRIANGLES, 0, 3);
  };

  function frame(stamp) {
    requestAnimationFrame(frame);
    if (stamp - last < 1000 / 30 - 4) return; // 30 frames a second is plenty and keeps the machine cool
    const dt = Math.min((stamp - last) / 1000, 0.1);
    last = stamp; time += dt; phase += dt * s.viewSpeed / 100;
    gl.activeTexture(gl.TEXTURE0);
    resize(); layRain();
    // the first cube is nearly ready to blow when the page opens
    cubes ??= [new Cube(s.explode - 9), new Cube(0), new Cube(-8)];
    const target = view(phase);
    if (viewWas !== s.view) { jump = now.map((v, i) => v - target[i]); jump[2] -= Math.round(jump[2] / TAU) * TAU; viewWas = s.view; }
    jump = jump.map((v) => v * Math.exp(-dt * 3));
    now = target.map((v, i) => v + jump[i]);
    for (let i = 0; i < fall.length; i++) {
      drops[i * 8 + 2] += fall[i] * dt * s.speed / 100;
      if (drops[i * 8 + 2] > rows(i)) respawn(i);
    }
    while (cubes.length > s.cubes) { const old = cubes.pop(); gl.deleteTexture(old.table.id); gl.deleteTexture(old.places.id); }
    while (cubes.length < s.cubes) cubes.push(new Cube(0));
    cubes.forEach((c, i) => c.step(dt, i, bursts !== seen));
    collide(cubes, dt);
    seen = bursts;
    columns.fill(drops);

    const themes = SCHEMES[s.scheme], waves = new Float32Array(24);
    cubes.forEach((c, i) => waves.set(c.wave(), i * 4));
    const palette = new Float32Array(Array.from({ length: 5 }, (_, t) => themes[t % themes.length].flatMap((c) => [...linear(c), 1])).flat());
    const shared = { scale: [FOV / aspect, FOV], cam: [now[0], now[1]], roll: [Math.cos(now[2]), Math.sin(now[2])], time: time % 600, palette, atlas: 2, blocks: 3 };
    const a = s.angle * Math.PI / 180, flow = [Math.sin(a), -Math.cos(a)], [full, a1, a2, b1, b2, blocks] = layers;
    gl.enable(gl.BLEND); gl.blendFunc(gl.ONE, gl.ONE);
    gl.bindFramebuffer(gl.FRAMEBUFFER, blocks.fbo); gl.viewport(0, 0, full.w, full.h);
    gl.enable(gl.DEPTH_TEST); gl.clear(gl.DEPTH_BUFFER_BIT);
    bind(2, atlas); bind(1, null); bind(0, null);
    cube({ ...shared, glyphs: 0, parts: 1, glyphSize: GLYPH });
    cubes.forEach((c) => c.drawBox(cube));
    gl.disable(gl.DEPTH_TEST); gl.bindFramebuffer(gl.FRAMEBUFFER, full.fbo);
    gl.clearColor(0, 0, 0, 1); gl.clear(gl.COLOR_BUFFER_BIT); bind(3, blocks.tex);
    bind(1, columns.id); bind(0, letters.id);
    rain({ ...shared, letters: 0, columns: 1, textLen, maxLen: MAX_LEN, waves, flowDir: flow, lane: [-flow[1], flow[0]], cellH: CELL, rowStep: rowStep(), halfRun, tilt: 0, rainGain: 1, lead: linear(0xe0ffed) });
    gl.drawArraysInstanced(gl.TRIANGLE_STRIP, 0, 4, fall.length * MAX_LEN);
    cubes.forEach((c) => c.draw(cube));
    gl.disable(gl.BLEND);
    run(down, full, a1, 1 / full.w, 1 / full.h);
    run(blur, a1, a2, 1 / a1.w, 0); run(blur, a2, a1, 0, 1 / a1.h);
    run(down, a1, b1, 1 / a1.w, 1 / a1.h);
    for (let i = 0; i < 2; i++) { run(blur, b1, b2, 1 / b1.w, 0); run(blur, b2, b1, 0, 1 / b1.h); }
    gl.bindFramebuffer(gl.FRAMEBUFFER, null); gl.viewport(0, 0, canvas.width, canvas.height);
    [full, a1, b1].forEach((l, i) => bind(i, l.tex));
    final({ src: 0, glowA: 1, glowB: 2, back: linear(0x0e131a).map((v) => -Math.log(1 - v) / 1.5), seed: [rand(0, 50), rand(0, 50)], bright: 1, glow: s.glow / 100, edges: 1 });
    gl.drawArrays(gl.TRIANGLES, 0, 3);
    // no picture may be bound for reading while the next frame draws into it
    [0, 1, 2, 3].forEach((i) => bind(i, null));
  }
  buildForm(() => bursts++);
  requestAnimationFrame(frame);
}

function buildForm(explode) {
  const form = document.getElementById("form"), dice = new Map(), inputs = new Map();
  const roll = (key) => {
    const low = FIELDS.find((f) => f[0] === key)[2];
    s[key] = Array.isArray(low) ? pick(low)[1] : Math.round(rand(...GOOD[key]));
    inputs.get(key).value = s[key];
    showSizes();
  };
  const showSizes = () => { for (let n = 1; n <= 6; n++) inputs.get(`size${n}`).closest(".row").hidden = n > s.cubes; };
  const leave = (key, on) => {
    if (on) { randomised.add(key); roll(key); } else randomised.delete(key);
    dice.get(key).setAttribute("aria-pressed", on);
  };
  const button = (text, press) => { const b = document.createElement("button"); b.type = "button"; b.textContent = text; b.onclick = press; return b; };
  for (const [key, text, low, high] of FIELDS) {
    const label = document.createElement("label"), row = document.createElement("div");
    label.append(text);
    const input = document.createElement(Array.isArray(low) ? "select" : "input");
    if (Array.isArray(low)) for (const [name, value] of low) input.add(new Option(name, value));
    else Object.assign(input, { type: "range", min: low, max: high });
    input.value = s[key];
    input.oninput = () => { leave(key, false); s[key] = typeof s[key] === "number" ? Number(input.value) : input.value; showSizes(); };
    const die = button("🎲", () => leave(key, !randomised.has(key)));
    die.title = "Random: keep picking a new value for this";
    die.setAttribute("aria-label", `Random: ${text}`);
    dice.set(key, die); inputs.set(key, input);
    leave(key, false);
    row.className = "row";
    label.append(input);
    row.append(label, die);
    form.append(row);
  }
  showSizes();
  setInterval(() => { if (!document.hidden) randomised.forEach(roll); }, EVERY * 1000);
  const all = button("Make everything random", () => {
    const on = randomised.size < FIELDS.length;
    FIELDS.forEach(([key]) => leave(key, on));
  });
  const more = document.createElement("a");
  more.href = "https://github.com/CopperArch/code-rain-wallpaper-windows-linux"; more.textContent = "Get it as a wallpaper for Windows and Linux";
  form.append(all, button("Explode the cubes now", explode), more);
  document.getElementById("panel").open = innerWidth > 700;
}

start().catch((e) => {
  const fail = document.getElementById("fail");
  fail.textContent = e.message; fail.hidden = false;
  console.error(e);
});
