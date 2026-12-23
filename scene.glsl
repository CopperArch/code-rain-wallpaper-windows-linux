// The picture, shared by the Linux wallpaper (OpenGL 3.3) and the browser demo (WebGL 2).
// Each program is cut out by its //# heading; the host adds the #version line.
//# common
const float PI = 3.14159265;
vec4 at(sampler2D t, int i) { return texelFetch(t, ivec2(i & 1023, i >> 10), 0); }
float hash(uint n) { n = (n << 13u) ^ n; n = n * (n * n * 15731u + 789221u) + 1376312589u; return float(n & 0x7fffffffu) / 2147483647.0; }
vec3 spin(vec3 v, vec3 k, float a) { float s = sin(a), c = cos(a); return v * c + cross(k, v) * s + k * dot(k, v) * (1.0 - c); }
vec2 turn(vec2 v, vec2 r) { return vec2(v.x * r.x - v.y * r.y, v.x * r.y + v.y * r.x); }
//# glyph
uniform vec2 scale, cam, roll;
uniform float time;
uniform vec4 palette[35]; // 5 themes of 7 kinds, linear light
out vec2 uv;
out vec3 col;
flat out int kind;
vec3 rgb(int c) { return palette[(c >> 16) * 7 + ((c >> 8) & 255)].rgb; }
vec2 corner() { return vec2(float(gl_VertexID & 1), float(gl_VertexID >> 1)); }
vec2 glyphUV(int c, vec2 q) { int i = (c & 255) - 32; return (vec2(float(i % 16), float(i / 16)) + vec2(q.x, 1.0 - q.y)) / vec2(16.0, 6.0); }
vec4 project(vec3 p) { p.xy = turn(p.xy - cam, roll); return vec4(p.xy * scale, p.z - 0.5, p.z); }
void hide() { gl_Position = vec4(2.0, 2.0, 2.0, 1.0); uv = vec2(0.0); col = vec3(0.0); kind = 0; }
//# rain
uniform sampler2D letters, columns;
uniform int textLen, maxLen;
uniform vec4 rings[6]; // where each started, how wide it is, how strong it is
uniform vec4 sea; // wave strength, how near the crests come, how much rings move the surface, how far the waves have run
uniform vec2 flowDir, lane;
uniform float cellH, rowStep, halfRun, tilt, rainGain;
uniform vec3 lead;
// How far the surface is lifted at a point, and how much brighter the rings make it there. The host works out the same surface to push the cubes.
vec2 surface(vec2 at) {
    float swell = 0.5 + 0.34 * sin(dot(at, vec2(0.30, 0.13)) - sea.w * 0.9) + 0.09 * sin(dot(at, vec2(-0.17, 0.26)) - sea.w * 0.6 + 1.7)
        + 0.07 * sin(dot(at, vec2(0.08, -0.41)) - sea.w * 1.1 + 4.0);
    float lift = tanh(2.0 * sea.x * swell * swell * swell), light = 1.0 + lift;
    for (int i = 0; i < 6; i++) {
        float off = distance(at, rings[i].xy) - rings[i].z, crest = rings[i].w * exp(-off * off / 2.5);
        lift += sea.z * crest * 0.45 * cos(off * 1.2);
        light *= 1.0 + crest * 3.0;
    }
    return vec2(clamp(lift, -0.15, 1.0), light);
}
void main() {
    int id = gl_InstanceID;
    vec4 a = at(columns, id / maxLen * 2), b = at(columns, id / maxLen * 2 + 1); // x z head len, text gain way
    float row = floor(a.z) - float(id % maxLen), d = a.z - row;
    float run = row * rowStep - halfRun * a.y;
    if (d > a.w || row < 0.0 || run > halfRun * a.y) { hide(); return; }
    vec2 way = flowDir * b.z;
    vec3 p = vec3(lane * a.x + way * run, a.y);
    // running left, the text is laid out backwards so it still reads left to right
    int r = int(row) % textLen;
    int t = int(at(letters, (int(b.x) + (way.x < -0.5 ? textLen - r : r)) % textLen).r);
    float fall = clamp(1.0 - d / a.w, 0.0, 1.0);
    vec3 c = rgb(t) * fall * sqrt(fall) * 0.62;
    c = mix(c, lead * 1.5, clamp(1.6 - d, 0.0, 1.0) * 0.8);
    c *= 0.85 + 0.3 * hash(uint(id) + uint(time * 6.0));
    vec2 swell = surface(p.xy);
    p.z = mix(p.z, sea.y, swell.x);
    p.xy *= mix(1.0, p.z / a.y, 0.35); // drawn together a little, or a near crest would have few letters left on screen
    c *= swell.y;
    vec2 q = corner(), box = (q - 0.5) * vec2(cellH * 0.5625, cellH);
    p.xy += tilt > 0.5 ? turn(box, vec2(-way.y, way.x)) : box;
    gl_Position = project(p); uv = glyphUV(t, q); col = c * b.y * rainGain; kind = 0;
}
//# cube
uniform sampler2D solid; // which way the text on each side runs and stands, then from 64 the shape as triangles
uniform sampler2D glyphs, parts; // parts: after the blast, where each one is and how far it has tumbled
uniform vec3 center, axis;
uniform float age, explodeAt, lifeEnd, angle, size, power, build, fade, cover;
uniform vec2 glyphSize;
uniform int flash; // 0: the code, 1: the flash, 2: the block inside, drawn first and unseen, that dims what is behind like tinted glass
void main() {
    float dt = age - explodeAt;
    vec2 q = corner();
    if (flash == 2) {
        vec3 p = at(solid, 64 + gl_VertexID).xyz * 2.08 * cover;
        hide();
        if (cover > 0.0) gl_Position = project(center + spin(p, axis, angle) * size);
        return;
    }
    if (flash == 1) {
        float shine = dt < 0.0 ? 0.12 * smoothstep(-1.8, 0.0, dt) : 0.75 * min(power, 2.0) * exp(-dt * 2.0);
        if (shine < 0.002) { hide(); return; }
        q = q * 2.0 - 1.0;
        gl_Position = project(center + vec3(q * size * (3.5 + 3.0 * clamp(dt, 0.0, 1.0)), 0.0));
        uv = q; col = vec3(0.55, 0.8, 1.0) * shine; kind = 1;
        return;
    }
    int id = gl_InstanceID;
    vec4 g0 = at(glyphs, id * 3), g1 = at(glyphs, id * 3 + 1), rnd = at(glyphs, id * 3 + 2);
    int face = int(g1.w) & 31;
    vec3 pos = g0.xyz, tok = g1.xyz, p, R = at(solid, face * 2).xyz, U = at(solid, face * 2 + 1).xyz, c = rgb(int(g0.w));
    float bright;
    if (dt < 0.0) {
        // assemble: code leaves the rain and settles onto the faces
        float s = clamp((age * 10.0 / build - rnd.x * 5.5) / 4.5, 0.0, 1.0);
        if (s <= 0.0) { hide(); return; }
        float e = s * s * s * (s * (s * 6.0 - 15.0) + 10.0), charge = smoothstep(-1.8, 0.0, dt);
        vec3 home = spin(pos, axis, angle) * (1.0 - 0.09 * charge);
        uint n = uint(id);
        home += (vec3(hash(n), hash(n + 7919u), hash(n + 104729u)) - 0.5) * 0.09 * charge * sin(age * 40.0 + float(id));
        vec3 from = vec3((rnd.y - 0.5) * 15.0, 6.5 + rnd.z * 4.0, (rnd.w - 0.3) * 8.0);
        p = mix(from, home, e);
        p.xz += vec2(sin(e * 6.28), 1.0 - cos(e * 6.28)) * (rnd.w - 0.5) * 2.0;
        R = spin(R, axis, angle); U = spin(U, axis, angle);
        float facing = dot(cross(U, R), normalize(-(center + p * size)));
        float shade = mix(0.8, facing > 0.0 ? 0.55 + 0.75 * facing : 0.16, e);
        R = normalize(mix(vec3(1, 0, 0), R, e) + 1e-4);
        U = normalize(mix(vec3(0, 1, 0), U, e) + 1e-4);
        bright = shade * smoothstep(0.0, 0.25, s) * (1.0 + 1.6 * charge * charge) + (1.0 - e) * e * 1.5;
    } else {
        // weightless: every fragment drifts and tumbles on its own until it hits a cube
        vec4 part = at(parts, int(g1.w) >> 5);
        vec3 tumble = normalize(rnd.yzw - 0.5 + 1e-3);
        float ta = part.w;
        p = part.xyz + spin(spin(pos - tok, axis, angle), tumble, ta);
        R = spin(spin(R, axis, angle), tumble, ta); U = spin(spin(U, axis, angle), tumble, ta);
        float facing = abs(dot(cross(U, R), normalize(-(center + p))));
        bright = (0.5 + 0.6 * facing) * (1.0 + 3.5 * exp(-dt * 1.8)) * (1.0 - smoothstep(lifeEnd - fade, lifeEnd, age));
        c = mix(c, vec3(1.0), 0.6 * exp(-dt * 2.2));
    }
    vec2 off = (q - 0.5) * glyphSize;
    vec3 w = center + (p + R * off.x + U * off.y) * size;
    bright *= smoothstep(1.2, 4.0, w.z) * clamp(1.5 - w.z / 40.0, 0.0, 1.0);
    gl_Position = project(w); uv = glyphUV(int(g0.w), q); col = c * bright; kind = 0;
}
//# ink
uniform sampler2D atlas, blocks; // blocks: how far away the nearest cube is
in vec2 uv;
in vec3 col;
flat in int kind;
out vec4 color;
void main() {
    float r = clamp(1.0 - length(uv), 0.0, 1.0);
    float seen = gl_FragCoord.z > texelFetch(blocks, ivec2(gl_FragCoord.xy), 0).r ? 0.7 : 1.0;
    color = vec4(col * seen * (kind == 1 ? r * r * r : texture(atlas, uv).r), 1.0);
}
//# full
out vec2 uv;
void main() { uv = vec2(float((gl_VertexID << 1) & 2), float(gl_VertexID & 2)); gl_Position = vec4(uv * 2.0 - 1.0, 0.0, 1.0); }
//# down
uniform sampler2D src;
uniform vec2 stepUV;
in vec2 uv;
out vec4 color;
void main() {
    color = vec4((texture(src, uv + stepUV).rgb + texture(src, uv - stepUV).rgb
        + texture(src, uv + stepUV * vec2(1, -1)).rgb + texture(src, uv + stepUV * vec2(-1, 1)).rgb) / 4.0, 1.0);
}
//# blur
uniform sampler2D src;
uniform vec2 stepUV;
in vec2 uv;
out vec4 color;
void main() {
    vec3 c = texture(src, uv).rgb * 0.227027;
    c += (texture(src, uv + stepUV * 1.384615).rgb + texture(src, uv - stepUV * 1.384615).rgb) * 0.316216;
    c += (texture(src, uv + stepUV * 3.230769).rgb + texture(src, uv - stepUV * 3.230769).rgb) * 0.070270;
    color = vec4(c, 1.0);
}
//# final
uniform sampler2D src, glowA, glowB;
uniform vec3 back;
uniform vec2 seed;
uniform float bright, glow, edges;
in vec2 uv;
out vec4 color;
void main() {
    vec2 d = uv - 0.5;
    vec3 c = texture(src, uv).rgb * 1.25 + (texture(glowA, uv).rgb * 0.55 + texture(glowB, uv).rgb * 0.75) * glow;
    c = c * bright + back * (1.0 - dot(d, d) * edges);
    c *= clamp(1.0 - 0.75 * dot(d, d) * edges, 0.0, 1.0);
    c = pow(1.0 - exp(-c * 1.5), vec3(1.0 / 2.2));
    float n = fract(sin(dot(gl_FragCoord.xy + seed, vec2(12.9898, 78.233))) * 43758.5453);
    color = vec4(c + (n - 0.5) / 255.0, 1.0);
}
