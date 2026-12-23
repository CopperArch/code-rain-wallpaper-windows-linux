using System.Numerics;

namespace CodeRain;

/// The surface the rain runs over. Waves swell towards you, and every blast or ripple sends a ring across it.
/// Shaders.hlsl draws the same surface that is worked out here, so a cube is hit by the wave you see.
sealed class Sea
{
    public const int MaxRings = 6;
    const float Still = 28, RingSpeed = 4.2f, Lap = 62.831853f; // Lap: the waves repeat after this, so the numbers stay small

    readonly List<Vector4> rings = new(); // where it started, how old it is, how strong it was
    float strength, front, ripple, phase, wait;

    /// strength, how near the crests come, how much rings move the surface, how far the waves have run
    public Vector4 Shape => new(strength, front, ripple, phase);
    public bool Moves => strength > 0 || ripple > 0 && rings.Count > 0;

    public void Step(float dt, Settings s, float aspect, Random rng)
    {
        strength = (float)s.WaveStrength / 100;
        front = 16 - 12 * (float)s.WaveClose / 100;
        ripple = (float)s.RippleStrength / 100;
        phase = (phase + dt * (float)s.WaveSpeed / 100) % Lap;
        for (int i = rings.Count - 1; i >= 0; i--)
        {
            rings[i] += new Vector4(0, 0, dt, 0);
            if (rings[i].Z > 9) rings.RemoveAt(i);
        }
        wait += dt;
        if (s.RippleEvery == 0 || wait < s.RippleEvery) return;
        wait = 0;
        Ring(new Vector2((rng.NextSingle() - 0.5f) * 10 * aspect, (rng.NextSingle() - 0.5f) * 10), 1);
    }

    public void Ring(Vector2 at, float power)
    {
        if (rings.Count == MaxRings) rings.RemoveAt(0);
        rings.Add(new Vector4(at, 0, power));
    }

    /// For the shader: where it started, how wide it is now and how strong it still is.
    public Vector4 RingNow(int i) => i < rings.Count
        ? new(rings[i].X, rings[i].Y, rings[i].Z * RingSpeed, rings[i].W * MathF.Exp(-rings[i].Z * 0.6f)) : default;

    /// How far off the surface is behind a point.
    public float Depth(Vector2 at)
    {
        // the shader draws a crest together, so what is seen here started a little further out
        float near = float.Lerp(Still, front, Lift(at));
        return float.Lerp(Still, front, Lift(at / float.Lerp(1, near / Still, 0.35f)));
    }

    float Lift(Vector2 at)
    {
        float swell = 0.5f + 0.34f * MathF.Sin(Vector2.Dot(at, new(0.30f, 0.13f)) - phase * 0.9f)
            + 0.09f * MathF.Sin(Vector2.Dot(at, new(-0.17f, 0.26f)) - phase * 0.6f + 1.7f)
            + 0.07f * MathF.Sin(Vector2.Dot(at, new(0.08f, -0.41f)) - phase * 1.1f + 4);
        float lift = MathF.Tanh(2 * strength * swell * swell * swell);
        for (int i = 0; i < rings.Count; i++)
        {
            var ring = RingNow(i);
            float off = Vector2.Distance(at, new(ring.X, ring.Y)) - ring.Z;
            lift += ripple * ring.W * 0.45f * MathF.Exp(-off * off / 2.5f) * MathF.Cos(off * 1.2f);
        }
        return Math.Clamp(lift, -0.15f, 1);
    }
}
