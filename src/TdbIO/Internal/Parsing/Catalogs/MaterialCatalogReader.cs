using System.Text;

namespace TdbIO.Internal;

internal static class MaterialCatalogReader
{
    internal const int Version = 3;
    private const int GradeWidth = 180;
    private static ReadOnlySpan<int> SectionWidths => [GradeWidth, 68, 72, 320, 536, 296];

    internal static bool HasHeader(ReadOnlySpan<byte> data) =>
        data.Length >= 12 && Bytes.I32(data, 0) == Version && Bytes.I32(data, 8) == GradeWidth;

    internal static (MaterialCatalogSection[] Sections, MaterialCatalogGrade[] Grades) Read(byte[] data, Encoding? encoding)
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

        return (sections, grades);
    }

    private static double ReadNumber(byte[] data, int offset)
    {
        double number = Bytes.F64(data, offset);
        if (!double.IsFinite(number))
            throw FormatError.At("material catalog property must be finite", offset);
        return number;
    }
}
