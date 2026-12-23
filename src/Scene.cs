using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Numerics;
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
struct Column { public float X, Z, Head, Len; public uint Text; public float Gain; public Vector2 Pad; }

[StructLayout(LayoutKind.Sequential)]
struct FrameData { public Vector2 Scale, Cam; public float CellH, TextLen, MaxLen, Time; public Vector4 Wave0, Wave1, Wave2; }

[StructLayout(LayoutKind.Sequential)]
struct CubeData { public Vector3 Center; public float Age; public Vector3 Axis; public float Omega; public float ExplodeAt, LifeEnd, GlyphW, GlyphH; }

/// Device, shaders and the glyph atlas shared by every screen.
sealed class Gpu : IDisposable
{
    public readonly ID3D11Device Device;
    public readonly ID3D11DeviceContext Ctx;
    public readonly ID3D11VertexShader RainVS, CubeVS, FlashVS, FullVS;
    public readonly ID3D11PixelShader GlyphPS, DownPS, BlurPS, FinalPS;
    public readonly ID3D11ShaderResourceView Atlas, Text;
    public readonly ID3D11SamplerState Sampler;
    public readonly ID3D11BlendState Additive;
    public readonly ID3D11RasterizerState NoCull;
    public readonly int TextLen;

    public Gpu()
    {
        D3D11.D3D11CreateDevice(null, DriverType.Hardware, DeviceCreationFlags.BgraSupport,
            new[] { FeatureLevel.Level_11_0 }, out ID3D11Device? device, out ID3D11DeviceContext? ctx).CheckError();
        Device = device!; Ctx = ctx!;

        using var reader = new StreamReader(typeof(Gpu).Assembly.GetManifestResourceStream("Shaders.hlsl")!);
        string hlsl = reader.ReadToEnd();
        byte[] Build(string entry, string profile) => Compiler.Compile(hlsl, entry, "Shaders.hlsl", profile).ToArray();
        RainVS = Device.CreateVertexShader(Build("VSRain", "vs_5_0"));
        CubeVS = Device.CreateVertexShader(Build("VSCube", "vs_5_0"));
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
            text.AddRange(CodeText.Take(rng, 180).Where(c => c.Ch != ' ').Select(c => c.Packed));
        TextLen = text.Count;
        using var buffer = Structured<uint>(TextLen);
        Ctx.UpdateSubresource(text.ToArray(), buffer);
        Text = Device.CreateShaderResourceView(buffer);
    }

    public ID3D11Buffer Structured<T>(int count) where T : unmanaged => Device.CreateBuffer(new BufferDescription(
        (uint)(count * Marshal.SizeOf<T>()), BindFlags.ShaderResource, ResourceUsage.Default, CpuAccessFlags.None,
        ResourceOptionFlags.BufferStructured, (uint)Marshal.SizeOf<T>()));

    public ID3D11Buffer Constant<T>() where T : unmanaged =>
        Device.CreateBuffer(new BufferDescription((uint)Marshal.SizeOf<T>(), BindFlags.ConstantBuffer));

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

/// One code cube: assembles, turns, explodes, drifts away, then is reborn with new code.
sealed class CodeCube : IDisposable
{
    public const float ExplodeAt = 24, LifeEnd = 62;
    const int Rows = 18, Cols = 32;
    const float Half = 2.15f, GlyphH = 2 * Half / Rows, GlyphW = 2 * Half / Cols;
    static readonly Vector3[] R = { new(1, 0, 0), new(-1, 0, 0), new(0, 0, 1), new(0, 0, -1), new(1, 0, 0), new(1, 0, 0) };
    static readonly Vector3[] U = { new(0, 1, 0), new(0, 1, 0), new(0, 1, 0), new(0, 1, 0), new(0, 0, 1), new(0, 0, -1) };

    readonly Gpu gpu;
    readonly int slot;
    readonly ID3D11Buffer buffer, constants;
    readonly ID3D11ShaderResourceView view;
    double age;
    int count;
    Vector3 center, axis;
    float omega;

    public CodeCube(Gpu gpu, int slot, double startAge, Random rng, float aspect)
    {
        this.gpu = gpu; this.slot = slot; age = startAge;
        buffer = gpu.Structured<Glyph>(6 * Rows * Cols);
        view = gpu.Device.CreateShaderResourceView(buffer);
        constants = gpu.Constant<CubeData>();
        Reset(rng, aspect);
    }

    void Reset(Random rng, float aspect)
    {
        float Rand(float a, float b) => a + (b - a) * rng.NextSingle();
        center = new Vector3((slot - 1) * 2.35f * aspect + Rand(-0.7f, 0.7f), Rand(-1.3f, 1.3f), Rand(15, 18.5f));
        axis = Vector3.Normalize(new Vector3(Rand(-0.6f, 0.6f), rng.Next(2) == 0 ? 1 : -1, Rand(-0.35f, 0.35f)));
        omega = Rand(0.2f, 0.32f);

        var list = new List<Glyph>(6 * Rows * Cols);
        for (int face = 0; face < 6; face++)
        {
            Vector3 n = Vector3.Cross(U[face], R[face]);
            var cells = CodeText.Take(rng, Rows * Cols);
            for (int row = 0; row < Rows; row++)
                for (int col = 0; col < Cols;)
                {
                    // each word is one rigid fragment, so it stays readable as it floats away
                    int end = col, token = cells[row * Cols + col].Token;
                    while (end < Cols && cells[row * Cols + end].Token == token) end++;
                    Vector3 At(float c) => n * Half + R[face] * ((c + 0.5f) * GlyphW - Half) + U[face] * (Half - (row + 0.5f) * GlyphH);
                    var tok = At((col + end - 1) / 2f);
                    var rnd = new Vector4(rng.NextSingle(), rng.NextSingle(), rng.NextSingle(), rng.NextSingle());
                    for (; col < end; col++)
                    {
                        var cell = cells[row * Cols + col];
                        if (cell.Ch != ' ') list.Add(new Glyph { Pos = At(col), Code = cell.Packed, Tok = tok, Face = (uint)face, Rnd = rnd });
                    }
                }
        }
        count = list.Count;
        while (list.Count < 6 * Rows * Cols) list.Add(default);
        gpu.Ctx.UpdateSubresource(list.ToArray(), buffer);
    }

    public void Step(double dt, Random rng, float aspect)
    {
        age += dt;
        if (age > LifeEnd) { age = 0; Reset(rng, aspect); }
    }

    /// Expanding ring that brightens the rain: xy = place, z = radius, w = strength.
    public Vector4 Wave()
    {
        float t = (float)age - ExplodeAt;
        return t < 0 ? default : new Vector4(center.X / center.Z * 14, center.Y / center.Z * 14, t * 3.5f, MathF.Exp(-t * 0.6f));
    }

    public void Draw()
    {
        if (age < 0) return;
        var data = new CubeData { Center = center, Age = (float)age, Axis = axis, Omega = omega, ExplodeAt = ExplodeAt, LifeEnd = LifeEnd, GlyphW = GlyphW, GlyphH = GlyphH };
        gpu.Ctx.UpdateSubresource(in data, constants);
        gpu.Ctx.VSSetConstantBuffer(1, constants);
        gpu.Ctx.VSSetShaderResource(0, view);
        gpu.Ctx.VSSetShader(gpu.FlashVS);
        gpu.Ctx.DrawInstanced(4, 1, 0, 0);
        gpu.Ctx.VSSetShader(gpu.CubeVS);
        gpu.Ctx.DrawInstanced(4, (uint)count, 0, 0);
    }

    public void Dispose() { view.Dispose(); buffer.Dispose(); constants.Dispose(); }
}

/// The whole picture for one screen, drawn into any render target.
sealed class Scene : IDisposable
{
    const float CellH = 0.36f, Fov = 2.4142f; // 1 / tan(45 / 2)
    const int MaxLen = 44;

    sealed record Target(ID3D11Texture2D Tex, ID3D11RenderTargetView Rtv, ID3D11ShaderResourceView Srv, int W, int H) : IDisposable
    {
        public void Dispose() { Rtv.Dispose(); Srv.Dispose(); Tex.Dispose(); }
    }

    readonly Gpu gpu;
    readonly Random rng;
    readonly int w, h;
    readonly float aspect;
    readonly Target hdr, a1, a2, b1, b2;
    readonly ID3D11Buffer frame, post, columnBuffer;
    readonly ID3D11ShaderResourceView columnView;
    readonly Column[] columns;
    readonly float[] speeds;
    readonly CodeCube[] cubes;
    double time;

    public Scene(Gpu gpu, int w, int h, int seed)
    {
        this.gpu = gpu; this.w = w; this.h = h;
        rng = new Random(seed);
        aspect = (float)w / h;
        hdr = Make(w, h);
        a1 = Make(w / 4, h / 4); a2 = Make(w / 4, h / 4);
        b1 = Make(w / 16, h / 16); b2 = Make(w / 16, h / 16);
        frame = gpu.Constant<FrameData>();
        post = gpu.Constant<Vector4>();

        var list = new List<Column>();
        foreach (var (z, gain) in new[] { (17f, 0.75f), (23f, 0.5f), (31f, 0.32f) })
        {
            float half = z / Fov * aspect + 1, step = CellH * 0.95f;
            for (float x = -half; x < half; x += step)
                if (rng.NextSingle() < 0.62f)
                    list.Add(new Column { X = x, Z = z, Gain = gain });
        }
        columns = list.ToArray();
        speeds = new float[columns.Length];
        for (int i = 0; i < columns.Length; i++) { Respawn(i); columns[i].Head = rng.NextSingle() * 90 - 20; }
        columnBuffer = gpu.Structured<Column>(columns.Length);
        columnView = gpu.Device.CreateShaderResourceView(columnBuffer);

        double phase = rng.NextDouble() * 6;
        cubes = new CodeCube[3];
        for (int i = 0; i < 3; i++)
            cubes[i] = new CodeCube(gpu, i, new[] { 0.0, -21, 21 }[i] - phase, rng, aspect);
    }

    Target Make(int tw, int th)
    {
        tw = Math.Max(tw, 1); th = Math.Max(th, 1);
        var tex = gpu.Device.CreateTexture2D(new Texture2DDescription(Format.R11G11B10_Float, (uint)tw, (uint)th, 1, 1,
            BindFlags.RenderTarget | BindFlags.ShaderResource));
        return new Target(tex, gpu.Device.CreateRenderTargetView(tex), gpu.Device.CreateShaderResourceView(tex), tw, th);
    }

    void Respawn(int i)
    {
        columns[i].Head = -rng.NextSingle() * 25;
        columns[i].Len = 12 + rng.NextSingle() * (MaxLen - 13);
        columns[i].Text = (uint)rng.Next(gpu.TextLen);
        speeds[i] = 3.5f + rng.NextSingle() * 7;
    }

    public void Step(double dt)
    {
        time += dt;
        for (int i = 0; i < columns.Length; i++)
        {
            columns[i].Head += speeds[i] * (float)dt;
            float rows = 2 * (columns[i].Z / Fov + 1) / (CellH * 0.88f);
            if (columns[i].Head > rows + columns[i].Len) Respawn(i);
        }
        foreach (var cube in cubes) cube.Step(dt, rng, aspect);
    }

    public void Draw(ID3D11RenderTargetView output)
    {
        var c = gpu.Ctx;
        c.UpdateSubresource(columns, columnBuffer);
        var data = new FrameData
        {
            Scale = new Vector2(Fov / aspect, Fov),
            Cam = new Vector2((float)Math.Sin(time * 0.07) * 0.7f, (float)Math.Sin(time * 0.053) * 0.4f),
            CellH = CellH, TextLen = gpu.TextLen, MaxLen = MaxLen, Time = (float)(time % 600),
            Wave0 = cubes[0].Wave(), Wave1 = cubes[1].Wave(), Wave2 = cubes[2].Wave(),
        };
        c.UpdateSubresource(in data, frame);

        c.RSSetState(gpu.NoCull);
        c.PSSetSampler(0, gpu.Sampler);
        c.OMSetBlendState(gpu.Additive);
        Begin(hdr.Rtv, w, h);
        c.ClearRenderTargetView(hdr.Rtv, new Color4(0, 0, 0, 1));
        c.IASetPrimitiveTopology(PrimitiveTopology.TriangleStrip);
        c.VSSetConstantBuffer(0, frame);
        c.VSSetShaderResource(1, gpu.Text);
        c.VSSetShaderResource(2, columnView);
        c.PSSetShaderResource(3, gpu.Atlas);
        c.PSSetShader(gpu.GlyphPS);
        c.VSSetShader(gpu.RainVS);
        c.DrawInstanced(4, (uint)(columns.Length * MaxLen), 0, 0);
        foreach (var cube in cubes) cube.Draw();

        c.OMSetBlendState(null);
        c.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        c.VSSetShader(gpu.FullVS);
        Pass(gpu.DownPS, hdr, a1.Rtv, a1.W, a1.H, 1f / w, 1f / h);
        Pass(gpu.BlurPS, a1, a2.Rtv, a1.W, a1.H, 1f / a1.W, 0);
        Pass(gpu.BlurPS, a2, a1.Rtv, a1.W, a1.H, 0, 1f / a1.H);
        Pass(gpu.DownPS, a1, b1.Rtv, b1.W, b1.H, 1f / a1.W, 1f / a1.H);
        for (int i = 0; i < 2; i++)
        {
            Pass(gpu.BlurPS, b1, b2.Rtv, b1.W, b1.H, 1f / b1.W, 0);
            Pass(gpu.BlurPS, b2, b1.Rtv, b1.W, b1.H, 0, 1f / b1.H);
        }
        c.PSUnsetShaderResource(0);
        c.PSSetShaderResource(1, a1.Srv);
        c.PSSetShaderResource(2, b1.Srv);
        Pass(gpu.FinalPS, hdr, output, w, h, 0, 0);
        c.PSUnsetShaderResource(0); c.PSUnsetShaderResource(1); c.PSUnsetShaderResource(2);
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
        var data = new Vector4(sx, sy, rng.NextSingle() * 50, rng.NextSingle() * 50);
        c.UpdateSubresource(in data, post);
        c.PSSetConstantBuffer(0, post);
        c.PSSetShader(ps);
        c.PSSetShaderResource(0, input.Srv);
        c.Draw(3, 0);
    }

    public void Dispose()
    {
        foreach (var cube in cubes) cube.Dispose();
        hdr.Dispose(); a1.Dispose(); a2.Dispose(); b1.Dispose(); b2.Dispose();
        frame.Dispose(); post.Dispose(); columnView.Dispose(); columnBuffer.Dispose();
    }
}
