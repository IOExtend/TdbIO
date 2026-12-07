using System.Buffers.Binary;
using System.Text;
using Xunit;

namespace TdbIO.Tests;

public class NativeBoltCatalogTests
{
    [Fact]
    public void ReadsComponentsAndResolvesScrewsFromAnAssembly()
    {
        byte[] elements = Catalog(116, Element("Long", 1, 60), Element("Nut", 101, 0),
            Element("Short", 1, 40), new byte[116]);
        using var screws = new MemoryStream(elements);
        using var assemblies = new MemoryStream(Catalog(355, Assembly("ASSEMBLY"), Assembly("SECOND")));

        Assert.Equal(TdbFileKind.BoltCatalog, TdbFile.DetectKind(screws));
        Assert.Equal(TdbFileKind.BoltAssemblyCatalog, TdbFile.DetectKind(assemblies));
        var boltCatalog = Assert.IsType<BoltCatalogDocument>(TdbFile.Open(screws));
        var assemblyCatalog = Assert.IsType<BoltAssemblyCatalogDocument>(
            TdbFile.Open(assemblies, options: new() { TextEncoding = Encoding.Latin1 }));

        Assert.True(screws.CanRead);
        Assert.Equal(elements, boltCatalog.Payload.ToArray());
        Assert.Equal("Long", boltCatalog.Elements[0].Name);
        Assert.Equal(0.125, boltCatalog.Elements[0].Weight);
        Assert.Equal(new BoltCatalogParameters(1, 2, 3, 4, 5, 6), boltCatalog.Elements[0].Parameters);
        Assert.Equal(101, boltCatalog.Elements[1].TypeCode);
        Assert.Equal(0, boltCatalog.Elements[3].Diameter);

        var assembly = Assert.IsType<BoltAssemblyDefinition>(assemblyCatalog.FindAssembly("ASSEMBLY"));
        Assert.Equal(new BoltAssemblyDefinition(12, "ASSEMBLY", "GRADE", "SCREW", "NUT-1", "NUT-2",
            "WASHER-1", "WASHER-2", "WASHER-3", "Spécial"), assembly);
        Assert.Equal(368, assemblyCatalog.Assemblies[1].Offset);
        Assert.Null(assemblyCatalog.FindAssembly("assembly"));
        Assert.Equal([60, 40], boltCatalog.FindScrews(assembly.ScrewStandard, 13.1f).Select(row => row.Length));
        Assert.Empty(boltCatalog.FindScrews(assembly.ScrewStandard, float.PositiveInfinity));
    }

    [Fact]
    public void KeepsDuplicateAssemblyRowsWithoutChoosingOne()
    {
        using var stream = new MemoryStream(Catalog(355, Assembly("A"), Assembly("A")));
        var document = Assert.IsType<BoltAssemblyCatalogDocument>(TdbFile.Open(stream));

        Assert.Equal(2, document.Assemblies.Count);
        Assert.Null(document.FindAssembly("A"));
    }

    [Fact]
    public void OpensAnEmptyCatalogAndAppliesTheReadLimit()
    {
        using var stream = new MemoryStream(Catalog(116));
        Assert.Empty(Assert.IsType<BoltCatalogDocument>(TdbFile.Open(stream)).Elements);
        stream.Position = 0;
        Assert.Throws<InvalidDataException>(() => TdbFile.Open(stream, options: new() { MaxUnpackedLength = 11 }));
    }

    [Theory]
    [InlineData(4, -1, 4)]
    [InlineData(4, int.MaxValue, 12)]
    [InlineData(4, 0, 12)]
    [InlineData(12, 0, 12)]
    [InlineData(101, 0x7F800000, 101)]
    public void ReportsMalformedCatalogsWithTheSourceOffset(int offset, int value, long errorOffset)
    {
        byte[] bytes = Catalog(116, Element("Screw", 1, 50));
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(offset), value);
        using var stream = new MemoryStream(bytes);

        var error = Assert.Throws<InvalidDataException>(() => TdbFile.Open(stream));
        Assert.Equal(errorOffset, error.Data["Offset"]);
    }

    internal static byte[] Catalog(int width, params byte[][] rows)
    {
        using var output = new MemoryStream();
        using var writer = new BinaryWriter(output);
        writer.Write(3);
        writer.Write(rows.Length);
        writer.Write(width);
        foreach (byte[] row in rows)
        {
            Assert.Equal(width, row.Length);
            writer.Write((byte)4);
            writer.Write(row);
        }
        return output.ToArray();
    }

    internal static byte[] Element(string name, int type, float length)
    {
        var row = new byte[116];
        Encoding.UTF8.GetBytes(name, row);
        Encoding.ASCII.GetBytes("SCREW", row.AsSpan(52));
        BinaryPrimitives.WriteSingleLittleEndian(row.AsSpan(44), 13.1f);
        BinaryPrimitives.WriteSingleLittleEndian(row.AsSpan(48), length);
        BinaryPrimitives.WriteInt32LittleEndian(row.AsSpan(80), type);
        BinaryPrimitives.WriteSingleLittleEndian(row.AsSpan(88), 0.125f);
        for (int i = 0; i < 6; i++)
            BinaryPrimitives.WriteSingleLittleEndian(row.AsSpan(92 + i * 4), i + 1);
        return row;
    }

    internal static byte[] Assembly(string standard)
    {
        var row = new byte[355];
        Encoding.ASCII.GetBytes(standard, row);
        Encoding.ASCII.GetBytes("GRADE", row.AsSpan(31));
        Encoding.ASCII.GetBytes("SCREW", row.AsSpan(57));
        Encoding.ASCII.GetBytes("NUT-1", row.AsSpan(83));
        Encoding.ASCII.GetBytes("NUT-2", row.AsSpan(109));
        Encoding.ASCII.GetBytes("WASHER-1", row.AsSpan(135));
        Encoding.ASCII.GetBytes("WASHER-2", row.AsSpan(161));
        Encoding.ASCII.GetBytes("WASHER-3", row.AsSpan(187));
        Encoding.Latin1.GetBytes("Spécial", row.AsSpan(298));
        return row;
    }
}
