using System.Text;

namespace TdbIO.Internal;

internal static class BoltCatalogReader
{
    internal const int Version = 3;
    private const int SectionOffset = sizeof(int);
    private const int RowsOffset = SectionOffset + 2 * sizeof(int);
    private const int ElementWidth = 116;
    private const int AssemblyWidth = 355;

    internal static TdbFileKind Detect(ReadOnlySpan<byte> head)
    {
        if (head.Length < RowsOffset || Bytes.I32(head, 0) != Version)
            return TdbFileKind.Unknown;

        return Bytes.I32(head, SectionOffset + sizeof(int)) switch
        {
            ElementWidth => TdbFileKind.BoltCatalog,
            AssemblyWidth => TdbFileKind.BoltAssemblyCatalog,
            _ => TdbFileKind.Unknown,
        };
    }

    internal static BoltCatalogElement[] ReadElements(byte[] data, Encoding? encoding)
    {
        int count = ReadCount(data, ElementWidth, "bolt catalog");
        var elements = new BoltCatalogElement[count];
        for (int i = 0; i < count; i++)
        {
            int body = RowsOffset + i * (ElementWidth + 1) + 1;
            var parameters = new BoltCatalogParameters(
                Number(data, body + 92), Number(data, body + 96), Number(data, body + 100),
                Number(data, body + 104), Number(data, body + 108), Number(data, body + 112));
            elements[i] = new(Bytes.Text(data, body, 44, encoding), Bytes.Text(data, body + 52, 28, encoding),
                Number(data, body + 44), Number(data, body + 48), Bytes.I32(data, body + 80),
                Number(data, body + 88), parameters);
        }
        return elements;
    }

    internal static BoltAssemblyDefinition[] ReadAssemblies(byte[] data, Encoding? encoding)
    {
        int count = ReadCount(data, AssemblyWidth, "bolt assembly catalog");
        var assemblies = new BoltAssemblyDefinition[count];
        for (int i = 0; i < count; i++)
        {
            int offset = RowsOffset + i * (AssemblyWidth + 1);
            int body = offset + 1;
            assemblies[i] = new(offset, Bytes.Text(data, body, 31, encoding),
                Bytes.Text(data, body + 31, 26, encoding), Bytes.Text(data, body + 57, 26, encoding),
                Bytes.Text(data, body + 83, 26, encoding), Bytes.Text(data, body + 109, 26, encoding),
                Bytes.Text(data, body + 135, 26, encoding), Bytes.Text(data, body + 161, 26, encoding),
                Bytes.Text(data, body + 187, 26, encoding), Bytes.Text(data, body + 298, 27, encoding));
        }
        return assemblies;
    }

    private static int ReadCount(byte[] data, int width, string catalog)
    {
        var (count, rows) = CatalogSectionReader.Read(data, SectionOffset, width, catalog);
        int end = RowsOffset + rows.Length;
        if (end != data.Length)
            throw FormatError.At($"unexpected data after the {catalog}", end);
        return count;
    }

    private static float Number(byte[] data, int offset)
    {
        float value = Bytes.F32(data, offset);
        if (!float.IsFinite(value))
            throw FormatError.At("bolt catalog number must be finite", offset);
        return value;
    }
}
