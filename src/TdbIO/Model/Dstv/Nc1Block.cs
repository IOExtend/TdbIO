using TdbIO.Internal;

namespace TdbIO;

/// <summary>One block of a DSTV NC file: a line with a two-character code and the lines up to the next code.</summary>
public sealed class Nc1Block
{
    private readonly long _offset;

    internal Nc1Block(string code, int lineNumber, long offset, IReadOnlyList<string> rawLines,
        IReadOnlyList<Nc1Line> lines, Nc1PlaneDefinition? plane = null)
    {
        Code = code;
        LineNumber = lineNumber;
        _offset = offset;
        RawLines = rawLines;
        Lines = lines;
        Plane = plane;
    }

    /// <summary>The two-character block code, such as <c>ST</c>, <c>AK</c>, <c>E1</c> or <c>B1</c>.</summary>
    public string Code { get; }

    /// <summary>The 1-based line number of the code line.</summary>
    public int LineNumber { get; }

    /// <summary>The body lines as written, including comments, without line breaks. Joining
    /// <see cref="Nc1Document.LeadingComments"/> and each block's code and body lines with CR LF,
    /// plus a final CR LF, gives the file back.</summary>
    public IReadOnlyList<string> RawLines { get; }

    /// <summary>The body lines parsed when a file is opened, for <c>AK</c>, <c>BO</c>, <c>An</c>, <c>Bn</c>
    /// and <c>En</c>. Interior and marking contours are decoded on request.</summary>
    public IReadOnlyList<Nc1Line> Lines { get; }

    /// <summary>The definition stored by an <c>En</c> block or in effect for numbered geometry when read.
    /// Null for blocks without an additional reference plane.</summary>
    public Nc1PlaneDefinition? Plane { get; }

    /// <summary>Enumerates typed entries of an exterior <c>AK</c>/<c>An</c> or interior <c>IK</c>/<c>In</c> contour,
    /// including the original notch rows. Missing preparation pairs are represented by zeros.</summary>
    /// <returns>The entries in file order, or an empty sequence for other block codes.</returns>
    /// <exception cref="InvalidDataException">An interior contour has no entries, is malformed or is open.</exception>
    public IEnumerable<Nc1ContourEntry> ReadContourEntries() => Code switch
    {
        "AK" or ['A', >= '0' and <= '9'] => ReadEntries(readRaw: false),
        "IK" or ['I', >= '0' and <= '9'] => ReadEntries(readRaw: true),
        _ => [],
    };

    /// <summary>Enumerates a powder <c>PU</c>/<c>Pn</c> or punch <c>KO</c>/<c>Kn</c> marking contour.
    /// Coordinates and the signed radius are returned as stored. Preparation pairs are zero.</summary>
    /// <returns>The entries in file order, or an empty sequence for other block codes.</returns>
    /// <exception cref="InvalidDataException">The marking contour has no entries, is malformed or is open.</exception>
    public IEnumerable<Nc1ContourEntry> ReadMarkingEntries() => Code switch
    {
        "PU" or "KO" or ['P' or 'K', >= '0' and <= '9'] => ReadEntries(readRaw: true),
        _ => [],
    };

    /// <summary>Enumerates the text marks of a standard <c>SI</c> or numbered <c>Sn</c> block.</summary>
    /// <returns>The text marks in file order, or an empty sequence for other block codes.</returns>
    /// <exception cref="InvalidDataException">A text mark row is malformed.</exception>
    public IEnumerable<Nc1TextMark> ReadTextMarks() => Code switch
    {
        "SI" or ['S', >= '0' and <= '9'] => ReadRawRows(line => Nc1Reader.ReadTextMark(line, Code == "SI")),
        _ => [],
    };

    /// <summary>Enumerates the closed cross-section contours stored in a <c>PR</c> block.</summary>
    /// <returns>The contours in file order, or an empty sequence for other block codes.</returns>
    /// <exception cref="InvalidDataException">The profile block is empty or contains a malformed or open contour.</exception>
    public IEnumerable<Nc1ProfileContour> ReadProfileContours() =>
        Code == "PR" ? Nc1Reader.ReadProfileContours(RawLines, LineNumber, _offset) : [];

    /// <summary>Enumerates the bends stored in a <c>KA</c> block.</summary>
    /// <returns>The bends in file order, or an empty sequence for other block codes.</returns>
    /// <exception cref="InvalidDataException">A bend row is malformed or its axis endpoints coincide.</exception>
    public IEnumerable<Nc1Bend> ReadBends() => Code == "KA" ? ReadRawRows(Nc1Reader.ReadBend) : [];

    /// <summary>Enumerates the cut planes stored in an <c>SC</c> block.</summary>
    /// <returns>The planes in file order, or an empty sequence for other block codes.</returns>
    /// <exception cref="InvalidDataException">A row is malformed or has a zero normal vector.</exception>
    public IEnumerable<Nc1CutPlane> ReadCutPlanes() => Code == "SC" ? ReadRawRows(Nc1Reader.ReadCutPlane) : [];

    /// <summary>Enumerates the length tolerance ranges stored in a <c>TO</c> block.</summary>
    /// <returns>The ranges in file order, or an empty sequence for other block codes.</returns>
    /// <exception cref="InvalidDataException">A row is malformed or its minimum exceeds its maximum.</exception>
    public IEnumerable<Nc1LengthTolerance> ReadLengthTolerances() => Code == "TO" ? ReadRawRows(Nc1Reader.ReadLengthTolerance) : [];

    /// <summary>Enumerates the camber points stored in a <c>UE</c> block.</summary>
    /// <returns>The points in file order, or an empty sequence for other block codes.</returns>
    /// <exception cref="InvalidDataException">A row does not contain a standard face and two coordinates.</exception>
    public IEnumerable<Nc1CamberPoint> ReadCamberPoints() => Code == "UE" ? ReadRawRows(Nc1Reader.ReadCamberPoint) : [];

    /// <summary>Enumerates the description and content pairs of an <c>IN</c> block.</summary>
    /// <returns>The entries in file order, or an empty sequence for other block codes.</returns>
    /// <exception cref="InvalidDataException">An information row lacks a description or colon separator.</exception>
    public IEnumerable<Nc1InformationEntry> ReadInformation() => Code == "IN" ? ReadRawRows(Nc1Reader.ReadInformation) : [];

    private IEnumerable<T> ReadRawRows<T>(Func<Nc1SourceLine, T> readRow)
    {
        foreach (var line in Nc1LineReader.ReadBodyLines(RawLines, LineNumber, _offset))
            yield return readRow(line);
    }

    private IEnumerable<Nc1ContourEntry> ReadEntries(bool readRaw)
    {
        var lines = readRaw ? Nc1Reader.ReadClosedContour(Code, RawLines, LineNumber, _offset) : Lines;
        if (lines.Count == 0) yield break;
        var face = Nc1Reader.DecodeFace(lines[0].Label);
        foreach (var line in lines)
        {
            var values = line.Values;
            var notch = values[1].Suffix switch
            {
                null => Nc1NotchKind.None,
                't' => Nc1NotchKind.Tangential,
                'w' => Nc1NotchKind.Round,
                _ => Nc1NotchKind.Unknown,
            };
            yield return new Nc1ContourEntry(face, values[0].Number, values[1].Number, Nc1Reader.DecodeReference(values[0].Suffix),
                values[2].Number, notch, ReadPreparation(values, 3), ReadPreparation(values, 5));
        }
    }

    private static Nc1EdgePreparation ReadPreparation(IReadOnlyList<Nc1Token> values, int index) =>
        values.Count > index ? new(values[index].Number, values[index + 1].Number) : default;

    /// <summary>Enumerates the typed rows of a <c>BO</c> or <c>Bn</c> hole block.</summary>
    /// <returns>The rows in file order, or an empty sequence for other block codes.</returns>
    public IEnumerable<Nc1Hole> ReadHoles()
    {
        if (Code is not ("BO" or ['B', >= '0' and <= '9'])) yield break;
        foreach (var line in Lines)
        {
            var values = line.Values;
            yield return new Nc1Hole(Nc1Reader.DecodeFace(line.Label), values[0].Number, values[1].Number,
                Nc1Reader.DecodeReference(values[0].Suffix ?? values[1].Prefix), values[2].Number)
            {
                OperationCode = values[2].Prefix,
                Depth = values.Count > 3 ? values[3].Number : null,
                Extension = values.Count == 7
                    ? new Nc1HoleExtension(values[4].Prefix, values[4].Number, values[5].Number, values[6].Number)
                    : null,
            };
        }
    }

}
