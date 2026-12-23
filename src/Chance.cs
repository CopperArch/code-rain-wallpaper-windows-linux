namespace CodeRain;

/// A setting that can be left to chance: how to pick a value for it, and how to copy it between settings.
sealed record Chance(string Id, Action<Settings, Random> Pick, Action<Settings, Settings> Copy)
{
    public static readonly Chance[] All = Settings.LookSliders.Select(x => new Chance(x.Id,
            (s, r) => x.Set(s, x.Low + r.Next((int)Math.Round((x.High - x.Low) / x.Step) + 1) * x.Step), (from, to) => x.Set(to, x.Get(from))))
        .Concat(new Chance[]
        {
            new("Rain", (s, r) => s.Rain = r.Next(8) > 0, (from, to) => to.Rain = from.Rain),
            new("RainBothWays", (s, r) => s.RainBothWays = r.Next(3) == 0, (from, to) => to.RainBothWays = from.RainBothWays),
            new("TiltLetters", (s, r) => s.TiltLetters = r.Next(2) == 0, (from, to) => to.TiltLetters = from.TiltLetters),
            new("CubesCollide", (s, r) => s.CubesCollide = r.Next(4) > 0, (from, to) => to.CubesCollide = from.CubesCollide),
            new("Explode", (s, r) => s.Explode = r.Next(4) > 0, (from, to) => to.Explode = from.Explode),
            new("CubeMove", (s, r) => s.CubeMove = One<CubeMove>(r), (from, to) => to.CubeMove = from.CubeMove),
            new("ViewMove", (s, r) => s.ViewMove = One<ViewMove>(r), (from, to) => to.ViewMove = from.ViewMove),
            new("Scheme", (s, r) => s.Scheme = Scheme.All[r.Next(Scheme.All.Length)].Name, (from, to) => to.Scheme = from.Scheme),
            new("Custom", (s, r) => s.Custom = Enumerable.Range(0, Scheme.Kinds).Select(_ => Colour(r, 0.45, 1, 1)).ToArray(), (from, to) => to.Custom = (int[])from.Custom.Clone()),
            new("Background", (s, r) => s.Background = Colour(r, 0.6, 0, 0.16), (from, to) => to.Background = from.Background), // dark, so the code stays readable
            new("LeadColour", (s, r) => s.LeadColour = Colour(r, 0.25, 1, 1), (from, to) => to.LeadColour = from.LeadColour),
        })
        .Concat(Enumerable.Range(0, Scene.MaxCubes).Select(i => new Chance($"Cube{i + 1}Shape", (s, r) => s.SetShape(i, One<CubeShape>(r)), (from, to) => to.SetShape(i, from.ShapeOf(i)))))
        .ToArray();

    static T One<T>(Random r) where T : struct, Enum { var all = Enum.GetValues<T>(); return all[r.Next(all.Length)]; }

    static int Colour(Random r, double richness, double darkest, double lightest)
    {
        double hue = r.NextDouble() * 6, value = darkest + r.NextDouble() * (lightest - darkest);
        int Part(double n)
        {
            double k = (n + hue) % 6;
            return (int)(255 * value * (1 - richness * Math.Clamp(Math.Min(k, 4 - k), 0, 1)));
        }
        return Part(5) << 16 | Part(3) << 8 | Part(1);
    }
}
