using System.Text;

namespace TdbIO.Internal;

internal static class MaterialCatalogReader
{
    internal const int Version = 3;
    private const int GradeWidth = 180;
    private const int IntegerPropertyWidth = 68;
    private const int NumberPropertyWidth = 72;
    private const int DefinitionWidth = 536;
    private const int LabelWidth = 296;
    private static ReadOnlySpan<int> SectionWidths =>
        [GradeWidth, IntegerPropertyWidth, NumberPropertyWidth, 320, DefinitionWidth, LabelWidth];

    internal static bool HasHeader(ReadOnlySpan<byte> data) =>
        data.Length >= 12 && Bytes.I32(data, 0) == Version && Bytes.I32(data, 8) == GradeWidth;

    internal static (MaterialCatalogSection[] Sections, MaterialCatalogGrade[] Grades, MaterialCatalogProperty[] Properties,
        MaterialCatalogPropertyDefinition[] PropertyDefinitions, MaterialCatalogLabel[] Labels) Read(byte[] data, Encoding? encoding)
    {
        var sections = new MaterialCatalogSection[SectionWidths.Length];
        int at = sizeof(int);
        for (int i = 0; i < sections.Length; i++)
        {
            int width = SectionWidths[i];
            var (count, rows) = CatalogSectionReader.Read(data, at, width, "material catalog");
            sections[i] = new(at, count, width, rows);
            at += 8 + rows.Length;
        }
        if (at != data.Length)
            throw FormatError.At("unexpected data after the material catalog", at);

        MaterialCatalogSection gradeSection = sections[0];
        var grades = new MaterialCatalogGrade[gradeSection.RowCount];
        for (int i = 0; i < grades.Length; i++)
        {
            int offset = gradeSection.Offset + 8 + i * (GradeWidth + 1);
            int body = offset + 1;
            grades[i] = new(offset, Bytes.I32(data, body), Bytes.Text(data, body + 4, 32, encoding),
                Bytes.Text(data, body + 36, 32, encoding), Bytes.Text(data, body + 68, 32, encoding),
                Bytes.Text(data, body + 100, 32, encoding), ReadNumber(data, body + 136),
                ReadNumber(data, body + 144), ReadNumber(data, body + 152), ReadNumber(data, body + 160),
                ReadNumber(data, body + 168), Bytes.I32(data, body + 176));
        }

        var properties = new MaterialCatalogProperty[sections[1].RowCount + sections[2].RowCount];
        ReadProperties(data, sections[1], encoding, properties.AsSpan(0, sections[1].RowCount));
        ReadProperties(data, sections[2], encoding, properties.AsSpan(sections[1].RowCount));

        MaterialCatalogSection definitionSection = sections[4];
        var definitions = new MaterialCatalogPropertyDefinition[definitionSection.RowCount];
        for (int i = 0; i < definitions.Length; i++)
        {
            int offset = definitionSection.Offset + 8 + i * (DefinitionWidth + 1);
            int body = offset + 1;
            definitions[i] = new(offset, Bytes.I32(data, body), Bytes.Text(data, body + 16, 256, encoding),
                Bytes.Text(data, body + 272, 256, encoding));
        }

        MaterialCatalogSection labelSection = sections[5];
        var labels = new MaterialCatalogLabel[labelSection.RowCount];
        for (int i = 0; i < labels.Length; i++)
        {
            int offset = labelSection.Offset + 8 + i * (LabelWidth + 1);
            int body = offset + 1;
            labels[i] = new(offset, Bytes.I32(data, body), Bytes.Text(data, body + 4, 32, encoding),
                Bytes.Text(data, body + 36, 256, encoding));
        }

        return (sections, grades, properties, definitions, labels);
    }

    private static void ReadProperties(byte[] data, MaterialCatalogSection section, Encoding? encoding,
        Span<MaterialCatalogProperty> properties)
    {
        bool isInteger = section.RowSize == IntegerPropertyWidth;
        for (int i = 0; i < properties.Length; i++)
        {
            int offset = section.Offset + 8 + i * (section.RowSize + 1);
            int body = offset + 1;
            double value = isInteger ? Bytes.I32(data, body + 64) : ReadNumber(data, body + 64);
            properties[i] = new(offset, Bytes.Text(data, body, 32, encoding), Bytes.Text(data, body + 32, 32, encoding),
                value, isInteger);
        }
    }

    private static double ReadNumber(byte[] data, int offset)
    {
        double number = Bytes.F64(data, offset);
        if (!double.IsFinite(number))
            throw FormatError.At("material catalog property must be finite", offset);
        return number;
    }
}
