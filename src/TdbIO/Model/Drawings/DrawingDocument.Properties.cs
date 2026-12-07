using System.Text;
using TdbIO.Internal;

namespace TdbIO;

public sealed partial class DrawingDocument
{
    private const int NumericPropertyLinkSectionOrdinal = 18;
    private const int NumericPropertySectionOrdinal = 19;
    private const int TextPropertyLinkSectionOrdinal = 20;
    private const int TextPropertySectionOrdinal = 21;
    private const int PropertyLinkRowLength = 1 + 3 * sizeof(uint);
    private const int PropertyNameLength = 21;
    private const int TextPropertyValueLength = 81;
    private const int NumericNameOffset = 1 + 2 * sizeof(uint) + sizeof(double);
    private const int TextNameOffset = 1 + 2 * sizeof(uint);
    private const int TextValueOffset = TextNameOffset + PropertyNameLength;
    private const int NumericRowLength = NumericNameOffset + PropertyNameLength;
    private const int TextRowLength = TextValueOffset + TextPropertyValueLength;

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
    public uint? ReadNextObjectId()
    {
        uint? counter = null;
        foreach (var property in ReadNumericProperties())
        {
            if (property.Name != "gr_next_object_id")
                continue;

            if (counter.HasValue)
                throw FormatError.At("repeated drawing object ID counter", property.Offset + NumericNameOffset);
            double value = property.Value;
            if (value is not (>= 0 and <= uint.MaxValue) || value != Math.Truncate(value))
                throw FormatError.At("invalid drawing object ID counter", property.Offset + 1 + 2 * sizeof(uint));

            counter = (uint)value;
        }
        return counter;
    }

    /// <summary>Reads the numeric properties in file order.</summary>
    /// <returns>The properties from the numeric property section, validated during enumeration.</returns>
    /// <exception cref="InvalidDataException">A section through the numeric property section or one of its properties is malformed.</exception>
    public IEnumerable<DrawingNumericProperty> ReadNumericProperties()
    {
        DrawingSection section = ReadSection(NumericPropertySectionOrdinal, NumericRowLength - 1, "property");
        long start = section.Offset + SectionHeaderLength;
        for (int offset = 0; offset < section.Rows.Length; offset += NumericRowLength)
        {
            long row = start + offset;
            uint type = Bytes.U32(_payload, row + 1 + sizeof(uint));
            if (type is not (0 or 1)) throw FormatError.At("unexpected drawing numeric property type", row + 1 + sizeof(uint));

            yield return new DrawingNumericProperty(row, Bytes.U32(_payload, row + 1), type,
                ReadPropertyName(row + NumericNameOffset), Bytes.F64(_payload, row + 1 + 2 * sizeof(uint)));
        }
    }

    /// <summary>Reads the text properties in file order.</summary>
    /// <returns>The properties from the text property section, validated during enumeration.</returns>
    /// <exception cref="InvalidDataException">A section through the text property section or one of its properties is malformed.</exception>
    public IEnumerable<DrawingTextProperty> ReadTextProperties()
    {
        DrawingSection section = ReadSection(TextPropertySectionOrdinal, TextRowLength - 1, "property");
        Encoding valueEncoding = _textEncoding ?? TextDecoding.StrictAscii;
        long start = section.Offset + SectionHeaderLength;
        for (int offset = 0; offset < section.Rows.Length; offset += TextRowLength)
        {
            long row = start + offset;
            if (Bytes.U32(_payload, row + 1 + sizeof(uint)) != 2)
                throw FormatError.At("unexpected drawing text property type", row + 1 + sizeof(uint));

            yield return new DrawingTextProperty(row, Bytes.U32(_payload, row + 1), ReadPropertyName(row + TextNameOffset),
                Bytes.Text(_payload, row + TextValueOffset, TextPropertyValueLength, valueEncoding));
        }
    }

    private IEnumerable<DrawingPropertyLink> ReadPropertyLinks(int ordinal, string name)
    {
        DrawingSection section = ReadSection(ordinal, PropertyLinkRowLength - 1, name);
        long start = section.Offset + SectionHeaderLength;
        for (int offset = 0; offset < section.Rows.Length; offset += PropertyLinkRowLength)
        {
            long row = start + offset;
            yield return new DrawingPropertyLink(row, Bytes.U32(_payload, row + 1),
                Bytes.U32(_payload, row + 5), Bytes.U32(_payload, row + 9));
        }
    }

    private string ReadPropertyName(long offset)
    {
        string name = Bytes.Text(_payload, offset, PropertyNameLength, TextDecoding.StrictAscii);
        if (name.Length == 0) throw FormatError.At("drawing property name is empty", offset);
        return name;
    }
}
