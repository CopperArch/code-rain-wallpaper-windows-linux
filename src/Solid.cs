using System.Numerics;

namespace CodeRain;

/// A solid cube, or another shape: it has weight, turns, and is knocked about by the others.
sealed class Body
{
    public Vector3 Center, Velocity, Spin; // Spin points along the axis, in radians a second
    public Quaternion Turn = Quaternion.Identity;
    public Shape Shape = Shape.Of(CubeShape.Cube);
    public float Half = 1;

    public float Weight => Half * Half * Half * Shape.Bulk;
    Vector3 World(Vector3 point) => Center + Vector3.Transform(point * Half, Turn);
    Vector3 Local(Vector3 point) => Vector3.Transform(point - Center, Quaternion.Conjugate(Turn)) / Half;
    public Vector3 SpeedAt(Vector3 arm) => Velocity + Vector3.Cross(Spin, arm);

    public void Rotate(float dt)
    {
        float rate = Spin.Length();
        if (rate > 1e-5f) Turn = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(Spin / rate, rate * dt) * Turn);
    }

    public void Push(Vector3 at, Vector3 push)
    {
        Velocity += push / Weight;
        Spin += Vector3.Cross(at - Center, push) * (1.5f / (Weight * Half * Half)); // all shapes are about as hard to turn as a cube of their weight
    }

    /// Whether two cubes touch. normal points from a to b; depth is how far they are inside each other along it.
    public static bool Touch(Body a, Body b, out Vector3 normal, out float depth)
    {
        normal = default; depth = float.MaxValue;
        float reach = a.Shape.Reach * a.Half + b.Shape.Reach * b.Half;
        if (Vector3.DistanceSquared(a.Center, b.Center) > reach * reach) return false; // corners cannot reach
        Span<Vector3> cornersA = stackalloc Vector3[a.Shape.Corners.Length], cornersB = stackalloc Vector3[b.Shape.Corners.Length];
        for (int i = 0; i < cornersA.Length; i++) cornersA[i] = a.World(a.Shape.Corners[i]);
        for (int i = 0; i < cornersB.Length; i++) cornersB[i] = b.World(b.Shape.Corners[i]);

        // two solid shapes are apart exactly when a direction one of their sides faces, or one square to an edge of both, shows a gap
        foreach (var way in a.Shape.SideWays) if (!Overlap(Vector3.Transform(way, a.Turn), cornersA, cornersB, ref normal, ref depth)) return false;
        foreach (var way in b.Shape.SideWays) if (!Overlap(Vector3.Transform(way, b.Turn), cornersA, cornersB, ref normal, ref depth)) return false;
        Span<Vector3> edgesB = stackalloc Vector3[b.Shape.EdgeWays.Length];
        for (int i = 0; i < edgesB.Length; i++) edgesB[i] = Vector3.Transform(b.Shape.EdgeWays[i], b.Turn);
        foreach (var edge in a.Shape.EdgeWays)
        {
            var edgeA = Vector3.Transform(edge, a.Turn);
            foreach (var edgeB in edgesB)
            {
                var way = Vector3.Cross(edgeA, edgeB);
                float length = way.Length();
                if (length < 0.01f) continue; // parallel edges say nothing new
                if (!Overlap(way / length, cornersA, cornersB, ref normal, ref depth)) return false;
            }
        }
        return true;
    }

    /// False if there is a gap in this direction; otherwise keeps the direction with the least overlap.
    static bool Overlap(Vector3 way, ReadOnlySpan<Vector3> a, ReadOnlySpan<Vector3> b, ref Vector3 normal, ref float depth)
    {
        var (lowA, highA) = Extent(way, a);
        var (lowB, highB) = Extent(way, b);
        float ahead = highA - lowB, behind = highB - lowA, inside = MathF.Min(ahead, behind);
        if (inside <= 0) return false;
        if (inside < depth) { depth = inside; normal = ahead <= behind ? way : -way; }
        return true;
    }

    static (float Low, float High) Extent(Vector3 way, ReadOnlySpan<Vector3> corners)
    {
        float low = float.MaxValue, high = float.MinValue;
        foreach (var corner in corners)
        {
            float along = Vector3.Dot(way, corner);
            low = MathF.Min(low, along); high = MathF.Max(high, along);
        }
        return (low, high);
    }

    /// Adds up the ends of the parts of one cube's edges that are inside the other.
    static void EdgesInside(Body from, Body other, ref Vector3 sum, ref int count)
    {
        foreach (var (a, b) in from.Shape.Edges)
        {
            Vector3 one = from.World(from.Shape.Corners[a]), two = from.World(from.Shape.Corners[b]);
            Vector3 start = other.Local(one), way = other.Local(two) - start;
            float low = 0, high = 1;
            foreach (var side in other.Shape.Sides)
            {
                float room = side.Far - Vector3.Dot(side.Out, start), run = Vector3.Dot(side.Out, way);
                if (run > 1e-6f) high = MathF.Min(high, room / run);
                else if (run < -1e-6f) low = MathF.Max(low, room / run);
                else if (room < 0) high = -1;
                if (low > high) break;
            }
            if (low > high) continue;
            sum += 2 * one + (two - one) * (low + high); count += 2;
        }
    }

    /// Knocks two touching cubes apart. Where they touch decides how the hit changes their spin.
    public static bool Hit(Body a, Body b, float mostShift)
    {
        if (!Touch(a, b, out var normal, out float depth)) return false;
        Vector3 place = default; int count = 0;
        EdgesInside(a, b, ref place, ref count);
        EdgesInside(b, a, ref place, ref count);
        place = count > 0 ? place / count : (a.Center + b.Center) / 2;
        Vector3 armA = place - a.Center, armB = place - b.Center;
        float easeA = 1 / a.Weight, easeB = 1 / b.Weight; // the bigger one is heavier, so it gives way less
        float turnA = 1.5f * easeA / (a.Half * a.Half), turnB = 1.5f * easeB / (b.Half * b.Half);

        float Ease(Vector3 way) => easeA + easeB + turnA * Vector3.Cross(armA, way).LengthSquared() + turnB * Vector3.Cross(armB, way).LengthSquared();
        void Push(Vector3 push)
        {
            a.Velocity -= push * easeA; a.Spin -= Vector3.Cross(armA, push) * turnA;
            b.Velocity += push * easeB; b.Spin += Vector3.Cross(armB, push) * turnB;
        }
        float closing = Vector3.Dot(a.SpeedAt(armA) - b.SpeedAt(armB), normal);
        if (closing > 0)
        {
            // cubes that only lean on each other do not rattle
            float push = (closing > 0.2f ? 1.95f : 1) * closing / Ease(normal);
            Push(normal * push);
            // the surfaces rub, which turns a glancing hit into spin
            var slide = a.SpeedAt(armA) - b.SpeedAt(armB);
            slide -= normal * Vector3.Dot(slide, normal);
            float pace = slide.Length();
            if (pace > 1e-4f) { slide /= pace; Push(slide * MathF.Min(pace / Ease(slide), 0.35f * push)); }
        }
        // cubes that appear inside each other slide apart instead of jumping
        var apart = normal * MathF.Min(depth, mostShift) / (easeA + easeB);
        a.Center -= apart * easeA; b.Center += apart * easeB;
        return closing > 0.2f;
    }
}
