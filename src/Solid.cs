using System.Numerics;

namespace CodeRain;

/// A solid cube: it has weight, turns, and is knocked about by the others.
sealed class Body
{
    public Vector3 Center, Velocity, Spin; // Spin points along the axis, in radians a second
    public Quaternion Turn = Quaternion.Identity;
    public float Half = 1;

    public float Weight => Half * Half * Half;
    Vector3 Local(Vector3 point) => Vector3.Transform(point - Center, Quaternion.Conjugate(Turn));
    public Vector3 SpeedAt(Vector3 arm) => Velocity + Vector3.Cross(Spin, arm);

    public void Rotate(float dt)
    {
        float rate = Spin.Length();
        if (rate > 1e-5f) Turn = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(Spin / rate, rate * dt) * Turn);
    }

    public void Push(Vector3 at, Vector3 push)
    {
        Velocity += push / Weight;
        Spin += Vector3.Cross(at - Center, push) * (1.5f / (Weight * Half * Half));
    }

    /// Whether two cubes touch. normal points from a to b; depth is how far they are inside each other along it.
    public static bool Touch(Body a, Body b, out Vector3 normal, out float depth)
    {
        normal = default; depth = float.MaxValue;
        var between = b.Center - a.Center;
        if (between.LengthSquared() > 3 * (a.Half + b.Half) * (a.Half + b.Half)) return false; // corners cannot reach
        Span<Vector3> sides = stackalloc Vector3[6];
        for (int i = 0; i < 6; i++)
            sides[i] = Vector3.Transform((i % 3) switch { 0 => Vector3.UnitX, 1 => Vector3.UnitY, _ => Vector3.UnitZ }, i < 3 ? a.Turn : b.Turn);
        // two boxes are apart exactly when one of these 15 directions shows a gap
        for (int i = 0; i < 15; i++)
        {
            var way = i < 6 ? sides[i] : Vector3.Cross(sides[(i - 6) / 3], sides[3 + (i - 6) % 3]);
            float length = way.Length();
            if (length < 0.01f) continue; // parallel edges say nothing new
            way /= length;
            float reach = 0;
            for (int k = 0; k < 6; k++) reach += MathF.Abs(Vector3.Dot(way, sides[k])) * (k < 3 ? a.Half : b.Half);
            float along = Vector3.Dot(between, way), inside = reach - MathF.Abs(along);
            if (inside <= 0) return false;
            if (inside < depth) { depth = inside; normal = along < 0 ? -way : way; }
        }
        return true;
    }

    /// Adds up the ends of the parts of one cube's edges that are inside the other.
    static void EdgesInside(Body from, Body other, ref Vector3 sum, ref int count)
    {
        for (int edge = 0; edge < 12; edge++)
        {
            int along = edge / 4;
            float p = (edge & 1) * 2 - 1, q = (edge & 2) - 1;
            Vector3 one = default;
            one[along] = -1; one[(along + 1) % 3] = p; one[(along + 2) % 3] = q;
            var two = one; two[along] = 1;
            one = from.Center + Vector3.Transform(one * from.Half, from.Turn);
            two = from.Center + Vector3.Transform(two * from.Half, from.Turn);
            Vector3 start = other.Local(one), way = other.Local(two) - start;
            float low = 0, high = 1;
            for (int i = 0; i < 3 && low <= high; i++)
            {
                if (MathF.Abs(way[i]) < 1e-6f) { if (MathF.Abs(start[i]) > other.Half) high = -1; continue; }
                float s = (-other.Half - start[i]) / way[i], e = (other.Half - start[i]) / way[i];
                low = MathF.Max(low, MathF.Min(s, e)); high = MathF.Min(high, MathF.Max(s, e));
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
