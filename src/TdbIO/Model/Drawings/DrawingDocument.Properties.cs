using TdbIO.Internal;

namespace TdbIO;

public sealed partial class DrawingDocument
{
    private const int NumericPropertyLinkSectionOrdinal = 18;
    private const int NumericPropertySectionOrdinal = 19;
    private const int TextPropertyLinkSectionOrdinal = 20;
    private const int TextPropertySectionOrdinal = 21;
    /// <summary>Reads the stored links to numeric properties in file order.</summary>
    /// <returns>Links whose property IDs refer to <see cref="ReadNumericProperties"/> within this drawing.</returns>
    /// <exception cref="InvalidDataException">A section through the numeric property link section is malformed.</exception>
    public IEnumerable<DrawingPropertyLink> ReadNumericPropertyLinks() =>
        ReadPropertyLinks(NumericPropertyLinkSectionOrdinal, "numeric property link");

    /// <summary>Reads the stored links to text properties in file order.</summary>
    /// <returns>Links whose property IDs refer to <see cref="ReadTextProperties"/> within this drawing.</returns>
    /// <exception cref="InvalidDataException">A section through the text property link section is malformed.</exception>
    public IEnumerable<DrawingPropertyLink> ReadTextPropertyLinks() =>
        ReadPropertyLinks(TextPropertyLinkSectionOrdinal, "text property link");

    /// <summary>Reads the object ID counter stored in the numeric property <c>gr_next_object_id</c>.</summary>
    /// <returns>The stored counter, or <c>null</c> when the property is absent.</returns>
    /// <exception cref="InvalidDataException">The numeric property section is malformed, the counter is repeated,
    /// or its value is outside the unsigned 32-bit integer domain.</exception>
    public uint? ReadNextObjectId() =>
        DrawingPropertyReader.ReadNextObjectId(ReadNumericProperties());

    /// <summary>Reads the numeric properties in file order.</summary>
    /// <returns>The properties from the numeric property section, validated during enumeration.</returns>
    /// <exception cref="InvalidDataException">A section through the numeric property section or one of its properties is malformed.</exception>
    public IEnumerable<DrawingNumericProperty> ReadNumericProperties() =>
        ReadDrawingRowOffsets(NumericPropertySectionOrdinal, DrawingPropertyReader.NumericPropertyRowSize, "property")
            .Select(row => DrawingPropertyReader.ReadNumeric(_payload, row));

    /// <summary>Reads the text properties in file order.</summary>
    /// <returns>The properties from the text property section, validated during enumeration.</returns>
    /// <exception cref="InvalidDataException">A section through the text property section or one of its properties is malformed.</exception>
    public IEnumerable<DrawingTextProperty> ReadTextProperties() =>
        ReadDrawingRowOffsets(TextPropertySectionOrdinal, DrawingPropertyReader.TextPropertyRowSize, "property")
            .Select(row => DrawingPropertyReader.ReadText(_payload, row, _textEncoding));

    private IEnumerable<DrawingPropertyLink> ReadPropertyLinks(int ordinal, string name) =>
        ReadDrawingRowOffsets(ordinal, DrawingPropertyReader.PropertyLinkRowSize, name)
            .Select(row => DrawingPropertyReader.ReadLink(_payload, row));
}
