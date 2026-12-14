using System.Globalization;
using System.Text;

namespace TdbIO.Internal.Export;

/// <summary>
/// Low-level IFC STEP physical file writer (ISO 10303-21).
/// Manages entity IDs, argument formatting, Unicode character escaping, and file structure.
/// </summary>
internal sealed class StepWriter
{
    private int _nextId = 1;
    private readonly List<(int Id, string Type, string Args)> _entities = new(4096);

    public int NextId() => _nextId++;

    /// <summary>Adds an entity and returns its assigned #ID.</summary>
    public int Add(string type, string args)
    {
        int id = _nextId++;
        _entities.Add((id, type, args));
        return id;
    }

    public int EntityCount => _entities.Count;

    public (int Id, string Type, string Args) EntityAt(int index) => _entities[index];

    public void ReplaceArgs(int index, string args)
    {
        var (id, type, _) = _entities[index];
        _entities[index] = (id, type, args);
    }

    /// <summary>Writes the complete IFC STEP file to a <see cref="TextWriter"/>.</summary>
    public void WriteTo(
        TextWriter w,
        string fileName,
        string schema = "IFC2X3",
        string description = "ViewDefinition [CoordinationView_V2.0]",
        string application = "TdbIO",
        string organization = "IOExtend",
        string author = "")
    {
        var now = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture);

        w.WriteLine("ISO-10303-21;");
        w.WriteLine("HEADER;");
        w.WriteLine($"FILE_DESCRIPTION(('{Escape(description)}'),'2;1');");
        w.WriteLine($"FILE_NAME('{Escape(fileName)}','{now}',('{Escape(author)}'),('{Escape(organization)}'),'{Escape(application)}','TdbIO','');");
        w.WriteLine($"FILE_SCHEMA(('{Escape(schema)}'));");
        w.WriteLine("ENDSEC;");
        w.WriteLine("DATA;");

        for (int i = 0; i < _entities.Count; i++)
        {
            var (id, type, args) = _entities[i];
            w.Write('#');
            w.Write(id);
            w.Write('=');
            w.Write(type);
            w.Write('(');
            w.Write(args);
            w.WriteLine(");");
        }

        w.WriteLine("ENDSEC;");
        w.WriteLine("END-ISO-10303-21;");
    }

    public static string Ref(int id) => $"#{id}";

    public static string Str(string? s) => s is null ? "$" : $"'{Escape(s)}'";

    public static string Enum(string v) => $".{v}.";

    public static string List(params string[] items) => $"({string.Join(",", items)})";

    public static string List(IEnumerable<string> items) => $"({string.Join(",", items)})";

    public static string Real(double v)
    {
        if (!double.IsFinite(v))
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture, $"Non-finite number {v} cannot be written to IFC."));
        }
        string text = v.ToString("0.######", CultureInfo.InvariantCulture);
        return text.Contains('.') ? text : text + ".";
    }

    public static string RealExact(double v)
    {
        if (!double.IsFinite(v))
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture, $"Non-finite number {v} cannot be written to IFC."));
        }
        string text = v.ToString("G17", CultureInfo.InvariantCulture);
        int expIdx = text.IndexOfAny(['e', 'E']);
        if (expIdx >= 0)
        {
            string mantissa = text[..expIdx];
            if (!mantissa.Contains('.'))
            {
                text = string.Concat(mantissa, ".", text.AsSpan(expIdx));
            }
        }
        else if (!text.Contains('.'))
        {
            text += ".";
        }
        return text;
    }

    /// <summary>
    /// Escapes string according to ISO 10303-21 STEP rules:
    /// - Characters from U+0080 to U+00FF and control characters encoded as \X\HH
    /// - Other characters of the Basic Multilingual Plane (e.g. Cyrillic) encoded as \X2\HHHH...\X0\
    /// - Characters beyond it (a UTF-16 surrogate pair) encoded as \X4\HHHHHHHH...\X0\, because \X2\ holds
    ///   16-bit characters only; an unpaired surrogate stays a 16-bit code
    /// - Single quotes escaped as ''
    /// - Backslashes escaped as \\
    /// </summary>
    public static string Escape(string s)
    {
        if (string.IsNullOrEmpty(s))
        {
            return string.Empty;
        }

        var sb = new StringBuilder(s.Length * 2);
        // The open \X2\ or \X4\ run, or null.
        string? run = null;

        void Open(string directive)
        {
            if (run == directive) return;
            if (run != null) sb.Append("\\X0\\");
            sb.Append(directive);
            run = directive;
        }

        void Close()
        {
            if (run == null) return;
            sb.Append("\\X0\\");
            run = null;
        }

        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (char.IsHighSurrogate(c) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1]))
            {
                Open("\\X4\\");
                sb.Append(char.ConvertToUtf32(c, s[++i]).ToString("X8", CultureInfo.InvariantCulture));
            }
            else if (c < 0x100 && (c > 0x7E || c < 0x20))
            {
                Close();
                sb.Append("\\X\\").Append(((int)c).ToString("X2", CultureInfo.InvariantCulture));
            }
            else if (c > 0x7E || c < 0x20)
            {
                Open("\\X2\\");
                sb.Append(((int)c).ToString("X4", CultureInfo.InvariantCulture));
            }
            else
            {
                Close();
                if (c == '\\') sb.Append("\\\\");
                else if (c == '\'') sb.Append("''");
                else sb.Append(c);
            }
        }

        Close();
        return sb.ToString();
    }
}
