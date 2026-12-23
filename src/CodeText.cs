using System.Text;

namespace CodeRain;

/// Loads the real source files embedded in this program (its own code included) and colours them by syntax.
static class CodeText
{
    public readonly record struct Cell(char Ch, uint Packed, int Token);

    sealed record Source(string Comment, List<string> Lines);

    static readonly HashSet<string> Keywords = new((
        "abstract as async await bool break byte case catch chan char class const continue def default defer delete do double elif else enum except export extends " +
        "false finally float float2 float3 float4 fn for foreach from func function get go if impl import in int interface internal is lambda let long loop lock " +
        "match mut namespace new nil none not null or out override package private protected public pub range readonly record ref return sealed select self set " +
        "static string struct super switch this throw true try type uint union unsafe use using var void while with yield where and " +
        "group by order having join left on insert into values update create index limit recursive all desc interval over cbuffer").Split(' '));

    // keyword, type, function, string, number, identifier, punctuation
    static readonly uint[][] Themes =
    {
        new uint[] { 0xFF4FA3, 0x3DE8FF, 0xFFE14D, 0xFF9D4D, 0xB48CFF, 0x7DFFB0, 0x5FB8A0 },
        new uint[] { 0x4D9DFF, 0x4DFFD2, 0xF6FF7A, 0xFF8A5C, 0xC8FF6B, 0x9ADCFF, 0x6C93C7 },
        new uint[] { 0x35FF6B, 0xB6FF3D, 0x3DFFE0, 0xFFD23D, 0xFF6BD6, 0x59E88A, 0x3FA868 },
        new uint[] { 0xB26BFF, 0xFF6BB5, 0x5CD6FF, 0x9CFF6B, 0xFFB03D, 0xD9B8FF, 0x8A78C9 },
        new uint[] { 0xFF7A3D, 0xFFD54D, 0xFF5C7A, 0x6BFFB8, 0x5CC8FF, 0xFFC79A, 0xC08A5A },
    };

    static readonly List<Source> Sources = Load();

    static List<Source> Load()
    {
        var asm = typeof(CodeText).Assembly;
        var list = new List<Source>();
        foreach (var name in asm.GetManifestResourceNames().OrderBy(n => n))
        {
            string ext = Path.GetExtension(name);
            string comment = ext switch { ".py" => "#", ".sql" => "--", _ => "//" };
            if (ext is not (".cs" or ".hlsl" or ".py" or ".rs" or ".js" or ".sql" or ".go")) continue;
            using var reader = new StreamReader(asm.GetManifestResourceStream(name)!);
            var lines = reader.ReadToEnd().Split('\n').Select(l => l.Trim())
                .Where(l => l.Length > 0 && !l.StartsWith(comment)).ToList();
            list.Add(new Source(comment, lines));
        }
        return list;
    }

    /// Flows consecutive lines of one real file into `count` cells, starting at a random line.
    public static List<Cell> Take(Random rng, int count)
    {
        var src = Sources[rng.Next(Sources.Count)];
        var theme = Themes[rng.Next(Themes.Length)];
        var cells = new List<Cell>(count + 200);
        int line = rng.Next(src.Lines.Count), token = 0;
        while (cells.Count < count)
        {
            Colour(src.Lines[line], src.Comment, theme, cells, ref token);
            cells.Add(new Cell(' ', 0, token++));
            line = (line + 1) % src.Lines.Count;
        }
        cells.RemoveRange(count, cells.Count - count);
        return cells;
    }

    static void Colour(string s, string comment, uint[] theme, List<Cell> cells, ref int token)
    {
        for (int i = 0; i < s.Length;)
        {
            int start = i, kind;
            char c = s[i];
            if (string.CompareOrdinal(s, i, comment, 0, comment.Length) == 0) return;
            if (c == '"' || c == '`' || (c == '\'' && s.IndexOf('\'', i + 1) > 0))
            {
                i++;
                while (i < s.Length && s[i] != c) i += s[i] == '\\' ? 2 : 1;
                i = Math.Min(i + 1, s.Length);
                kind = 3;
            }
            else if (char.IsDigit(c))
            {
                while (i < s.Length && (char.IsLetterOrDigit(s[i]) || (s[i] == '.' && i + 1 < s.Length && char.IsDigit(s[i + 1])))) i++;
                kind = 4;
            }
            else if (char.IsLetter(c) || c == '_')
            {
                while (i < s.Length && (char.IsLetterOrDigit(s[i]) || s[i] == '_')) i++;
                string word = s[start..i];
                kind = Keywords.Contains(word.ToLowerInvariant()) ? 0
                     : i < s.Length && s[i] == '(' ? 2
                     : char.IsUpper(word[0]) ? 1 : 5;
            }
            else { i++; kind = 6; }

            uint rgb = theme[kind];
            for (int k = start; k < i; k++)
            {
                if (k > start && (k - start) % 14 == 0) token++;
                char ch = s[k] is >= ' ' and <= '~' ? s[k] : ' ';
                cells.Add(new Cell(ch, Pack(ch, rgb), token));
            }
            token++;
        }
    }

    static uint Pack(char ch, uint rgb) =>
        ch | ((rgb >> 16) & 255) << 8 | ((rgb >> 8) & 255) << 16 | (rgb & 255) << 24;
}
