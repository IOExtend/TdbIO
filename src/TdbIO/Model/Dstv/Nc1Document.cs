using TdbIO.Internal;

namespace TdbIO;

/// <summary>A DSTV NC file (<c>.nc1</c>): one part, its header and the subsequent blocks.
/// Only ASCII text with CR LF line breaks is read.</summary>
public sealed class Nc1Document : TdbDocument
{
    private readonly decimal[] _numericFields;

    internal Nc1Document(string comment, IReadOnlyList<string> fields, int? quantity, decimal[] numericFields,
        decimal? secondaryLength, IReadOnlyList<string> pieceText, IReadOnlyList<Nc1Block> blocks,
        IReadOnlyList<string> leadingComments, IReadOnlyList<string> warnings)
        : base(TdbFileKind.Nc1, warnings)
    {
        Comment = comment;
        Fields = fields;
        Quantity = quantity;
        _numericFields = numericFields;
        SecondaryLength = secondaryLength;
        PieceText = pieceText;
        Blocks = blocks;
        LeadingComments = leadingComments;
    }

    /// <summary>The comment immediately after <c>ST</c>, with <c>**</c> and one optional space removed.</summary>
    public string Comment { get; }

    /// <summary>The 20 header fields of the <c>ST</c> block: fields 1 to 8 without their two leading
    /// spaces, fields 9 to 20 (numbers) without padding.</summary>
    public IReadOnlyList<string> Fields { get; }

    /// <summary>Field 1: the order identifier in the standard header layout.</summary>
    public string OrderIdentification => Fields[0];

    /// <summary>Field 2: the drawing identifier in the standard header layout.</summary>
    public string DrawingIdentification => Fields[1];

    /// <summary>Field 3: the phase identifier in the standard header layout.</summary>
    public string PhaseIdentification => Fields[2];

    /// <summary>Field 4: the part mark.</summary>
    public string Mark => Fields[3];

    /// <summary>Field 5: the material grade.</summary>
    public string Material => Fields[4];

    /// <summary>Field 6: the quantity, or null when the field is not an integer.</summary>
    public int? Quantity { get; }

    /// <summary>Field 7: the profile, as written. When field 8 is <c>B</c>, it may hold a short form of the
    /// profile name.</summary>
    public string Profile => Fields[6];

    /// <summary>Field 8: the stored DSTV profile type code.</summary>
    public string ProfileTypeCode => Fields[7];

    /// <summary>The first length in field 9, in millimetres.</summary>
    public decimal Length => _numericFields[0];

    /// <summary>The optional second length in field 9, in millimetres. The exporter controls the order of the two lengths.</summary>
    public decimal? SecondaryLength { get; }

    /// <summary>Field 10: the profile height slot, in millimetres.</summary>
    public decimal ProfileHeight => _numericFields[1];

    /// <summary>Field 11: the flange width slot, in millimetres.</summary>
    public decimal FlangeWidth => _numericFields[2];

    /// <summary>Field 12: the flange thickness slot, in millimetres.</summary>
    public decimal FlangeThickness => _numericFields[3];

    /// <summary>Field 13: the web thickness slot, in millimetres.</summary>
    public decimal WebThickness => _numericFields[4];

    /// <summary>The stored length, width and thickness for a sheet or plate with profile code <c>B</c>.</summary>
    public Nc1PlateDimensions? PlateDimensions => ProfileTypeCode.AsSpan().Trim(' ').SequenceEqual("B")
        ? new(Length, ProfileHeight, WebThickness)
        : null;

    /// <summary>Field 14: the profile radius slot, in millimetres.</summary>
    public decimal Radius => _numericFields[5];

    /// <summary>Field 15: the stored mass rate. The DSTV standard specifies kilograms per metre for profiles and per square metre for sheets.</summary>
    public decimal MassRate => _numericFields[6];

    /// <summary>Field 16: the stored painting surface rate in square metres per metre for profiles or per square metre for sheets.</summary>
    public decimal PaintingSurfaceRate => _numericFields[7];

    /// <summary>Field 17: the starting web cut angle, in degrees.</summary>
    public decimal WebStartCutAngle => _numericFields[8];

    /// <summary>Field 18: the ending web cut angle, in degrees.</summary>
    public decimal WebEndCutAngle => _numericFields[9];

    /// <summary>Field 19: the starting flange cut angle, in degrees.</summary>
    public decimal FlangeStartCutAngle => _numericFields[10];

    /// <summary>Field 20: the ending flange cut angle, in degrees.</summary>
    public decimal FlangeEndCutAngle => _numericFields[11];

    /// <summary>The four piece text fields in order, including empty fields and excluding their structural indentation.</summary>
    public IReadOnlyList<string> PieceText { get; }

    /// <summary>Comment lines before <c>ST</c>, including their <c>**</c> prefixes.</summary>
    public IReadOnlyList<string> LeadingComments { get; }

    /// <summary>All blocks in file order, from <c>ST</c> to <c>EN</c>.</summary>
    public IReadOnlyList<Nc1Block> Blocks { get; }

    internal static Nc1Document Create(byte[] data) => Nc1Reader.Read(data, []);
}
