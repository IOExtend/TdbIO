using System.Globalization;
using System.Text;

namespace TdbIO.Internal;

/// <summary>Reads a DSTV NC file: ASCII lines ended by CR LF, an <c>ST</c> header block of fixed layout, then blocks that
/// each start with a two-character code line, ending with an empty <c>EN</c> block.</summary>
internal static class Nc1Reader
{
    public const int MaxLineLength = 4096;

    // Lines 1 to 26: the code ST, the comment, 20 fields and 4 piece text fields. Line 27 is the next block code.
    private const int StLines = 26;
    private const int FieldCount = 20;
    private const int TextFields = 8;

    private readonly record struct Line(string Text, long Offset, int Number);
    private readonly record struct StHeader(string Comment, string[] Fields, decimal[] Numbers,
        decimal? SecondaryLength, string[] PieceText, string[] RawLines);

    public static Nc1Document Read(ReadOnlySpan<byte> data, List<string> warnings)
    {
        if (data.Length > TdbFile.TextMaxLength)
            throw FormatError.At("DSTV file is larger than the 16 MiB limit", TdbFile.TextMaxLength);
        if (!FirstLineIsSt(data)) throw FormatError.At("not a DSTV file: line 1 is not ST", 0, 1);

        var reader = new LineReader(data);
        reader.ReadLine("DSTV file ends inside the ST block", data.Length);

        var header = ReadStBlock(ref reader, data.Length);
        var blocks = new List<Nc1Block>
        {
            new("ST", 1, 0, header.RawLines, []),
        };

        Line head = reader.ReadLine("DSTV file ends inside the ST block", data.Length);
        if (!IsCode(head.Text))
            throw Error("the ST block is not followed by a block code", head);

        var planes = new Nc1PlaneDefinition?[10];
        while (head.Text is not null)
        {
            if (head.Text == "ST")
                throw Error("an ST block may only start the file", head);

            string code = head.Text;
            int planeNumber = char.IsAsciiDigit(code[1]) ? code[1] - '0' : -1;
            bool definesPlane = planeNumber >= 0 && code[0] == 'E';
            bool isExteriorContour = code == "AK" || (planeNumber >= 0 && code[0] == 'A');
            bool isHole = code == "BO" || (planeNumber >= 0 && code[0] == 'B');
            Nc1PlaneDefinition? plane = null;
            if (planeNumber >= 0 && !definesPlane)
                plane = planes[planeNumber] ?? throw Error($"block {code} references undefined plane E{planeNumber}", head);

            var raw = new List<string>();
            var lines = new List<Nc1Line>();
            Line nextHead = default;

            while (reader.TryReadLine(out Line line))
            {
                if (IsCode(line.Text))
                {
                    nextHead = line;
                    break;
                }

                if (code == "EN")
                    throw Error("data after the EN block", line);
                if (isExteriorContour)
                    lines.Add(ParseContourLine(line, code, lines.Count == 0 ? null : lines[0].Label));
                else if (isHole)
                    lines.Add(ParseHoleLine(line, code));
                else if (definesPlane)
                    lines.Add(ParsePlaneLine(line, code, lines.Count));
                raw.Add(line.Text);
            }

            if (code == "EN" && nextHead.Text is not null)
                throw Error("data after the EN block", nextHead);
            if (isExteriorContour)
            {
                if (lines.Count == 0) throw Error($"{code} block has no lines", head);
                if (!IsClosed(lines))
                    warnings.Add($"{code} block at line {head.Number}: the last point differs from the first, the contour is open");
            }
            if (definesPlane)
            {
                if (lines.Count != 3) throw Error($"{code} block must have three coordinate rows", head);
                plane = new Nc1PlaneDefinition(planeNumber, ReadPlanePoint(lines[0]), ReadPlanePoint(lines[1]), ReadPlanePoint(lines[2]));
                planes[planeNumber] = plane;
            }
            blocks.Add(new(code, head.Number, head.Offset, raw.ToArray(), lines.ToArray(), plane));
            head = nextHead;
        }

        if (blocks[^1].Code != "EN")
            throw FormatError.At("DSTV file is cut: the last block is not EN", data.Length, reader.LineNumber + 1);

        int? quantity = int.TryParse(header.Fields[5], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int q) ? q : null;
        return new Nc1Document(header.Comment, header.Fields, quantity, header.Numbers, header.SecondaryLength,
            Array.AsReadOnly(header.PieceText), blocks, warnings);
    }

    private static bool FirstLineIsSt(ReadOnlySpan<byte> data)
    {
        int end = data.IndexOfAny((byte)'\r', (byte)'\n');
        return (end < 0 ? data : data[..end]).SequenceEqual("ST"u8);
    }

    private ref struct LineReader
    {
        private readonly ReadOnlySpan<byte> _data;
        private int _position;
        private int _lineNumber;

        public LineReader(ReadOnlySpan<byte> data)
        {
            _data = data;
            _position = 0;
            _lineNumber = 0;
        }

        public int LineNumber => _lineNumber;

        public bool TryReadLine(out Line line)
        {
            if (_position >= _data.Length)
            {
                line = default;
                return false;
            }

            int start = _position;
            int number = ++_lineNumber;

            for (int i = start; i < _data.Length; i++)
            {
                byte b = _data[i];
                if (b == '\r')
                {
                    if (i + 1 >= _data.Length || _data[i + 1] != '\n')
                        throw FormatError.At("CR not followed by LF", i, number);
                    line = new Line(Encoding.ASCII.GetString(_data[start..i]), start, number);
                    _position = i + 2;
                    return true;
                }
                if (b == '\n') throw FormatError.At("LF without CR", i, number);
                if (b >= 0x80) throw FormatError.At($"byte 0x{b:X2} is not ASCII", i, number);
                if (b < 0x20 || b == 0x7F) throw FormatError.At($"control byte 0x{b:X2}", i, number);
                if (i - start >= MaxLineLength)
                    throw FormatError.At("line is longer than the 4096 character limit", start, number);
            }

            throw FormatError.At("DSTV file is cut: the last line does not end with CR LF", start, number);
        }

        public Line ReadLine(string eofMessage, long eofOffset)
        {
            if (!TryReadLine(out Line line))
                throw FormatError.At(eofMessage, eofOffset, _lineNumber + 1);
            return line;
        }
    }

    private static StHeader ReadStBlock(ref LineReader reader, long length)
    {
        var rawLines = new string[StLines - 1];

        Line second = reader.ReadLine("DSTV file ends inside the ST block", length);
        if (!second.Text.StartsWith("** ", StringComparison.Ordinal)) throw Error("line 2 does not start with '** '", second);
        rawLines[0] = second.Text;

        var fields = new string[FieldCount];
        var numericFields = new decimal[FieldCount - TextFields];
        decimal? secondaryLength = null;
        for (int n = 1; n <= FieldCount; n++)
        {
            Line line = reader.ReadLine("DSTV file ends inside the ST block", length);
            rawLines[n] = line.Text;
            if (line.Text.Length == 0) throw Error($"ST field {n} is empty", line);
            if (n <= TextFields)
            {
                if (!line.Text.StartsWith("  ", StringComparison.Ordinal)) throw Error($"ST field {n} does not start with two spaces", line);
                fields[n - 1] = line.Text[2..];
            }
            else
            {
                string value = line.Text.Trim(' ');
                fields[n - 1] = value;
                if (n == TextFields + 1)
                {
                    var lengths = Tokens(line);
                    if (lengths.Length is < 1 or > 2 || !lengths.All(static token => IsDecimal(token)))
                        throw Error($"ST field {n} must hold one or two lengths", line);
                    numericFields[0] = ParseDecimal(lengths[0], line);
                    if (lengths.Length == 2) secondaryLength = ParseDecimal(lengths[1], line);
                }
                else
                {
                    if (!IsDecimal(value)) throw Error($"ST field {n} is not a number", line);
                    numericFields[n - TextFields - 1] = ParseDecimal(value, line);
                }
            }
        }
        var pieceText = new string[StLines - FieldCount - 2];
        for (int i = FieldCount + 1; i < StLines - 1; i++)
        {
            Line line = reader.ReadLine("DSTV file ends inside the ST block", length);
            rawLines[i] = line.Text;
            if (line.Text.Length != 0 && !line.Text.StartsWith("  ", StringComparison.Ordinal))
                throw Error("ST piece text does not start with two spaces", line);
            pieceText[i - FieldCount - 1] = line.Text.Length == 0 ? string.Empty : line.Text[2..];
        }
        return new StHeader(second.Text[3..], fields, numericFields, secondaryLength, pieceText, rawLines);
    }

    private static Nc1Line ParsePlaneLine(Line line, string code, int precedingRows)
    {
        var fields = Tokens(line);
        if (precedingRows == 3 || fields.Length != 3 || !fields.All(static token => IsDecimal(token)))
            throw Error($"a {code} block must have exactly three plain XYZ rows", line);
        return new Nc1Line(null, Numbers(fields, 0, line));
    }

    private static Nc1PlanePoint ReadPlanePoint(Nc1Line line) =>
        new(line.Values[0].Number, line.Values[1].Number, line.Values[2].Number);

    internal static IReadOnlyList<Nc1Line> ReadClosedContour(string code, IReadOnlyList<string> raw, int headLine, long headOffset)
    {
        var head = new Line(code, headOffset, headLine);
        if (raw.Count == 0) throw Error($"{code} block has no lines", head);
        long offset = headOffset + head.Text.Length + 2;
        var lines = new List<Nc1Line>();
        for (int i = 0; i < raw.Count; i++)
        {
            var line = new Line(raw[i], offset, headLine + i + 1);
            lines.Add(ParseContourLine(line, code, i == 0 ? null : lines[0].Label));
            offset += line.Text.Length + 2;
        }
        if (lines.Count < 2 || !IsClosed(lines)) throw Error($"{code} contour is open", head);
        return lines;
    }

    internal static IEnumerable<Nc1ProfileContour> ReadProfileContours(IReadOnlyList<string> raw, int headLine, long headOffset)
    {
        var head = new Line("PR", headOffset, headLine);
        if (raw.Count == 0) throw Error("PR block has no lines", head);

        long offset = headOffset + head.Text.Length + 2;
        var vertices = new List<Nc1ProfileVertex>();
        Line contourStart = default;
        char sign = default;

        for (int i = 0; i < raw.Count; i++)
        {
            var line = new Line(raw[i], offset, headLine + i + 1);
            var (rowSign, vertex) = ParseProfileVertex(line);
            offset += line.Text.Length + 2;

            if (vertices.Count == 0)
            {
                contourStart = line;
                sign = rowSign;
            }
            else if (sign != rowSign)
            {
                throw Error("PR contour sign changes before the contour closes", line);
            }

            vertices.Add(vertex);
            if (vertices.Count > 1 && vertex.Y == vertices[0].Y && vertex.Z == vertices[0].Z)
            {
                yield return new Nc1ProfileContour(sign == '-', Array.AsReadOnly(vertices.ToArray()));
                vertices.Clear();
            }
        }

        if (vertices.Count != 0) throw Error("PR contour is open", contourStart);
    }

    private static (char Sign, Nc1ProfileVertex Vertex) ParseProfileVertex(Line line)
    {
        string row = line.Text.TrimStart(' ');
        if (row.Length == 0 || row[0] is not ('+' or '-'))
            throw Error("a PR row must start with + or -", line);

        string[] fields = row[1..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (fields.Length != 3 || !fields.All(static token => IsDecimal(token)))
            throw Error("a PR row must hold Y, Z and radius", line);

        return (row[0], new Nc1ProfileVertex(ParseDecimal(fields[0], line), ParseDecimal(fields[1], line),
            ParseDecimal(fields[2], line)));
    }

    internal static Nc1CutPlane ReadCutPlane(string row, int number, long offset)
    {
        var line = new Line(row, offset, number);
        var fields = Tokens(line);
        if (fields.Length != 6 || !fields.All(static token => IsDecimal(token)))
            throw Error("an SC row must hold an XYZ point and three normal components", line);

        var point = new Nc1PlanePoint(ParseDecimal(fields[0], line), ParseDecimal(fields[1], line), ParseDecimal(fields[2], line));
        decimal normalX = ParseDecimal(fields[3], line);
        decimal normalY = ParseDecimal(fields[4], line);
        decimal normalZ = ParseDecimal(fields[5], line);
        if (normalX == 0 && normalY == 0 && normalZ == 0)
            throw Error("the SC normal vector is zero", line);

        return new Nc1CutPlane(point, normalX, normalY, normalZ);
    }

    internal static Nc1LengthTolerance ReadLengthTolerance(string row, int number, long offset)
    {
        var line = new Line(row, offset, number);
        var fields = Tokens(line);
        if (fields.Length != 2 || !fields.All(static token => IsDecimal(token)))
            throw Error("a TO row must hold a minimum and maximum tolerance", line);

        decimal minimum = ParseDecimal(fields[0], line);
        decimal maximum = ParseDecimal(fields[1], line);
        if (minimum > maximum)
            throw Error("the TO minimum exceeds its maximum", line);

        return new Nc1LengthTolerance(minimum, maximum);
    }

    internal static Nc1CamberPoint ReadCamberPoint(string row, int number, long offset)
    {
        var line = new Line(row, offset, number);
        var fields = FaceTokens(line);
        if (fields.Length != 3 || !IsLabel(fields[0]) || !IsDecimal(fields[1]) || !IsDecimal(fields[2]))
            throw Error("a UE row must hold a face letter and two camber coordinates", line);

        var face = DecodeFace(fields[0][0]);
        if (face == Nc1Face.Unknown)
            throw Error("a UE row must use a standard face", line);
        return new Nc1CamberPoint(face, ParseDecimal(fields[1], line), ParseDecimal(fields[2], line));
    }

    internal static Nc1Bend ReadBend(string row, int number, long offset)
    {
        var line = new Line(row, offset, number);
        string[] fields = Tokens(line);
        if (fields.Length is not (5 or 6) || !fields.All(static token => IsDecimal(token)))
            throw Error("a KA row must hold two XY points, an angle and an optional radius", line);

        decimal startX = ParseDecimal(fields[0], line);
        decimal startY = ParseDecimal(fields[1], line);
        decimal endX = ParseDecimal(fields[2], line);
        decimal endY = ParseDecimal(fields[3], line);
        if (startX == endX && startY == endY)
            throw Error("the KA axis endpoints coincide", line);

        decimal angle = ParseDecimal(fields[4], line);
        decimal? radius = fields.Length == 6 ? ParseDecimal(fields[5], line) : null;
        return new Nc1Bend(startX, startY, endX, endY, angle, radius);
    }

    internal static Nc1TextMark ReadTextMark(string row, int number, long offset, bool hasStandardFace)
    {
        var line = new Line(row, offset, number);
        var remaining = row.AsSpan().TrimStart(' ');
        char? face = null;
        if (hasStandardFace)
        {
            if (remaining.IsEmpty || !char.IsAsciiLetterLower(remaining[0]))
                throw Error("an SI row must start with a face letter", line);
            face = remaining[0];
            remaining = remaining[1..].TrimStart(' ');
        }

        decimal x = ReadTextMarkDecimal(ref remaining, line);
        bool hasSpace = remaining.StartsWith(" ");
        remaining = remaining.TrimStart(' ');
        char? reference = null;
        if (!remaining.IsEmpty && remaining[0] is 'o' or 's' or 'u')
        {
            reference = remaining[0];
            remaining = remaining[1..].TrimStart(' ');
        }
        else if (!hasSpace)
        {
            throw Error("a text mark needs a space or dimension reference between X and Y", line);
        }

        decimal y = ReadTextMarkDecimal(ref remaining, line);
        SkipTextMarkSeparator(ref remaining, line);
        decimal angle = ReadTextMarkDecimal(ref remaining, line);
        SkipTextMarkSeparator(ref remaining, line);
        var heightField = TakeTextMarkNumber(ref remaining);
        if (!int.TryParse(heightField, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int height))
            throw Error("the text mark height must be an integer", line);

        if (remaining.StartsWith(" "))
            remaining = remaining[1..];
        else if (remaining.IsEmpty || remaining[0] is not ('r' or 'z'))
            throw Error("a text mark needs a separator before its text", line);

        // The mode occupies one position after the separator. A blank position allows text that starts with r or z.
        char? mode = null;
        if (!remaining.IsEmpty)
        {
            if (remaining[0] is 'r' or 'z') mode = remaining[0];
            if (mode.HasValue || remaining[0] == ' ') remaining = remaining[1..];
        }
        if (remaining.IsWhiteSpace()) throw Error("a text mark must contain text", line);
        return new Nc1TextMark(DecodeFace(face), x, y, DecodeReference(reference), angle, height, mode, remaining.ToString());
    }

    private static void SkipTextMarkSeparator(ref ReadOnlySpan<char> remaining, Line line)
    {
        if (!remaining.StartsWith(" ")) throw Error("expected a space between text mark numeric fields", line);
        remaining = remaining.TrimStart(' ');
    }

    private static decimal ReadTextMarkDecimal(ref ReadOnlySpan<char> remaining, Line line)
    {
        var field = TakeTextMarkNumber(ref remaining);
        if (!IsDecimal(field)) throw Error("expected a text mark coordinate or angle", line);
        return ParseDecimal(field, line);
    }

    private static ReadOnlySpan<char> TakeTextMarkNumber(ref ReadOnlySpan<char> remaining)
    {
        int length = remaining.StartsWith("-") ? 1 : 0;
        while (length < remaining.Length && (char.IsAsciiDigit(remaining[length]) || remaining[length] == '.'))
            length++;
        var field = remaining[..length];
        remaining = remaining[length..];
        return field;
    }

    private static bool IsClosed(IReadOnlyList<Nc1Line> lines)
    {
        var first = lines[0].Values;
        var last = lines[^1].Values;
        return first[0].Number == last[0].Number && first[1].Number == last[1].Number;
    }

    private static Nc1Line ParseContourLine(Line line, string code, char? face)
    {
        bool hasStandardFace = !char.IsAsciiDigit(code[1]);
        string[] tokens = hasStandardFace ? FaceTokens(line) : Tokens(line);
        char? label = null;
        if (hasStandardFace)
        {
            label = tokens.Length > 0 && IsLabel(tokens[0]) ? tokens[0][0] : null;
            if (face is null && label is null) throw Error($"the first {code} line must hold a face letter", line);
            if (face is not null && label is not null && face != label)
                throw Error($"the {code} face letter differs from the first line", line);
        }

        int first = label is null ? 0 : 1;
        var fields = new List<string>(tokens);
        SplitCompactCoordinate(fields, first, "osu");
        SplitCompactCoordinate(fields, first + 1, "tw");
        int count = fields.Count - first;
        if (code[0] is 'P' or 'K' && count != 3)
            throw Error($"a {code} line must hold XY and radius", line);
        if (count is not (3 or 5 or 7))
            throw Error($"a {code} line must hold XY, radius and up to two preparation pairs", line);
        return new Nc1Line(label, Numbers(fields, first, line));
    }

    private static void SplitCompactCoordinate(List<string> fields, int index, ReadOnlySpan<char> codes,
        bool codeStartsNextField = false)
    {
        if (index >= fields.Count) return;
        string field = fields[index];
        int start = char.IsAsciiLetterLower(field[0]) ? 1 : 0;
        int code = field.AsSpan(start).IndexOfAny(codes) + start;
        if (code <= start || code == field.Length - 1 || !IsDecimal(field.AsSpan(start, code - start))) return;
        int split = codeStartsNextField ? code : code + 1;
        fields[index] = field[..split];
        fields.Insert(index + 1, field[split..]);
    }

    private static Nc1Line ParseHoleLine(Line line, string code)
    {
        bool hasStandardFace = code == "BO";
        int x = hasStandardFace ? 1 : 0;
        int y = x + 1;
        int diameter = x + 2;
        int depth = x + 3;
        int width = x + 4;
        var fields = new List<string>(hasStandardFace ? FaceTokens(line) : Tokens(line));
        if (hasStandardFace && (fields.Count == 0 || !IsLabel(fields[0])))
            throw Error("a BO line must start with a face letter", line);

        SplitCompactCoordinate(fields, x, "osu");
        JoinDetachedPrefix(fields, y, "osu");
        SplitCompactCoordinate(fields, y, "glms", codeStartsNextField: true);
        JoinDetachedPrefix(fields, diameter, "glms");
        SplitCompactCoordinate(fields, depth, "l", codeStartsNextField: true);
        JoinDetachedPrefix(fields, width, "l");
        if (fields.Count - x is not (3 or 4 or 7))
            throw Error($"a {code} line must hold XY and diameter, optionally depth and the width, height and angle group", line);

        var numbers = new Nc1Token[fields.Count - x];
        for (int i = x; i < fields.Count; i++)
            numbers[i - x] = ReadNumber(fields[i], i, line, allowPrefix: i == y || i == diameter || i == width);
        if (numbers[1].Prefix is not null && numbers[0].Suffix is not null)
            throw Error($"a {code} line has two dimension-reference codes", line);
        return new Nc1Line(hasStandardFace ? fields[0][0] : null, numbers);
    }

    private static void JoinDetachedPrefix(List<string> fields, int index, ReadOnlySpan<char> codes)
    {
        if (index + 1 >= fields.Count || !IsLabel(fields[index]) || !codes.Contains(fields[index][0])) return;
        fields[index] += fields[index + 1];
        fields.RemoveAt(index + 1);
    }

    private static string[] Tokens(Line line) => line.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries);

    private static string[] FaceTokens(Line line)
    {
        string[] tokens = Tokens(line);
        if (tokens.Length > 0 && tokens[0].Length > 1 && tokens[0][0] is >= 'a' and <= 'z')
            return [tokens[0][..1], tokens[0][1..], .. tokens.AsSpan(1)];
        return tokens;
    }

    private static Nc1Token[] Numbers(IReadOnlyList<string> tokens, int from, Line line)
    {
        var numbers = new Nc1Token[tokens.Count - from];
        for (int i = from; i < tokens.Count; i++)
            numbers[i - from] = ReadNumber(tokens[i], i, line);
        return numbers;
    }

    private static Nc1Token ReadNumber(string token, int index, Line line, bool allowPrefix = false)
    {
        char? prefix = allowPrefix && token.Length > 1 && char.IsAsciiLetterLower(token[0]) ? token[0] : null;
        char? suffix = token.Length > 0 && char.IsAsciiLetterLower(token[^1]) ? token[^1] : null;
        string digits = token[(prefix is null ? 0 : 1)..(suffix is null ? token.Length : token.Length - 1)];
        if (!IsDecimal(digits)) throw Error($"token {index + 1} is not a number", line);
        return new Nc1Token(token, ParseDecimal(digits, line), suffix) { Prefix = prefix };
    }

    private static bool IsCode(string text) =>
        text.Length == 2 && char.IsAsciiLetterUpper(text[0]) &&
        (char.IsAsciiLetterUpper(text[1]) || (char.IsAsciiDigit(text[1]) && "EBSAIPK".Contains(text[0])));

    private static bool IsLabel(string token) => token.Length == 1 && char.IsAsciiLetterLower(token[0]);

    /// <summary>Matches <c>-?\d+(\.\d+)?</c> with ASCII digits.</summary>
    internal static bool IsDecimal(ReadOnlySpan<char> s)
    {
        int i = 0;
        if (i < s.Length && s[i] == '-') i++;
        int digits = i;
        while (i < s.Length && char.IsAsciiDigit(s[i])) i++;
        if (i == digits) return false;
        if (i < s.Length && s[i] == '.')
        {
            int fraction = ++i;
            while (i < s.Length && char.IsAsciiDigit(s[i])) i++;
            if (i == fraction) return false;
        }
        return i == s.Length;
    }

    internal static Nc1Face DecodeFace(char? code) => code switch
    {
        'v' => Nc1Face.Front,
        'o' => Nc1Face.Top,
        'u' => Nc1Face.Bottom,
        'h' => Nc1Face.Rear,
        _ => Nc1Face.Unknown,
    };

    internal static Nc1DimensionReference DecodeReference(char? code) => code switch
    {
        null => Nc1DimensionReference.Previous,
        'o' => Nc1DimensionReference.TopEdge,
        's' => Nc1DimensionReference.Axis,
        'u' => Nc1DimensionReference.BottomEdge,
        _ => Nc1DimensionReference.Unknown,
    };

    private static decimal ParseDecimal(ReadOnlySpan<char> text, Line line) =>
        decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal value)
            ? value
            : throw Error("number is out of range", line);

    private static InvalidDataException Error(string message, Line line) => FormatError.At(message, line.Offset, line.Number);
}
