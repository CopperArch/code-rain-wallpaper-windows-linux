using System.Numerics;

namespace CodeRain;

/// Tells when two turned cubes touch.
static class Solid
{
    /// normal points from a to b; depth is how far they are inside each other along it.
    public static bool Touch(Vector3 between, Quaternion a, Quaternion b, float halfA, float halfB, out Vector3 normal, out float depth)
    {
        normal = default; depth = float.MaxValue;
        if (between.LengthSquared() > 3 * (halfA + halfB) * (halfA + halfB)) return false; // corners cannot reach
        Span<Vector3> sides = stackalloc Vector3[6];
        for (int i = 0; i < 6; i++)
            sides[i] = Vector3.Transform((i % 3) switch { 0 => Vector3.UnitX, 1 => Vector3.UnitY, _ => Vector3.UnitZ }, i < 3 ? a : b);
        // two boxes are apart exactly when one of these 15 directions shows a gap
        for (int i = 0; i < 15; i++)
        {
            var way = i < 6 ? sides[i] : Vector3.Cross(sides[(i - 6) / 3], sides[3 + (i - 6) % 3]);
            float length = way.Length();
            if (length < 0.01f) continue; // parallel edges say nothing new
            way /= length;
            float reach = 0;
            for (int k = 0; k < 6; k++) reach += MathF.Abs(Vector3.Dot(way, sides[k])) * (k < 3 ? halfA : halfB);
            float along = Vector3.Dot(between, way), inside = reach - MathF.Abs(along);
            if (inside <= 0) return false;
            if (inside < depth) { depth = inside; normal = along < 0 ? -way : way; }
        }
        return true;
    }
}
