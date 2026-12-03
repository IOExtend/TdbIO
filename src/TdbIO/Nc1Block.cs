using TdbIO.Internal;

namespace TdbIO;

/// <summary>One block of a DSTV NC file: a line with a two-letter code and the lines up to the next code.</summary>
public sealed class Nc1Block
{
    private readonly long _offset;

    internal Nc1Block(string code, int lineNumber, long offset, IReadOnlyList<string> rawLines, IReadOnlyList<Nc1Line> lines)
    {
        Code = code;
        LineNumber = lineNumber;
        _offset = offset;
        RawLines = rawLines;
        Lines = lines;
    }

    /// <summary>The block code, two upper-case letters such as <c>ST</c>, <c>AK</c>, <c>BO</c> or <c>EN</c>.</summary>
    public string Code { get; }

    /// <summary>The 1-based line number of the code line.</summary>
    public int LineNumber { get; }

    /// <summary>The body lines as written, without line breaks. Joining the code and these lines of every block with
    /// CR LF, plus a final CR LF, gives the file back.</summary>
    public IReadOnlyList<string> RawLines { get; }

    /// <summary>The body lines parsed when a file is opened, for <c>AK</c> and <c>BO</c>. For <c>IK</c> call
    /// <see cref="ReadContourEntries"/> to decode its <see cref="RawLines"/> on request.</summary>
    public IReadOnlyList<Nc1Line> Lines { get; }

    /// <summary>Enumerates typed entries of an exterior <c>AK</c> or interior <c>IK</c> contour,
    /// including the original notch rows. Missing preparation pairs are represented by zeros.</summary>
    /// <returns>The entries in file order, or an empty sequence for other block codes.</returns>
    /// <exception cref="InvalidDataException">An interior contour has no entries, is malformed or is open.</exception>
    public IEnumerable<Nc1ContourEntry> ReadContourEntries()
    {
        var lines = Code switch
        {
            "AK" => Lines,
            "IK" => Nc1Reader.ReadInternalContour(RawLines, LineNumber, _offset),
            _ => [],
        };
        if (lines.Count == 0) yield break;
        var face = DecodeFace(lines[0].Label);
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
            yield return new Nc1ContourEntry(face, values[0].Number, values[1].Number, DecodeReference(values[0].Suffix),
                values[2].Number, notch, ReadPreparation(values, 3), ReadPreparation(values, 5));
        }
    }

    private static Nc1EdgePreparation ReadPreparation(IReadOnlyList<Nc1Token> values, int index) =>
        values.Count > index ? new(values[index].Number, values[index + 1].Number) : default;

    /// <summary>Enumerates the typed rows of a hole block.</summary>
    /// <returns>The rows in file order, or an empty sequence for other block codes.</returns>
    public IEnumerable<Nc1Hole> ReadHoles()
    {
        if (Code != "BO") yield break;
        foreach (var line in Lines)
        {
            var values = line.Values;
            yield return new Nc1Hole(DecodeFace(line.Label), values[0].Number, values[1].Number,
                DecodeReference(values[0].Suffix ?? values[1].Prefix), values[2].Number)
            {
                OperationCode = values[2].Prefix,
                Depth = values.Count > 3 ? values[3].Number : null,
                Extension = values.Count == 7
                    ? new Nc1HoleExtension(values[4].Prefix, values[4].Number, values[5].Number, values[6].Number)
                    : null,
            };
        }
    }

    private static Nc1Face DecodeFace(char? code) => code switch
    {
        'v' => Nc1Face.Front,
        'o' => Nc1Face.Top,
        'u' => Nc1Face.Bottom,
        'h' => Nc1Face.Rear,
        _ => Nc1Face.Unknown,
    };

    private static Nc1DimensionReference DecodeReference(char? code) => code switch
    {
        null => Nc1DimensionReference.Previous,
        'o' => Nc1DimensionReference.TopEdge,
        's' => Nc1DimensionReference.Axis,
        'u' => Nc1DimensionReference.BottomEdge,
        _ => Nc1DimensionReference.Unknown,
    };
}
