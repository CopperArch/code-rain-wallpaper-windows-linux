using System.Numerics;

namespace CodeRain;

enum CubeShape { Cube, Oblong, Cone, Hexagon, Cylinder, Pyramid }

/// What a cube looks like and how it bumps into things. Every shape is a ring of corners joined to another ring, or to a point, above it.
/// Sizes are measured in half cubes, from the centre of the weight.
sealed class Shape
{
    public const int Rows = 18, Cols = 32; // of code on one side of a cube
    public const float GlyphW = 2f / Cols, GlyphH = 2f / Rows;
    /// Where the triangles start in Texels; before that is which way each side's text runs and which way it stands.
    public const int Mesh = 64;

    /// A flat side: everything inside is at most Far along Out.
    public readonly record struct Side(Vector3 Out, float Far, Vector3 Right, Vector3 Up, int[] Corners);
    public readonly record struct Cell(Vector3 At, int Side);

    public readonly Vector3[] Corners;
    public readonly Side[] Sides;
    public readonly (int From, int To)[] Edges;
    public readonly Vector3[] SideWays, EdgeWays; // the different directions sides face and edges run in
    public readonly float Reach, Bulk;            // distance to the furthest corner, and weight compared with a cube
    public readonly Cell[][][] Text;              // blocks of code, each made of lines
    public readonly Vector4[] Texels;             // for the shaders

    static readonly Shape[] all =
    {
        new(4, 1.41422f, 1.41422f, -1, 1), new(4, 1.0225f, 1.0225f, -0.723f, 0.723f, 1.946f), new(16, 1.2f, 0, -0.575f, 1.725f),
        new(6, 1.2f, 1.2f, -0.95f, 0.95f), new(16, 0.962f, 0.962f, -1.1f, 1.1f), new(4, 1.556f, 0, -0.525f, 1.575f),
    };
    public static readonly int MostCells = all.Max(s => s.Text.Sum(b => b.Sum(l => l.Length)));
    public static Shape Of(CubeShape kind) => all[(int)kind];

    Shape(int n, float bottom, float top, float low, float high, float stretch = 1)
    {
        IEnumerable<Vector3> Ring(float radius, float y) => Enumerable.Range(0, n).Select(k =>
        {
            var (sin, cos) = MathF.SinCos(MathF.Tau * (k + 0.5f) / n);
            return new Vector3(sin * radius * stretch, y, cos * radius);
        });
        bool pointed = top == 0;
        Corners = Ring(bottom, low).Concat(pointed ? new[] { new Vector3(0, high, 0) } : Ring(top, high)).ToArray();
        var ring = Enumerable.Range(0, n).ToArray();
        int Next(int k) => (k + 1) % n;
        Sides = ring.Select(k => pointed ? new[] { k, Next(k), n } : new[] { k, Next(k), n + Next(k), n + k })
            .Append(ring).Concat(pointed ? Array.Empty<int[]>() : new[] { ring.Select(k => n + k).ToArray() }).Select(Flat).ToArray();
        Edges = ring.SelectMany(k => pointed ? new[] { (k, Next(k)), (k, n) } : new[] { (k, Next(k)), (k, n + k), (n + k, n + Next(k)) }).ToArray();
        SideWays = Different(Sides.Select(s => s.Out));
        EdgeWays = Different(Edges.Select(e => Vector3.Normalize(Corners[e.To] - Corners[e.From])));
        Reach = Corners.Max(c => c.Length());
        Bulk = n * MathF.Sin(MathF.Tau / n) * stretch * (high - low) * (bottom * bottom + bottom * top + top * top) / 48;

        var rows = Sides.Select(Lines).ToArray();
        // on a round shape the lines run right round it; otherwise each side has its own text
        bool round = n > 8;
        Text = (round ? new[] { Enumerable.Range(0, rows[0].Length).Select(r => ring.Reverse().SelectMany(k => rows[k][r]).ToArray()).ToArray() } : rows[..n]).Concat(rows[n..]).ToArray();
        var texels = new List<Vector4>();
        foreach (var s in Sides) { texels.Add(new(s.Right, 0)); texels.Add(new(s.Up, 0)); }
        while (texels.Count < Mesh) texels.Add(default);
        foreach (var s in Sides)
            for (int i = 2; i < s.Corners.Length; i++)
                foreach (int c in new[] { 0, i - 1, i }) texels.Add(new(Corners[s.Corners[c]], 0));
        Texels = texels.ToArray();
    }

    Side Flat(int[] corners)
    {
        var a = Corners[corners[0]];
        var way = Vector3.Normalize(Vector3.Cross(Corners[corners[1]] - a, Corners[corners[2]] - a));
        if (Vector3.Dot(way, a) < 0) way = -way;
        var up = MathF.Abs(way.Y) > 0.9f ? new Vector3(0, 0, MathF.Sign(way.Y)) : Vector3.Normalize(Vector3.UnitY - way * way.Y);
        return new(way, Vector3.Dot(way, a), Vector3.Cross(way, up), up, corners);
    }

    static Vector3[] Different(IEnumerable<Vector3> ways)
    {
        var list = new List<Vector3>();
        foreach (var way in ways) if (list.All(w => MathF.Abs(Vector3.Dot(w, way)) < 0.9999f)) list.Add(way);
        return list.ToArray();
    }

    /// Places for as many letters as fit on a side, line by line.
    Cell[][] Lines(Side side, int number)
    {
        var flat = side.Corners.Select(c => new Vector2(Vector3.Dot(Corners[c], side.Right), Vector3.Dot(Corners[c], side.Up))).ToArray();
        float high = flat.Max(p => p.Y), tall = high - flat.Min(p => p.Y);
        int count = (int)(tall / GlyphH + 0.01f);
        (float Left, float Right) Span(float y)
        {
            float left = float.MaxValue, right = float.MinValue;
            for (int i = 0; i < flat.Length; i++)
            {
                Vector2 a = flat[i], b = flat[(i + 1) % flat.Length];
                if (MathF.Abs(a.Y - b.Y) < 1e-4f || y < MathF.Min(a.Y, b.Y) - 1e-4f || y > MathF.Max(a.Y, b.Y) + 1e-4f) continue;
                float x = a.X + (b.X - a.X) * (y - a.Y) / (b.Y - a.Y);
                left = MathF.Min(left, x); right = MathF.Max(right, x);
            }
            return (left, right);
        }
        return Enumerable.Range(0, count).Select(row =>
        {
            float y = high - (tall - count * GlyphH) / 2 - (row + 0.5f) * GlyphH;
            var (above, below) = (Span(y + GlyphH / 2), Span(y - GlyphH / 2));
            float left = MathF.Max(above.Left, below.Left), right = MathF.Min(above.Right, below.Right);
            int fit = Math.Max(0, (int)((right - left) / GlyphW + 0.01f));
            return Enumerable.Range(0, fit).Select(i => new Cell(side.Out * side.Far + side.Up * y + side.Right * ((left + right) / 2 + (i + 0.5f - fit / 2f) * GlyphW), number)).ToArray();
        }).ToArray();
    }
}
