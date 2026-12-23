struct Glyph { float3 pos; uint code; float3 tok; uint face; float4 rnd; }; // face: which side, and above that which part it belongs to
struct Column { float x; float z; float head; float len; uint text; float gain; float way; float pad; };

cbuffer Frame : register(b0) {
    float2 scale; float2 cam;
    float cellH; float textLen; float maxLen; float time;
    float4 rings[6];               // where each started, how wide it is, how strong it is
    float2 flow; float2 lane;      // which way the rain runs, and across it
    float rowStep; float halfRun; float tilt; float rainGain;
    float2 roll; float2 pad0;      // cos and sin of the whole view's turn
    float4 sea;                    // see Sea.cs
    float4 lead;
    float4 palette[35];            // 5 themes of 7 kinds, linear light
};
cbuffer Cube : register(b1) {
    float3 center; float age;
    float3 axis; float cover;      // how much of the solid block inside is there
    float explodeAt; float lifeEnd; float glyphW; float glyphH;
    float angle; float size; float power; float build;
    float fade; float3 pad1;
};
StructuredBuffer<Glyph> glyphs : register(t0);
StructuredBuffer<uint> text : register(t1);
StructuredBuffer<Column> columns : register(t2);
StructuredBuffer<float4> parts : register(t4); // after the blast: where each part is, and how far it has tumbled
StructuredBuffer<float4> shape : register(t6); // which way the text on each side runs and stands, then from 64 the solid as triangles; see Shape.cs
Texture2D atlas : register(t3);
Texture2D<float> blocks : register(t5); // how far away the nearest cube is
SamplerState samp : register(s0);

struct V { float4 pos : SV_Position; float2 uv : TEXCOORD0; float3 col : COLOR0; nointerpolation uint kind : KIND; };


float hash(uint n) { n = (n << 13) ^ n; n = n * (n * n * 15731u + 789221u) + 1376312589u; return (n & 0x7fffffffu) / 2147483647.0; }
float3 spin(float3 v, float3 k, float a) { float s, c; sincos(a, s, c); return v * c + cross(k, v) * s + k * dot(k, v) * (1 - c); }
float3 rgb(uint c) { return palette[((c >> 16) & 255) * 7 + ((c >> 8) & 255)].rgb; }
float2 corner(uint v) { return float2(v & 1, v >> 1); }
float2 glyphUV(uint ch, float2 q) { uint i = ch - 32; return (float2(i % 16, i / 16) + float2(q.x, 1 - q.y)) / float2(16, 6); }
float2 turn(float2 v, float2 r) { return float2(v.x * r.x - v.y * r.y, v.x * r.y + v.y * r.x); }
float4 project(float3 p) { p.xy = turn(p.xy - cam, roll); return float4(p.xy * scale, p.z - 0.5, p.z); }

// How far the surface is lifted at a point, as in Sea.cs, and how much brighter the rings make it there.
float2 surface(float2 at) {
    float swell = 0.5 + 0.34 * sin(dot(at, float2(0.30, 0.13)) - sea.w * 0.9) + 0.09 * sin(dot(at, float2(-0.17, 0.26)) - sea.w * 0.6 + 1.7)
        + 0.07 * sin(dot(at, float2(0.08, -0.41)) - sea.w * 1.1 + 4);
    float lift = tanh(2 * sea.x * swell * swell * swell), light = 1 + lift;
    [unroll] for (int i = 0; i < 6; i++) {
        float off = distance(at, rings[i].xy) - rings[i].z, crest = rings[i].w * exp(-off * off / 2.5);
        lift += sea.z * crest * 0.45 * cos(off * 1.2);
        light *= 1 + crest * 3;
    }
    return float2(clamp(lift, -0.15, 1), light);
}

V hidden() { V o; o.pos = float4(2, 2, 2, 1); o.uv = 0; o.col = 0; o.kind = 0; return o; }

V VSRain(uint v : SV_VertexID, uint id : SV_InstanceID) {
    uint n = (uint)maxLen;
    Column c = columns[id / n];
    float row = floor(c.head) - (id % n);
    float d = c.head - row;
    if (d > c.len || row < 0) return hidden();
    float run = row * rowStep - halfRun * c.z;
    if (run > halfRun * c.z) return hidden();
    float2 way = flow * c.way;
    float3 p = float3(lane * c.x + way * run, c.z);
    // running left, the text is laid out backwards so it still reads left to right
    uint n0 = (uint)textLen, r0 = (uint)row % n0;
    uint t = text[(c.text + (way.x < -0.5 ? n0 - r0 : r0)) % n0];
    float fall = saturate(1 - d / c.len);
    float3 col = rgb(t) * fall * sqrt(fall) * 0.62;
    float tip = saturate(1.6 - d);
    col = lerp(col, lead.rgb * 1.5, tip * 0.8);
    col *= 0.85 + 0.3 * hash(id + (uint)(time * 6));
    float2 swell = surface(p.xy);
    float still = p.z;
    p.z = lerp(p.z, sea.y, swell.x);
    p.xy *= lerp(1, p.z / still, 0.35); // drawn together a little, or a near crest would have few letters left on screen
    col *= swell.y;
    float2 q = corner(v);
    float2 box = (q - 0.5) * float2(cellH * 0.5625, cellH);
    p.xy += tilt > 0.5 ? turn(box, float2(-way.y, way.x)) : box;
    V o; o.pos = project(p); o.uv = glyphUV(t & 255, q); o.col = col * c.gain * rainGain; o.kind = 0;
    return o;
}

V VSCube(uint v : SV_VertexID, uint id : SV_InstanceID) {
    Glyph g = glyphs[id];
    float2 q = corner(v), off = (q - 0.5) * float2(glyphW, glyphH);
    float3 col = rgb(g.code), p, R = shape[(g.face & 31) * 2].xyz, U = shape[(g.face & 31) * 2 + 1].xyz;
    float dt = age - explodeAt, bright;
    if (dt < 0) {
        // assemble: code leaves the rain and settles onto the faces
        float s = saturate((age * 10 / build - g.rnd.x * 5.5) / 4.5);
        if (s <= 0) return hidden();
        float e = s * s * s * (s * (s * 6 - 15) + 10);
        float charge = smoothstep(-1.8, 0, dt);
        float a = angle;
        float3 home = spin(g.pos, axis, a) * (1 - 0.09 * charge);
        home += (float3(hash(id), hash(id + 7919), hash(id + 104729)) - 0.5) * 0.09 * charge * sin(age * 40 + id);
        float3 from = float3((g.rnd.y - 0.5) * 15, 6.5 + g.rnd.z * 4, (g.rnd.w - 0.3) * 8);
        p = lerp(from, home, e);
        p.xz += float2(sin(e * 6.28), 1 - cos(e * 6.28)) * (g.rnd.w - 0.5) * 2;
        R = spin(R, axis, a); U = spin(U, axis, a);
        float facing = dot(cross(U, R), normalize(-(center + p * size)));
        float shade = lerp(0.8, facing > 0 ? 0.55 + 0.75 * facing : 0.16, e);
        R = normalize(lerp(float3(1, 0, 0), R, e) + 1e-4);
        U = normalize(lerp(float3(0, 1, 0), U, e) + 1e-4);
        bright = shade * smoothstep(0, 0.25, s) * (1 + 1.6 * charge * charge);
        bright += (1 - e) * e * 1.5;
    } else {
        // weightless: every fragment drifts and tumbles on its own until it hits a cube
        float4 part = parts[g.face >> 5];
        float a = angle;
        float3 tumble = normalize(g.rnd.yzw - 0.5 + 1e-3);
        float ta = part.w;
        p = part.xyz + spin(spin(g.pos - g.tok, axis, a), tumble, ta);
        R = spin(spin(R, axis, a), tumble, ta); U = spin(spin(U, axis, a), tumble, ta);
        float facing = abs(dot(cross(U, R), normalize(-(center + p))));
        bright = (0.5 + 0.6 * facing) * (1 + 3.5 * exp(-dt * 1.8)) * (1 - smoothstep(lifeEnd - fade, lifeEnd, age));
        col = lerp(col, 1, 0.6 * exp(-dt * 2.2));
    }
    float3 w = center + (p + R * off.x + U * off.y) * size;
    bright *= smoothstep(1.2, 4, w.z) * saturate(1.5 - w.z / 40);
    V o; o.pos = project(w); o.uv = glyphUV(g.code & 255, q); o.col = col * bright; o.kind = 0;
    return o;
}

// The inside of a cube: drawn first and unseen, it dims whatever is behind like tinted glass.
V VSBox(uint v : SV_VertexID) {
    if (cover <= 0) return hidden();
    float3 p = shape[64 + v].xyz * 2.08 * cover;
    V o; o.pos = project(center + spin(p, axis, angle) * size); o.uv = 0; o.col = 0; o.kind = 0;
    return o;
}

V VSFlash(uint v : SV_VertexID) {
    float dt = age - explodeAt;
    float shine = dt < 0 ? 0.12 * smoothstep(-1.8, 0, dt) : 0.75 * min(power, 2) * exp(-dt * 2.0);
    if (shine < 0.002) return hidden();
    float2 q = corner(v) * 2 - 1;
    float3 w = center + float3(q * size * (3.5 + 3 * saturate(dt)), 0);
    V o; o.pos = project(w); o.uv = q; o.col = float3(0.55, 0.8, 1.0) * shine; o.kind = 1;
    return o;
}

float4 PSGlyph(V i) : SV_Target {
    i.col *= i.pos.z > blocks[uint2(i.pos.xy)] ? 0.7 : 1;
    if (i.kind == 1) { float r = saturate(1 - length(i.uv)); return float4(i.col * r * r * r, 1); }
    return float4(i.col * atlas.Sample(samp, i.uv).r, 1);
}

// ---- post processing ----
Texture2D src : register(t0);
Texture2D glowA : register(t1);
Texture2D glowB : register(t2);
struct P { float4 pos : SV_Position; float2 uv : TEXCOORD0; };
cbuffer Post : register(b0) { float2 stepUV; float2 seed; float4 back; float bright; float glow; float edges; float pad2; };

P VSFull(uint v : SV_VertexID) { P o; o.uv = float2((v << 1) & 2, v & 2); o.pos = float4(o.uv * float2(2, -2) + float2(-1, 1), 0, 1); return o; }

float4 PSDown(P i) : SV_Target {
    float3 c = 0;
    [unroll] for (int y = -1; y <= 1; y += 2) [unroll] for (int x = -1; x <= 1; x += 2)
        c += src.Sample(samp, i.uv + float2(x, y) * stepUV).rgb;
    return float4(c / 4, 1);
}
float4 PSBlur(P i) : SV_Target {
    float3 c = src.Sample(samp, i.uv).rgb * 0.227027;
    c += (src.Sample(samp, i.uv + stepUV * 1.384615).rgb + src.Sample(samp, i.uv - stepUV * 1.384615).rgb) * 0.316216;
    c += (src.Sample(samp, i.uv + stepUV * 3.230769).rgb + src.Sample(samp, i.uv - stepUV * 3.230769).rgb) * 0.070270;
    return float4(c, 1);
}
float4 PSFinal(P i) : SV_Target {
    float2 d = i.uv - 0.5;
    float3 c = src.Sample(samp, i.uv).rgb * 1.25 + (glowA.Sample(samp, i.uv).rgb * 0.55 + glowB.Sample(samp, i.uv).rgb * 0.75) * glow;
    c = c * bright + back.rgb * (1 - dot(d, d) * edges);
    c *= saturate(1 - 0.75 * dot(d, d) * edges);
    c = pow(1 - exp(-c * 1.5), 1 / 2.2);
    float n = frac(sin(dot(i.pos.xy + seed, float2(12.9898, 78.233))) * 43758.5453);
    return float4(c + (n - 0.5) / 255, 1);
}
