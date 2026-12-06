using System.Globalization;
using System.Text;
using TdbIO.Internal;

namespace TdbIO;

/// <summary>An axis of a rectangular model grid.</summary>
public enum GridAxis
{
    /// <summary>The X axis.</summary>
    X,
    /// <summary>The Y axis.</summary>
    Y,
    /// <summary>The Z axis.</summary>
    Z,
}

/// <summary>A position on one axis of a model grid, with its stored label when present.</summary>
/// <param name="Coordinate">The coordinate in the grid definition, in millimetres.</param>
/// <param name="Label">The label at this position, or null when the definition has no corresponding label.</param>
public readonly record struct GridAxisPosition(double Coordinate, string? Label);

/// <summary>The saved default line extensions of a rectangular grid, in millimetres.</summary>
/// <param name="LeftX">Extension along negative grid X.</param>
/// <param name="RightX">Extension along positive grid X.</param>
/// <param name="LeftY">Extension along negative grid Y.</param>
/// <param name="RightY">Extension along positive grid Y.</param>
/// <param name="LeftZ">Extension along negative grid Z.</param>
/// <param name="RightZ">Extension along positive grid Z.</param>
public readonly record struct RectangularGridExtensions(double LeftX, double RightX, double LeftY,
    double RightY, double LeftZ, double RightZ);

/// <summary>A stored rectangular grid definition in a model database.</summary>
/// <param name="Id">The model object identifier of the grid in table 1.</param>
/// <param name="CoordinateX">The stored X coordinate expression.</param>
/// <param name="CoordinateY">The stored Y coordinate expression.</param>
/// <param name="CoordinateZ">The stored Z coordinate expression.</param>
/// <param name="LabelX">The stored X labels.</param>
/// <param name="LabelY">The stored Y labels.</param>
/// <param name="LabelZ">The stored Z labels.</param>
public readonly record struct GridDefinitionRow(int Id, string CoordinateX, string CoordinateY, string CoordinateZ,
    string LabelX, string LabelY, string LabelZ)
{
    /// <summary>The expected row body size in bytes.</summary>
    public const int ExpectedRowSize = 6288;

    /// <summary>The table key in model database sections.</summary>
    public const int TableKey = 14;

    private const int TextOffset = 36;
    private const int TextWidth = 1025;
    private const int ExtensionsOffset = 6192;

    /// <summary>The line extension defaults for the three grid axes.</summary>
    public RectangularGridExtensions Extensions { get; init; }

    /// <summary>Expands the stored positions and their labels on one axis in definition order.</summary>
    /// <param name="axis">The axis whose positions are returned.</param>
    /// <returns>Positions from the definition. X and Y use cumulative distances, Z uses stored elevations.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The axis is unknown.</exception>
    /// <exception cref="FormatException">A coordinate expression has an invalid token or a nonfinite result.</exception>
    public IEnumerable<GridAxisPosition> GetAxisPositions(GridAxis axis)
    {
        var (coordinates, labels) = axis switch
        {
            GridAxis.X => (CoordinateX, LabelX),
            GridAxis.Y => (CoordinateY, LabelY),
            GridAxis.Z => (CoordinateZ, LabelZ),
            _ => throw new ArgumentOutOfRangeException(nameof(axis)),
        };

        foreach (var position in ExpandAxis(coordinates, labels, absolute: axis == GridAxis.Z))
            yield return position;
    }

    internal static IEnumerable<GridAxisPosition> ExpandAxis(string coordinates, string labels, bool absolute)
    {
        string[] labelValues = Split(labels);
        int labelIndex = 0;
        double position = 0;
        foreach (string token in Split(coordinates))
        {
            int separator = token.IndexOf('*');
            int repeat = 1;
            if (separator >= 0 && (!int.TryParse(token.AsSpan(0, separator), NumberStyles.None,
                    CultureInfo.InvariantCulture, out repeat) || repeat <= 0))
                throw new FormatException("Invalid grid coordinate repeat count.");

            if (!double.TryParse(token.AsSpan(separator + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out double spacing) ||
                !double.IsFinite(spacing))
                throw new FormatException("Invalid grid coordinate value.");

            for (int i = 0; i < repeat; i++)
            {
                position = absolute ? spacing : position + spacing;
                if (!double.IsFinite(position)) throw new FormatException("Grid coordinate is not finite.");
                yield return new GridAxisPosition(position, labelIndex < labelValues.Length ? labelValues[labelIndex++] : null);
            }
        }
    }

    /// <summary>Decodes a grid definition from a row body.</summary>
    /// <param name="body">The row body of table 14.</param>
    /// <param name="textEncoding">The text encoding, or null to choose it from the stored bytes.</param>
    public static GridDefinitionRow Decode(ReadOnlySpan<byte> body, Encoding? textEncoding = null) =>
        Decode(body, textEncoding, null);

    /// <summary>Decodes the stored grid definition of a row using the file's text encoding.</summary>
    public static GridDefinitionRow Decode(TableRow row)
    {
        try
        {
            return Decode(row.Body.Span, row.TextEncoding, row.Text?.CodePage);
        }
        catch (InvalidDataException e) when (e.Data[FormatError.OffsetKey] is long inner)
        {
            throw FormatError.At(FormatError.WithoutOffset(e.Message), row.Offset + 1 + inner, e.InnerException ?? e);
        }
    }

    private static string[] Split(string? value) => value?.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries) ?? [];

    private static GridDefinitionRow Decode(ReadOnlySpan<byte> body, Encoding? textEncoding, int? codePage)
    {
        if (body.Length < ExpectedRowSize)
            throw new ArgumentException("The row body is too short for a grid definition.", nameof(body));

        return new GridDefinitionRow(Bytes.I32(body, 0),
            Bytes.Text(body, TextOffset, TextWidth, textEncoding, codePage),
            Bytes.Text(body, TextOffset + TextWidth, TextWidth, textEncoding, codePage),
            Bytes.Text(body, TextOffset + 2 * TextWidth, TextWidth, textEncoding, codePage),
            Bytes.Text(body, TextOffset + 3 * TextWidth, TextWidth, textEncoding, codePage),
            Bytes.Text(body, TextOffset + 4 * TextWidth, TextWidth, textEncoding, codePage),
            Bytes.Text(body, TextOffset + 5 * TextWidth, TextWidth, textEncoding, codePage))
        {
            Extensions = new(ReadExtension(body, ExtensionsOffset), ReadExtension(body, ExtensionsOffset + 8),
                ReadExtension(body, ExtensionsOffset + 16), ReadExtension(body, ExtensionsOffset + 24),
                ReadExtension(body, ExtensionsOffset + 32), ReadExtension(body, ExtensionsOffset + 40)),
        };
    }

    private static double ReadExtension(ReadOnlySpan<byte> body, int offset)
    {
        double value = Bytes.F64(body, offset);
        if (!double.IsFinite(value)) throw FormatError.At("rectangular grid extension must be finite", offset);
        return value;
    }
}
