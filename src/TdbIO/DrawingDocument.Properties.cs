using System.Text;
using TdbIO.Internal;

namespace TdbIO;

public sealed partial class DrawingDocument
{
    private const int NumericPropertySectionOrdinal = 19;
    private const int TextPropertySectionOrdinal = 21;
    private const int PropertyNameLength = 21;
    private const int TextPropertyValueLength = 81;
    private const int NumericNameOffset = 1 + 2 * sizeof(uint) + sizeof(double);
    private const int TextNameOffset = 1 + 2 * sizeof(uint);
    private const int TextValueOffset = TextNameOffset + PropertyNameLength;
    private const int NumericRowLength = NumericNameOffset + PropertyNameLength;
    private const int TextRowLength = TextValueOffset + TextPropertyValueLength;

    private static readonly Encoding PropertyAscii = Encoding.GetEncoding(
        "us-ascii", EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);

    /// <summary>Reads the numeric properties in file order.</summary>
    /// <returns>The properties from the numeric property section, validated during enumeration.</returns>
    /// <exception cref="InvalidDataException">A section through the numeric property section or one of its properties is malformed.</exception>
    public IEnumerable<DrawingNumericProperty> ReadNumericProperties()
    {
        DrawingSection section = ReadPropertySection(NumericPropertySectionOrdinal, NumericRowLength - 1);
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
        DrawingSection section = ReadPropertySection(TextPropertySectionOrdinal, TextRowLength - 1);
        Encoding valueEncoding = _textEncoding ?? PropertyAscii;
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

    private DrawingSection ReadPropertySection(int ordinal, uint rowSize)
    {
        DrawingSection section = ReadSections().Skip(ordinal).FirstOrDefault();
        if (section.RowSize == 0) throw FormatError.At("drawing property section is missing", _payload.Length);
        if (section.RowSize != rowSize)
            throw FormatError.At("unexpected drawing property section row size", section.Offset + sizeof(uint));
        return section;
    }

    private string ReadPropertyName(long offset)
    {
        string name = Bytes.Text(_payload, offset, PropertyNameLength, PropertyAscii);
        if (name.Length == 0) throw FormatError.At("drawing property name is empty", offset);
        return name;
    }
}
