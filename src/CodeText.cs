using System.Text;

namespace CodeRain;

/// Loads the real source files embedded in this program (its own code included) and tags them by syntax.
/// Each cell packs character, kind and theme; the shader looks the colour up, so colours can change live.
static class CodeText
{
    public readonly record struct Cell(char Ch, uint Packed, int Token);

    sealed record Source(string Kind, string Comment, List<string> Lines);

    static readonly HashSet<string> Keywords = new((
        "abstract as async await bool break byte case catch chan char class const continue def default defer delete do double elif else enum except export extends " +
        "false finally float float2 float3 float4 fn for foreach from func function get go if impl import in int interface internal is lambda let long loop lock " +
        "match mut namespace new nil none not null or out override package private protected public pub range readonly record ref return sealed select self set " +
        "static string struct super switch this throw true try type uint union unsafe use using var void while with yield where and " +
        "group by order having join left on insert into values update create index limit recursive all desc interval over cbuffer " +
        "auto template typename constexpr inline explicit operator").Split(' '));

    static readonly List<Source> Sources = Load();
    // the rain is this project: its workings written in C++, and the source of this very program
    static readonly Source[] Cpp = Sources.Where(s => s.Kind == ".cpp").ToArray(), Own = Sources.Where(s => s.Kind is ".cs" or ".hlsl").ToArray();

    static List<Source> Load()
    {
        var asm = typeof(CodeText).Assembly;
        var list = new List<Source>();
        foreach (var name in asm.GetManifestResourceNames().OrderBy(n => n))
        {
            string ext = Path.GetExtension(name);
            string comment = ext switch { ".py" => "#", ".sql" => "--", _ => "//" };
            if (ext is not (".cs" or ".hlsl" or ".cpp" or ".py" or ".rs" or ".js" or ".sql" or ".go")) continue;
            using var reader = new StreamReader(asm.GetManifestResourceStream(name)!);
            var lines = reader.ReadToEnd().Split('\n').Select(l => l.Trim())
                .Where(l => l.Length > 0 && !l.StartsWith(comment)).ToList();
            list.Add(new Source(ext, comment, lines));
        }
        return list;
    }

    /// Flows consecutive lines of one real file into `count` cells, starting at a random line.
    public static List<Cell> Take(Random rng, int count, bool rain = false)
    {
        IReadOnlyList<Source> from = !rain ? Sources : rng.Next(2) == 0 ? Cpp : Own;
        var src = from[rng.Next(from.Count)];
        int theme = rng.Next(Scheme.ThemeCount);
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

    static void Colour(string s, string comment, int theme, List<Cell> cells, ref int token)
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

            for (int k = start; k < i; k++)
            {
                if (k > start && (k - start) % 14 == 0) token++;
                char ch = s[k] is >= ' ' and <= '~' ? s[k] : ' ';
                cells.Add(new Cell(ch, (uint)(ch | kind << 8 | theme << 16), token));
            }
            token++;
        }
    }
}
