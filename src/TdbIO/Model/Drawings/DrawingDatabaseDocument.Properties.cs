using TdbIO.Internal;

namespace TdbIO;

public sealed partial class DrawingDatabaseDocument
{
    private const int NumericPropertyLinkSectionOrdinal = 20;
    private const int NumericPropertySectionOrdinal = 21;
    private const int TextPropertyLinkSectionOrdinal = 22;
    private const int TextPropertySectionOrdinal = 23;

    /// <summary>Reads the stored links to numeric properties in file order.</summary>
    /// <exception cref="InvalidDataException">The numeric property link section is malformed.</exception>
    public IEnumerable<DrawingPropertyLink> ReadNumericPropertyLinks() =>
        ReadDrawingRowOffsets(NumericPropertyLinkSectionOrdinal, DrawingPropertyReader.PropertyLinkRowSize,
            "numeric property link").Select(row => DrawingPropertyReader.ReadLink(Payload.Span, row));

    /// <summary>Reads the stored links to text properties in file order.</summary>
    /// <exception cref="InvalidDataException">The text property link section is malformed.</exception>
    public IEnumerable<DrawingPropertyLink> ReadTextPropertyLinks() =>
        ReadDrawingRowOffsets(TextPropertyLinkSectionOrdinal, DrawingPropertyReader.PropertyLinkRowSize,
            "text property link").Select(row => DrawingPropertyReader.ReadLink(Payload.Span, row));

    /// <summary>Reads the numeric properties in file order.</summary>
    /// <exception cref="InvalidDataException">The numeric property section or one of its properties is malformed.</exception>
    public IEnumerable<DrawingNumericProperty> ReadNumericProperties() =>
        ReadDrawingRowOffsets(NumericPropertySectionOrdinal, DrawingPropertyReader.NumericPropertyRowSize, "property")
            .Select(row => DrawingPropertyReader.ReadNumeric(Payload.Span, row));

    /// <summary>Reads the text properties in file order.</summary>
    /// <exception cref="InvalidDataException">The text property section or one of its properties is malformed.</exception>
    public IEnumerable<DrawingTextProperty> ReadTextProperties() =>
        ReadDrawingRowOffsets(TextPropertySectionOrdinal, DrawingPropertyReader.TextPropertyRowSize, "property")
            .Select(row => DrawingPropertyReader.ReadText(Payload.Span, row, _textEncoding));

    /// <summary>Reads the saved <c>gr_next_object_id</c> counter, or null when it is absent.</summary>
    /// <exception cref="InvalidDataException">The counter is repeated, malformed or out of range.</exception>
    public uint? ReadNextObjectId() => DrawingPropertyReader.ReadNextObjectId(ReadNumericProperties());

    /// <summary>Reads the saved property presets assigned to views in text property link order.</summary>
    /// <exception cref="InvalidDataException">A property or view has ambiguous identifiers, a link has no target,
    /// or a source table is malformed.</exception>
    public IEnumerable<DrawingViewPropertyPreset> ReadViewPropertyPresets() =>
        DrawingPropertyReader.ReadViewPresets(ReadTextProperties(), ReadViews(), ReadTextPropertyLinks());
}
