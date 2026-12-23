using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Vortice.D3DCompiler;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;

namespace CodeRain;

[StructLayout(LayoutKind.Sequential)]
struct Glyph { public Vector3 Pos; public uint Code; public Vector3 Tok; public uint Face; public Vector4 Rnd; }

[StructLayout(LayoutKind.Sequential)]
struct Column { public float X, Z, Head, Len; public uint Text; public float Gain, Way, Pad; }

[StructLayout(LayoutKind.Sequential)]
struct FrameData
{
    public Vector2 Scale, Cam; public float CellH, TextLen, MaxLen, Time; public Rings Rings;
    public Vector2 Flow, Lane; public float RowStep, HalfRun, Tilt, RainGain; public Vector2 Roll, Pad; public Vector4 Sea, Lead; public Palette Palette;
}

[InlineArray(Sea.MaxRings)] struct Rings { Vector4 first; }
[InlineArray(Scheme.ThemeCount * Scheme.Kinds)] struct Palette { Vector4 first; }

[StructLayout(LayoutKind.Sequential)]
struct PostData { public Vector2 Step, Seed; public Vector4 Back; public float Bright, Glow, Edges, Pad; }

[StructLayout(LayoutKind.Sequential)]
struct CubeData { public Vector3 Center; public float Age; public Vector3 Axis; public float Cover; public float ExplodeAt, LifeEnd, GlyphW, GlyphH, Angle, Size, Power, Build, Fade; public Vector3 Pad; }

/// Device, shaders and the glyph atlas shared by every screen.
sealed class Gpu : IDisposable
{
    public readonly ID3D11Device Device;
    public readonly ID3D11DeviceContext Ctx;
    public readonly ID3D11VertexShader RainVS, CubeVS, BoxVS, FlashVS, FullVS;
    public readonly ID3D11PixelShader GlyphPS, DownPS, BlurPS, FinalPS;
    public readonly ID3D11ShaderResourceView Atlas, Text;
    public readonly ID3D11ShaderResourceView[] Shapes;
    public readonly ID3D11SamplerState Sampler;
    public readonly ID3D11BlendState Additive;
    public readonly ID3D11RasterizerState NoCull;
    public readonly int TextLen;

    public Gpu()
    {
        D3D11.D3D11CreateDevice(null, DriverType.Hardware, DeviceCreationFlags.BgraSupport,
            new[] { FeatureLevel.Level_11_0 }, out ID3D11Device? device, out ID3D11DeviceContext? ctx).CheckError();
        Device = device!; Ctx = ctx!;
        // games and other programs get the graphics card first; drivers may refuse, which is fine
        try { using var dxgi = Device.QueryInterface<IDXGIDevice>(); dxgi.SetGPUThreadPriority(-7); } catch (SharpGen.Runtime.SharpGenException) { }

        using var reader = new StreamReader(typeof(Gpu).Assembly.GetManifestResourceStream("Shaders.hlsl")!);
        string hlsl = reader.ReadToEnd();
        byte[] Build(string entry, string profile) => Compiler.Compile(hlsl, entry, "Shaders.hlsl", profile).ToArray();
        RainVS = Device.CreateVertexShader(Build("VSRain", "vs_5_0"));
        CubeVS = Device.CreateVertexShader(Build("VSCube", "vs_5_0"));
        BoxVS = Device.CreateVertexShader(Build("VSBox", "vs_5_0"));
        FlashVS = Device.CreateVertexShader(Build("VSFlash", "vs_5_0"));
        FullVS = Device.CreateVertexShader(Build("VSFull", "vs_5_0"));
        GlyphPS = Device.CreatePixelShader(Build("PSGlyph", "ps_5_0"));
        DownPS = Device.CreatePixelShader(Build("PSDown", "ps_5_0"));
        BlurPS = Device.CreatePixelShader(Build("PSBlur", "ps_5_0"));
        FinalPS = Device.CreatePixelShader(Build("PSFinal", "ps_5_0"));

        Sampler = Device.CreateSamplerState(new SamplerDescription
        {
            Filter = Filter.Anisotropic, MaxAnisotropy = 8, MaxLOD = float.MaxValue,
            AddressU = TextureAddressMode.Clamp, AddressV = TextureAddressMode.Clamp, AddressW = TextureAddressMode.Clamp,
        });
        var blend = new BlendDescription();
        blend.RenderTarget[0] = new RenderTargetBlendDescription
        {
            BlendEnable = true, SourceBlend = Blend.One, DestinationBlend = Blend.One, BlendOperation = BlendOperation.Add,
            SourceBlendAlpha = Blend.One, DestinationBlendAlpha = Blend.One, BlendOperationAlpha = BlendOperation.Add,
            RenderTargetWriteMask = ColorWriteEnable.All,
        };
        Additive = Device.CreateBlendState(blend);
        NoCull = Device.CreateRasterizerState(new RasterizerDescription(CullMode.None, FillMode.Solid) { DepthClipEnable = true });

        Atlas = BuildAtlas();
        var rng = new Random();
        var text = new List<uint>();
        for (int i = 0; i < 160; i++)
            text.AddRange(CodeText.Take(rng, 180, rain: true).Where(c => c.Ch != ' ').Select(c => c.Packed));
        TextLen = text.Count;
        Text = Fixed(text.ToArray());
        Shapes = Enum.GetValues<CubeShape>().Select(k => Fixed(Shape.Of(k).Texels)).ToArray();
    }

    /// A list the shaders read that never changes.
    ID3D11ShaderResourceView Fixed<T>(T[] data) where T : unmanaged
    {
        using var buffer = Structured<T>(data.Length);
        Ctx.UpdateSubresource(data, buffer);
        return Device.CreateShaderResourceView(buffer);
    }

    public ID3D11Buffer Structured<T>(int count) where T : unmanaged => Device.CreateBuffer(new BufferDescription(
        (uint)(count * Marshal.SizeOf<T>()), BindFlags.ShaderResource, ResourceUsage.Default, CpuAccessFlags.None,
        ResourceOptionFlags.BufferStructured, (uint)Marshal.SizeOf<T>()));

    public ID3D11Buffer Constant<T>() where T : unmanaged =>
        Device.CreateBuffer(new BufferDescription((uint)Unsafe.SizeOf<T>(), BindFlags.ConstantBuffer));

    unsafe ID3D11ShaderResourceView BuildAtlas()
    {
        const int cw = 72, ch = 128, w = cw * 16, h = ch * 6;
        using var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        using (var font = PickFont(104))
        {
            g.Clear(System.Drawing.Color.Black);
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            var fmt = new StringFormat(StringFormat.GenericTypographic) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            fmt.FormatFlags |= StringFormatFlags.NoClip | StringFormatFlags.NoWrap;
            for (int i = 1; i < 95; i++)
                g.DrawString(((char)(32 + i)).ToString(), font, Brushes.White, new RectangleF(i % 16 * cw, i / 16 * ch, cw, ch), fmt);
        }
        var data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        using var tex = Device.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, w, h, 1, 5,
            BindFlags.ShaderResource | BindFlags.RenderTarget, miscFlags: ResourceOptionFlags.GenerateMips));
        Ctx.UpdateSubresource(tex, 0, null, data.Scan0, (uint)data.Stride, 0);
        bmp.UnlockBits(data);
        var srv = Device.CreateShaderResourceView(tex);
        Ctx.GenerateMips(srv);
        return srv;
    }

    static Font PickFont(float px)
    {
        foreach (var name in new[] { "Cascadia Mono", "Consolas", "Courier New" })
        {
            var f = new Font(name, px, FontStyle.Bold, GraphicsUnit.Pixel);
            if (f.Name == name) return f;
            f.Dispose();
        }
        return new Font(FontFamily.GenericMonospace, px, GraphicsUnit.Pixel);
    }

    public void Dispose() { Ctx.ClearState(); Ctx.Flush(); Ctx.Dispose(); Device.Dispose(); }
}

/// One code cube, or another shape: assembles, turns, travels, explodes, drifts away, then is reborn with new code.
sealed class CodeCube : IDisposable
{
    const float Half = 2.15f;

    /// A word that came off in the blast. Place and speeds are measured from the cube's centre, in cube sizes.
    struct Part { public Vector3 From, Place, Drift, Blast; public Vector4 Rnd; public float Turned, Rate; }

    readonly Gpu gpu;
    readonly ID3D11Buffer buffer, places, constants;
    readonly ID3D11ShaderResourceView view, placeView;
    readonly List<Part> parts = new(Shape.MostCells);
    readonly Vector4[] spots = new Vector4[Shape.MostCells];
    CubeShape kind;
    double age, blastAge, travel;
    bool exploded, placed;
    int count;
    float omega, size = 1, range = 1, free; // free: seconds since another cube last knocked it
    float wall, nearest = 99, squeezed; // the nearest it can get to the screen, may get now, and how long a wave has pressed it there
    readonly Body body = new();
    Vector3 home, heading, goal; // home: a little out of line, so a row of cubes looks natural

    public CodeCube(Gpu gpu, double startAge, CubeShape shape, Random rng)
    {
        this.gpu = gpu; age = startAge; kind = shape;
        buffer = gpu.Structured<Glyph>(Shape.MostCells);
        view = gpu.Device.CreateShaderResourceView(buffer);
        places = gpu.Structured<Vector4>(spots.Length);
        placeView = gpu.Device.CreateShaderResourceView(places);
        constants = gpu.Constant<CubeData>();
        Reset(rng);
    }

    void Reset(Random rng)
    {
        float Rand(float a, float b) => a + (b - a) * rng.NextSingle();
        home = new Vector3(Rand(-0.7f, 0.7f), Rand(-1.3f, 1.3f), Rand(15, 18.5f));
        omega = Rand(0.2f, 0.32f);
        body.Spin = Vector3.Normalize(new Vector3(Rand(-0.6f, 0.6f), rng.Next(2) == 0 ? 1 : -1, Rand(-0.35f, 0.35f))) * 1e-3f;
        body.Turn = Quaternion.Identity; body.Velocity = default; free = nearest = 99; squeezed = 0; exploded = false; placed = false;
        float Either(float v) => rng.Next(2) == 0 ? v : -v;
        heading = Vector3.Normalize(new Vector3(Either(Rand(0.5f, 0.9f)), Either(Rand(0.4f, 0.8f)), Either(Rand(0.4f, 0.8f))));
        Write(rng);
    }

    /// Covers its sides with new code.
    void Write(Random rng)
    {
        body.Shape = Shape.Of(kind);
        parts.Clear();
        var list = new List<Glyph>(Shape.MostCells);
        foreach (var block in body.Shape.Text)
        {
            var code = CodeText.Take(rng, block.Sum(line => line.Length));
            int first = 0;
            foreach (var line in block)
            {
                for (int i = 0; i < line.Length;)
                {
                    // each word is one rigid fragment, so it stays readable as it floats away
                    int end = i;
                    Vector3 middle = default;
                    for (; end < line.Length && code[first + end].Token == code[first + i].Token; end++) middle += line[end].At;
                    middle *= Half / (end - i);
                    var rnd = new Vector4(rng.NextSingle(), rng.NextSingle(), rng.NextSingle(), rng.NextSingle());
                    for (; i < end; i++)
                        if (code[first + i].Ch != ' ')
                            list.Add(new Glyph { Pos = line[i].At * Half, Code = code[first + i].Packed, Tok = middle, Face = (uint)(line[i].Side | parts.Count << 5), Rnd = rnd });
                    parts.Add(new Part { From = middle, Rnd = rnd });
                }
                first += line.Length;
            }
        }
        count = list.Count;
        while (list.Count < Shape.MostCells) list.Add(default);
        gpu.Ctx.UpdateSubresource(list.ToArray(), buffer);
    }

    static double Build(Settings s) => s.Explode ? Math.Min(s.BuildTime, s.ExplodeAfter * 0.8) : s.BuildTime;

    /// True at the moment it explodes.
    public bool Step(double dt, Settings s, bool burst, int slot, Random rng, float aspect, Sea sea)
    {
        age += dt;
        (float scale, range) = s.Fit(aspect);
        size = s.SizeOf(slot) * scale; body.Half = Half * size;
        if (!exploded && kind != s.ShapeOf(slot)) { kind = s.ShapeOf(slot); Write(rng); }
        if (age < 0) return false;
        if (exploded)
        {
            // the pieces keep the cube's momentum for a while
            body.Center += body.Velocity * (float)dt;
            body.Velocity *= MathF.Exp(-(float)dt * 0.5f);
            if (age > blastAge + s.FloatTime) { age = 0; kind = s.ShapeOf(slot); Reset(rng); }
            return false;
        }
        Turn((float)dt, omega * (float)s.CubeSpin / 100);
        Travel((float)dt, s, slot, aspect);
        bool crushed = Ride(sea, (float)dt);
        if ((s.Explode && age >= s.ExplodeAfter) || ((burst || crushed) && age >= Build(s))) { exploded = true; blastAge = age; Burst((float)s.ExplodePower / 100); }
        return exploded;
    }

    /// A wave lifts the corners it gets under, which also tips the cube over. True once it has been squeezed against the screen.
    bool Ride(Sea sea, float dt)
    {
        wall = 4.5f + 3 * size;
        bool lifted = false;
        float deepest = 0;
        for (int corner = 0; sea.Moves && corner < 4; corner++)
        {
            var at = body.Center + new Vector3((corner & 1) * 2 - 1, ((corner & 2) - 1), 1) * 0.45f * body.Half;
            float under = body.Center.Z + body.Half - sea.Depth(new(at.X, at.Y));
            deepest = Math.Max(deepest, under);
            float push = 18 * Math.Min(under, 3) + 5 * body.Velocity.Z;
            if (under <= 0 || push <= 0) continue;
            lifted = true;
            body.Push(at, new Vector3(0, 0, -push * dt * body.Weight / 4));
        }
        // it may come nearer than on its own path while a wave carries it, and backs off slowly afterwards
        nearest = lifted ? wall : nearest + 3 * dt;
        squeezed = lifted && deepest > 0.5f && body.Center.Z < wall + 0.4f ? squeezed + dt : 0;
        return squeezed > 0.1f;
    }

    /// How far a cube may go to the sides at a given distance.
    Vector2 Room(float z, float aspect) =>
        Vector2.Max(Vector2.Zero, new Vector2(z / Scene.Fov * aspect, z / Scene.Fov) - new Vector2(2.7f * size)) * range;

    /// A hit changes the spin at once; the cube then slowly gets back to its usual rate, about its new axis.
    void Turn(float dt, float usual)
    {
        float rate = body.Spin.Length();
        if (rate > 1e-5f)
            body.Spin *= MathF.Min(6, placed ? usual + (rate - usual) * MathF.Exp(-dt * 0.25f) : usual) / rate;
        body.Rotate(dt);
    }

    void Travel(float dt, Settings s, int slot, float aspect)
    {
        float speed = (float)s.CubeSpeed / 100;
        int total = Math.Max(1, (int)s.CubeCount);
        float near = Math.Max(17 - 6 * range, 7 + 3.7f * size), far = Math.Max(near, 17 + 9 * range);
        var rest = home + new Vector3(((slot + 0.5f) / total * 2 - 1) * 3.5f * aspect, 0, 0);
        travel += dt * speed * 0.25;
        if (s.CubeMove == CubeMove.Bounce)
        {
            if (!placed) { body.Center = rest; body.Velocity = heading * speed * 1.2f; placed = true; }
            Bounce(dt, speed * 1.2f, aspect, near, far);
            goal = body.Center;
            return;
        }
        float a = (float)travel + slot * MathF.Tau / total;
        // towards you and away again, each cube in its own time
        float depth = near + (far - near) * (0.5f + 0.5f * MathF.Sin((float)travel * 0.8f + slot * 2.4f));
        var reach = Room(depth, aspect);
        var target = s.CubeMove switch
        {
            CubeMove.Circle => new Vector3(MathF.Cos(a) * reach.X, MathF.Sin(a) * reach.Y, depth),
            CubeMove.FigureEight => new Vector3(MathF.Sin(a) * reach.X, MathF.Sin(2 * a) * reach.Y, depth),
            CubeMove.SideToSide => new Vector3(MathF.Sin(a) * reach.X, rest.Y, depth),
            CubeMove.UpDown => new Vector3(rest.X, MathF.Sin(a) * reach.Y, depth),
            CubeMove.Wander => new Vector3(new Vector2(MathF.Sin(a * 0.9f) * 0.6f + MathF.Sin(a * 1.7f + slot * 2) * 0.4f, MathF.Cos(a * 1.3f) * 0.6f + MathF.Sin(a * 0.7f + slot) * 0.4f) * reach, depth),
            _ => rest,
        };
        if (!placed) { body.Center = goal = target; placed = true; }
        // drawn along the path as if by a spring; a knocked cube flies wherever the hit sent it before that takes hold again
        free += dt;
        float hold = MathF.Pow(Math.Min(1, free / 5), 2);
        var along = dt > 0 ? (target - goal) / dt : default;
        if (along.Length() > 10) along *= 10 / along.Length(); // a changed setting moves the path at once
        goal = target;
        body.Velocity += ((goal - body.Center) * 1.5f + (along - body.Velocity) * 2) * hold * dt;
        body.Center += body.Velocity * dt;
        Stay(dt, aspect, near, far);
    }

    /// Straight on, in all three directions, until a wall or another cube is in the way.
    void Bounce(float dt, float usual, float aspect, float near, float far)
    {
        // a knock can take nearly all of a cube's speed, so it picks up again
        float pace = body.Velocity.Length();
        body.Velocity = pace < 0.01f ? new Vector3(0, 0, usual) : body.Velocity * (1 + (usual / pace - 1) * (1 - MathF.Exp(-dt)));
        body.Center += body.Velocity * dt;
        Stay(dt, aspect, near, far);
    }

    /// Turns it back at the edges of the room it has.
    void Stay(float dt, float aspect, float near, float far)
    {
        var side = Room(Math.Clamp(body.Center.Z, near, far), aspect);
        if (body.Center.Z < near) // carried by a wave: stay in sight
        {
            float pull = (near - body.Center.Z) * 0.3f * dt;
            body.Velocity -= new Vector3(body.Center.X, body.Center.Y, 0) * pull;
            near = Math.Clamp(nearest, wall, near);
        }
        Keep(ref body.Center.X, ref body.Velocity.X, -side.X, side.X, dt);
        Keep(ref body.Center.Y, ref body.Velocity.Y, -side.Y, side.Y, dt);
        Keep(ref body.Center.Z, ref body.Velocity.Z, near, far, dt);
    }

    static void Keep(ref float place, ref float way, float low, float high, float dt)
    {
        if (place >= low && place <= high) return;
        way = place < low ? MathF.Abs(way) : -MathF.Abs(way);
        // glides back in if a changed setting has left it far outside
        float inside = Math.Clamp(place, low, high);
        place += Math.Clamp(inside - place, -12 * dt, 12 * dt);
    }

    /// Solid cubes, however they move, knock each other away and set each other spinning.
    public static void Collide(List<CodeCube> cubes, float dt, Settings s)
    {
        float most = 2 * ((float)s.CubeSpeed / 100 * 1.2f + 2) * dt;
        for (int i = 0; s.CubesCollide && i < cubes.Count; i++)
            for (int j = i + 1; j < cubes.Count; j++)
                if (cubes[i].Solid && cubes[j].Solid && Body.Hit(cubes[i].body, cubes[j].body, most)) cubes[i].free = cubes[j].free = 0;
        foreach (var cube in cubes)
            if (cube.exploded) cube.Scatter(cubes, dt, s);
    }

    /// Every word gets its own way to fly, on top of what the cube was doing.
    void Burst(float power)
    {
        var all = CollectionsMarshal.AsSpan(parts);
        foreach (ref var part in all)
        {
            var r = part.Rnd;
            part.Place = Vector3.Transform(part.From, body.Turn) * 0.91f;
            var way = Vector3.Normalize(part.Place + (new Vector3(r.X, r.Y, r.Z) - new Vector3(0.5f)) * 2.4f);
            part.Drift = (way * (0.22f + 0.5f * r.W * r.W + 0.12f * r.X) + Vector3.Cross(body.Spin, part.Place) * 0.6f) * power - new Vector3(0, 0, 0.1f);
            part.Blast = way * power * (0.65f + 1.43f * r.Z);
            part.Turned = 0; part.Rate = (r.Y - 0.5f) * 0.9f;
        }
    }

    /// Moves the parts. They bounce off cubes that are still whole, and push them a little.
    void Scatter(List<CodeCube> cubes, float dt, Settings s)
    {
        var all = CollectionsMarshal.AsSpan(parts);
        float slow = MathF.Exp(-dt * 1.3f);
        foreach (ref var part in all)
        {
            part.Place += (part.Drift + part.Blast) * dt;
            part.Blast *= slow;
            part.Turned += part.Rate * dt;
        }
        float weight = body.Weight / Math.Max(1, all.Length);
        foreach (var cube in cubes)
        {
            float block = s.CubesCollide ? cube.body.Half * cube.Cover(s) : 0, skin = 0.12f * size;
            if (block <= 0) continue;
            float reach = cube.body.Shape.Reach * block + 2 * skin;
            var into = Quaternion.Conjugate(cube.body.Turn);
            foreach (ref var part in all)
            {
                var at = body.Center + part.Place * size;
                if (Vector3.DistanceSquared(at, cube.body.Center) > reach * reach) continue;
                var inside = Vector3.Transform(at - cube.body.Center, into);
                // it leaves through the side it is nearest to
                float gap = float.MinValue;
                Vector3 normal = default;
                foreach (var side in cube.body.Shape.Sides)
                {
                    float off = Vector3.Dot(side.Out, inside) - side.Far * block;
                    if (off > gap) { gap = off; normal = side.Out; }
                    if (gap >= skin) break;
                }
                if (gap >= skin) continue;
                normal = Vector3.Transform(normal, cube.body.Turn);
                part.Place += normal * (Math.Min(skin - gap, 10 * dt) / size);
                float closing = Vector3.Dot(body.Velocity + (part.Drift + part.Blast) * size - cube.body.SpeedAt(at - cube.body.Center), normal);
                if (closing >= 0) continue;
                float blast = Vector3.Dot(part.Blast, normal), turned = blast < 0 ? -1.6f * blast : 0;
                part.Blast += normal * turned;
                part.Drift += normal * (-1.6f * closing / size - turned);
                part.Rate = -MathF.CopySign(Math.Min(3, MathF.Abs(part.Rate) - 0.5f * closing), part.Rate);
                cube.body.Push(at, normal * (1.6f * closing * weight));
            }
        }
        for (int i = 0; i < all.Length; i++) spots[i] = new Vector4(all[i].Place, all[i].Turned);
        gpu.Ctx.UpdateSubresource(spots, places);
    }

    /// How much of the solid block inside is there: it grows as the code settles and is gone after the blast.
    float Cover(Settings s)
    {
        if (!Solid) return 0;
        float charge = s.Explode ? Math.Clamp((float)(age - s.ExplodeAfter) / 1.8f + 1, 0, 1) : 0;
        return Math.Clamp((float)(age / Build(s)) * 4 - 3, 0, 1) * (1 - 0.09f * charge * charge * (3 - 2 * charge));
    }

    bool Solid => age >= 0 && !exploded;

    public Vector2 Place => new(body.Center.X, body.Center.Y);

    /// Draws the block that dims what is behind the cube. All cubes do this before anything else is drawn.
    public void DrawBox(Settings s)
    {
        if (age < 0) return;
        double blast = exploded ? blastAge : s.Explode ? s.ExplodeAfter : age + 1000;
        var turn = body.Turn;
        float sin = new Vector3(turn.X, turn.Y, turn.Z).Length();
        var data = new CubeData
        {
            Center = body.Center, Age = (float)age, Axis = sin > 1e-5f ? new Vector3(turn.X, turn.Y, turn.Z) / sin : Vector3.UnitY, Cover = Cover(s),
            ExplodeAt = (float)blast, LifeEnd = (float)(blast + s.FloatTime), GlyphW = Half * Shape.GlyphW, GlyphH = Half * Shape.GlyphH,
            Angle = 2 * MathF.Atan2(sin, turn.W), Size = size, Power = (float)s.ExplodePower / 100, Build = (float)Build(s),
            Fade = (float)Math.Min(7, s.FloatTime * 0.4),
        };
        gpu.Ctx.UpdateSubresource(in data, constants);
        gpu.Ctx.VSSetConstantBuffer(1, constants);
        gpu.Ctx.VSSetShaderResource(6, gpu.Shapes[(int)kind]);
        gpu.Ctx.Draw((uint)(body.Shape.Texels.Length - Shape.Mesh), 0);
    }

    public void Draw()
    {
        if (age < 0) return;
        gpu.Ctx.VSSetConstantBuffer(1, constants);
        gpu.Ctx.VSSetShaderResource(4, placeView);
        gpu.Ctx.VSSetShaderResource(0, view);
        gpu.Ctx.VSSetShaderResource(6, gpu.Shapes[(int)kind]);
        gpu.Ctx.VSSetShader(gpu.FlashVS);
        gpu.Ctx.DrawInstanced(4, 1, 0, 0);
        gpu.Ctx.VSSetShader(gpu.CubeVS);
        gpu.Ctx.DrawInstanced(4, (uint)count, 0, 0);
    }

    public void Dispose() { view.Dispose(); buffer.Dispose(); placeView.Dispose(); places.Dispose(); constants.Dispose(); }
}

/// The whole picture for one screen, drawn into any render target.
sealed class Scene : IDisposable
{
    public const int MaxCubes = 6;
    public const float Fov = 2.4142f; // 1 / tan(45 / 2)
    const float BaseCell = 0.36f;
    static readonly (float Z, float Gain)[] Layers = { (17f, 0.75f), (23f, 0.5f), (31f, 0.32f) };

    sealed record Target(ID3D11Texture2D Tex, ID3D11RenderTargetView Rtv, ID3D11ShaderResourceView Srv, int W, int H) : IDisposable
    {
        public void Dispose() { Rtv.Dispose(); Srv.Dispose(); Tex.Dispose(); }
    }

    readonly Gpu gpu;
    readonly Random rng;
    readonly int w, h, seed;
    int detail;
    readonly string display;
    readonly float aspect;
    ID3D11Texture2D depth = null!;
    ID3D11DepthStencilView depthView = null!;
    ID3D11ShaderResourceView blocks = null!;
    Target hdr = null!, a1 = null!, a2 = null!, b1 = null!, b2 = null!;
    readonly ID3D11Buffer frame, post;
    readonly List<CodeCube> cubes = new();
    readonly Sea sea = new();
    ID3D11Buffer? columnBuffer;
    ID3D11ShaderResourceView? columnView;
    Column[] columns = Array.Empty<Column>();
    float[] speeds = Array.Empty<float>();
    Settings settings;
    object? layout;
    int maxLen = 1, bursts = Settings.Bursts;
    float cellH, halfRun; // halfRun is per unit of depth
    double time, turned, viewPhase, hue;
    // the view's place, turn and zoom; "jump" is the leftover from a settings change, eased away
    Vector4 viewNow, viewJump;

    public Scene(Gpu gpu, int w, int h, int seed, string display = "")
    {
        this.display = display;
        this.gpu = gpu; this.w = w; this.h = h; this.seed = seed;
        rng = new Random(seed);
        aspect = (float)w / h;
        frame = gpu.Constant<FrameData>();
        post = gpu.Constant<PostData>();

        settings = Settings.For(display);
        MakeTargets(settings.Detail);
        viewNow = View(settings);
        LayRain(settings);

        // spread the cubes through the cycle so their explosions take turns
        double cycle = settings.ExplodeAfter + settings.FloatTime, phase = rng.NextDouble() * Math.Min(6, settings.ExplodeAfter / 4);
        int n = (int)settings.CubeCount;
        for (int i = 0; i < n; i++)
        {
            double age = settings.Explode ? i * Math.Min(cycle / n, 25) : -i * 2;
            if (settings.Explode && age > settings.ExplodeAfter) age -= cycle;
            cubes.Add(new CodeCube(gpu, age - phase, settings.ShapeOf(i), rng));
        }
    }

    Target Make(int tw, int th)
    {
        tw = Math.Max(tw, 1); th = Math.Max(th, 1);
        var tex = gpu.Device.CreateTexture2D(new Texture2DDescription(Format.R11G11B10_Float, (uint)tw, (uint)th, 1, 1,
            BindFlags.RenderTarget | BindFlags.ShaderResource));
        return new Target(tex, gpu.Device.CreateRenderTargetView(tex), gpu.Device.CreateShaderResourceView(tex), tw, th);
    }

    /// Everything is drawn at this share of the screen's size and scaled up at the end.
    void MakeTargets(int percent)
    {
        if (detail == percent) return;
        if (detail != 0) FreeTargets();
        detail = percent;
        int tw = w * percent / 100, th = h * percent / 100;
        hdr = Make(tw, th);
        depth = gpu.Device.CreateTexture2D(new Texture2DDescription(Format.R32_Typeless, (uint)hdr.W, (uint)hdr.H, 1, 1, BindFlags.DepthStencil | BindFlags.ShaderResource));
        depthView = gpu.Device.CreateDepthStencilView(depth, new DepthStencilViewDescription(DepthStencilViewDimension.Texture2D, Format.D32_Float));
        blocks = gpu.Device.CreateShaderResourceView(depth, new ShaderResourceViewDescription(ShaderResourceViewDimension.Texture2D, Format.R32_Float, 0, 1));
        a1 = Make(tw / 4, th / 4); a2 = Make(tw / 4, th / 4);
        b1 = Make(tw / 16, th / 16); b2 = Make(tw / 16, th / 16);
    }

    void FreeTargets() { blocks.Dispose(); depthView.Dispose(); depth.Dispose(); hdr.Dispose(); a1.Dispose(); a2.Dispose(); b1.Dispose(); b2.Dispose(); }

    static float RowStep(float cell, double degrees)
    {
        double a = degrees * Math.PI / 180;
        return cell * (float)(0.88 * Math.Abs(Math.Cos(a)) + 0.6 * Math.Abs(Math.Sin(a)));
    }

    /// Fills the view with lanes of rain, wide enough for its direction and for how far the view moves.
    void LayRain(Settings s)
    {
        var key = (s.RainAngle, s.RainTurn != 0, s.RainAmount, s.RainLength, s.TextSize, s.RainBothWays, s.ViewMove, s.ViewAmount);
        if (key.Equals(layout)) return;
        layout = key;
        var fixedRng = new Random(seed); // same pattern each time, so dragging a slider does not flicker
        cellH = BaseCell * (float)s.TextSize / 100;
        maxLen = Math.Max(4, (int)(44 * s.RainLength / 100));

        float shift = 0.4f + Shift(s);
        double a = s.RainAngle * Math.PI / 180;
        float cos = (float)Math.Abs(Math.Cos(a)), sin = (float)Math.Abs(Math.Sin(a));
        bool anyAngle = s.RainTurn != 0 || s.ViewMove is ViewMove.Spin or ViewMove.Sway;
        float nearest = Layers[0].Z, wide = aspect / Fov + shift / nearest, tall = 1 / Fov + shift / nearest;
        float across = cos * wide + sin * tall;
        halfRun = sin * wide + cos * tall;
        if (anyAngle) across = halfRun = MathF.Sqrt(wide * wide + tall * tall);

        var list = new List<Column>();
        foreach (var (z, gain) in Layers)
            for (float x = -across * z; x < across * z; x += cellH * 0.95f)
            {
                // longer runs need more drops to look equally full
                double drops = 0.62 * s.RainAmount / 100 * halfRun / tall;
                int n = (int)drops + (fixedRng.NextDouble() < drops % 1 ? 1 : 0);
                for (int i = 0; i < n; i++)
                    list.Add(new Column { X = x, Z = z, Gain = gain, Way = s.RainBothWays && fixedRng.Next(2) == 0 ? -1 : 1 });
            }
        if (list.Count == 0) list.Add(new Column { Z = nearest, Way = 1 });
        columns = list.ToArray();
        speeds = new float[columns.Length];
        for (int i = 0; i < columns.Length; i++)
        {
            Respawn(i, fixedRng);
            columns[i].Head = fixedRng.NextSingle() * (Rows(i) + columns[i].Len);
        }
        columnView?.Dispose(); columnBuffer?.Dispose();
        columnBuffer = gpu.Structured<Column>(columns.Length);
        columnView = gpu.Device.CreateShaderResourceView(columnBuffer);
    }

    float Rows(int i) => 2 * halfRun * columns[i].Z / RowStep(cellH, settings.RainAngle + turned);

    void Respawn(int i, Random r)
    {
        columns[i].Head = -r.NextSingle() * 25;
        columns[i].Len = Math.Max(3, (12 + r.NextSingle() * 31) * maxLen / 44f);
        columns[i].Text = (uint)r.Next(gpu.TextLen);
        speeds[i] = 3.5f + r.NextSingle() * 7;
    }

    /// Furthest the view slides sideways, in world units.
    static float Shift(Settings s) => s.ViewMove switch
    {
        ViewMove.Still or ViewMove.Spin or ViewMove.Sway or ViewMove.Zoom => 0,
        ViewMove.Drift => (float)s.ViewAmount / 25 * 0.7f,
        _ => (float)s.ViewAmount / 25,
    };

    /// x, y = slide, z = turn in radians, w = zoom.
    Vector4 View(Settings s)
    {
        float p = (float)viewPhase, size = Shift(s), a = p * 0.4f, amount = (float)s.ViewAmount / 100;
        return s.ViewMove switch
        {
            ViewMove.Drift => new(MathF.Sin(p * 0.07f) * size, MathF.Sin(p * 0.053f) * size * 0.57f, 0, 1),
            ViewMove.Circle => new(MathF.Cos(a) * size, MathF.Sin(a) * size, 0, 1),
            ViewMove.SideToSide => new(MathF.Sin(a) * size, 0, 0, 1),
            ViewMove.UpDown => new(0, MathF.Sin(a) * size, 0, 1),
            ViewMove.FigureEight => new(MathF.Sin(a) * size, MathF.Sin(2 * a) * size * 0.6f, 0, 1),
            ViewMove.Spin => new(0, 0, p * 0.1f, 1),
            ViewMove.Sway => new(0, 0, MathF.Sin(a) * amount * 0.8f, 1),
            ViewMove.Zoom => new(0, 0, 0, 1 + (0.5f - 0.5f * MathF.Cos(a)) * amount * 2),
            _ => new(0, 0, 0, 1),
        };
    }

    public void Step(double dt)
    {
        var s = Settings.For(display);
        dt *= s.Speed / 100;
        time += dt;
        hue = (hue + s.ColourCycle * dt) % 360;
        if (s.ColourCycle == 0) hue = 0;
        turned = s.RainTurn == 0 ? 0 : (turned + s.RainTurn * dt) % 360;

        bool changed = !ReferenceEquals(s, settings);
        settings = s;
        viewPhase += dt * s.ViewSpeed / 100;
        var target = View(s);
        if (changed)
        {
            LayRain(s);
            MakeTargets(s.Detail);
            viewJump = viewNow - target;
            viewJump.Z = MathF.IEEERemainder(viewJump.Z, MathF.Tau);
        }
        viewJump *= MathF.Exp(-(float)dt * 3);
        viewNow = target + viewJump;

        for (int i = 0; i < columns.Length; i++)
        {
            columns[i].Head += speeds[i] * (float)(dt * s.RainSpeed / 100);
            if (columns[i].Head > Rows(i) + columns[i].Len) Respawn(i, rng);
        }

        int want = (int)s.CubeCount;
        while (cubes.Count > want) { cubes[^1].Dispose(); cubes.RemoveAt(cubes.Count - 1); }
        while (cubes.Count < want) cubes.Add(new CodeCube(gpu, 0, s.ShapeOf(cubes.Count), rng));
        bool burst = bursts != Settings.Bursts;
        bursts = Settings.Bursts;
        sea.Step((float)dt, s, aspect, rng);
        for (int i = 0; i < cubes.Count; i++)
            if (cubes[i].Step(dt, s, burst, i, rng, aspect, sea)) sea.Ring(cubes[i].Place, MathF.Min(2, (float)s.ExplodePower / 100));
        CodeCube.Collide(cubes, (float)dt, s);
    }

    static Vector3 Linear(int rgb) => new(
        MathF.Pow(((rgb >> 16) & 255) / 255f, 2.2f), MathF.Pow(((rgb >> 8) & 255) / 255f, 2.2f), MathF.Pow((rgb & 255) / 255f, 2.2f));

    /// Turns a colour around the colour wheel, leaving greys alone.
    static int Shifted(int rgb, double degrees)
    {
        if (degrees == 0) return rgb;
        float r = (rgb >> 16) & 255, g = (rgb >> 8) & 255, b = rgb & 255;
        float max = MathF.Max(r, MathF.Max(g, b)), min = MathF.Min(r, MathF.Min(g, b)), range = max - min;
        if (range == 0) return rgb;
        double hue = max == r ? (g - b) / range : max == g ? 2 + (b - r) / range : 4 + (r - g) / range;
        hue = ((hue + degrees / 60) % 6 + 6) % 6;
        int Channel(double n)
        {
            double k = (n + hue) % 6;
            return (int)(max - range * Math.Clamp(Math.Min(k, 4 - k), 0, 1));
        }
        return Channel(5) << 16 | Channel(3) << 8 | Channel(1);
    }

    public void Draw(ID3D11RenderTargetView output)
    {
        var s = settings;
        var c = gpu.Ctx;
        c.UpdateSubresource(columns, columnBuffer!);
        double angle = (s.RainAngle + turned) * Math.PI / 180;
        var flow = new Vector2((float)Math.Sin(angle), -(float)Math.Cos(angle));
        var data = new FrameData
        {
            Scale = new Vector2(Fov / aspect, Fov) * viewNow.W, Cam = new Vector2(viewNow.X, viewNow.Y),
            CellH = cellH, TextLen = gpu.TextLen, MaxLen = maxLen, Time = (float)(time % 600),
            Flow = flow, Lane = new Vector2(-flow.Y, flow.X), RowStep = RowStep(cellH, s.RainAngle + turned), HalfRun = halfRun,
            Tilt = s.TiltLetters ? 1 : 0, RainGain = (float)s.RainBright / 100,
            Roll = new Vector2(MathF.Cos(viewNow.Z), MathF.Sin(viewNow.Z)),
            Sea = sea.Shape, Lead = new Vector4(Linear(Shifted(s.LeadColour, hue)), 1),
        };
        for (int i = 0; i < Sea.MaxRings; i++) data.Rings[i] = sea.RingNow(i);
        var themes = Scheme.ThemesOf(s);
        for (int t = 0; t < Scheme.ThemeCount; t++)
            for (int k = 0; k < Scheme.Kinds; k++)
                data.Palette[t * Scheme.Kinds + k] = new Vector4(Linear(Shifted(themes[t % themes.Length][k], hue)), 1);
        c.UpdateSubresource(in data, frame);

        c.RSSetState(gpu.NoCull);
        c.PSSetSampler(0, gpu.Sampler);
        c.OMSetBlendState(gpu.Additive);
        Begin(hdr.Rtv, hdr.W, hdr.H);
        c.ClearRenderTargetView(hdr.Rtv, new Color4(0, 0, 0, 1));
        c.ClearDepthStencilView(depthView, DepthStencilClearFlags.Depth, 1, 0);
        c.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        c.VSSetConstantBuffer(0, frame);
        c.VSSetShaderResource(1, gpu.Text);
        c.VSSetShaderResource(2, columnView!);
        c.PSSetShaderResource(3, gpu.Atlas);
        c.PSUnsetShaderResource(5);
        c.OMSetRenderTargets((ID3D11RenderTargetView)null!, depthView);
        c.PSSetShader(null);
        c.VSSetShader(gpu.BoxVS);
        foreach (var cube in cubes) cube.DrawBox(s);
        c.IASetPrimitiveTopology(PrimitiveTopology.TriangleStrip);
        c.OMSetRenderTargets(hdr.Rtv);
        c.PSSetShaderResource(5, blocks);
        c.PSSetShader(gpu.GlyphPS);
        c.VSSetShader(gpu.RainVS);
        if (s.Rain) c.DrawInstanced(4, (uint)(columns.Length * maxLen), 0, 0);
        foreach (var cube in cubes) cube.Draw();

        c.OMSetBlendState(null);
        c.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        c.VSSetShader(gpu.FullVS);
        if (s.Glow > 0) DrawGlow();
        c.PSUnsetShaderResource(0);
        c.PSSetShaderResource(1, a1.Srv);
        c.PSSetShaderResource(2, b1.Srv);
        Pass(gpu.FinalPS, hdr, output, w, h, 0, 0);
        c.PSUnsetShaderResource(0); c.PSUnsetShaderResource(1); c.PSUnsetShaderResource(2);
    }

    void DrawGlow()
    {
        Pass(gpu.DownPS, hdr, a1.Rtv, a1.W, a1.H, 1f / hdr.W, 1f / hdr.H);
        Pass(gpu.BlurPS, a1, a2.Rtv, a1.W, a1.H, 1f / a1.W, 0);
        Pass(gpu.BlurPS, a2, a1.Rtv, a1.W, a1.H, 0, 1f / a1.H);
        Pass(gpu.DownPS, a1, b1.Rtv, b1.W, b1.H, 1f / a1.W, 1f / a1.H);
        for (int i = 0; i < 2; i++)
        {
            Pass(gpu.BlurPS, b1, b2.Rtv, b1.W, b1.H, 1f / b1.W, 0);
            Pass(gpu.BlurPS, b2, b1.Rtv, b1.W, b1.H, 0, 1f / b1.H);
        }
    }

    void Begin(ID3D11RenderTargetView rtv, int tw, int th)
    {
        gpu.Ctx.OMSetRenderTargets(rtv);
        gpu.Ctx.RSSetViewport(0, 0, tw, th);
    }

    void Pass(ID3D11PixelShader ps, Target input, ID3D11RenderTargetView output, int tw, int th, float sx, float sy)
    {
        var c = gpu.Ctx;
        c.PSUnsetShaderResource(0);
        Begin(output, tw, th);
        // undo the shader's exposure curve so the chosen background is the colour you see
        static float Undo(float v) => -MathF.Log(1 - MathF.Min(v, 0.98f)) / 1.5f;
        var back = Linear(settings.Background);
        var data = new PostData
        {
            Step = new Vector2(sx, sy), Seed = new Vector2(rng.NextSingle() * 50, rng.NextSingle() * 50),
            Back = new Vector4(Undo(back.X), Undo(back.Y), Undo(back.Z), 0),
            Bright = (float)settings.Brightness / 100, Glow = (float)settings.Glow / 100, Edges = (float)settings.Vignette / 100,
        };
        c.UpdateSubresource(in data, post);
        c.PSSetConstantBuffer(0, post);
        c.PSSetShader(ps);
        c.PSSetShaderResource(0, input.Srv);
        c.Draw(3, 0);
    }

    public void Dispose()
    {
        foreach (var cube in cubes) cube.Dispose();
        FreeTargets();
        frame.Dispose(); post.Dispose(); columnView?.Dispose(); columnBuffer?.Dispose();
    }
}
