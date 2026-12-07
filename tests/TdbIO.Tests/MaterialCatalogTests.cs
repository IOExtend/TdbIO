using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public sealed class MaterialCatalogTests
{
    [Fact]
    public void ReadsTheGradeAndItsPropertiesFromAGzipCatalog()
    {
        byte[] payload = Payload(Grade(2, "Béton spécial", "Special concrete"));
        byte[] compressed = Gzip(payload);
        using var stream = new MemoryStream(compressed);

        Assert.Equal(TdbFileKind.MaterialCatalog, TdbFile.DetectKind(stream, "renamed.bin"));
        Assert.Equal(TdbFileKind.Unknown, TdbFile.DetectKind(new MemoryStream(payload), "matdb.bin"));
        var catalog = Assert.IsType<MaterialCatalogDocument>(TdbFile.Open(stream, options: new() { TextEncoding = Encoding.Latin1 }));
        Assert.Equal(3, catalog.Version);
        Assert.Equal(payload, catalog.Payload.ToArray());
        Assert.Equal([180, 68, 72, 320, 536, 296], catalog.Sections.Select(section => section.RowSize));
        Assert.Equal([1, 0, 0, 0, 0, 0], catalog.Sections.Select(section => section.RowCount));
        Assert.Equal(payload.AsSpan(12, 181).ToArray(), catalog.Sections[0].EncodedRows.ToArray());
        var grade = Assert.Single(catalog.Grades);
        Assert.Equal(new(12, 2, "Béton spécial", "Special concrete", "", "", 2380.5, 2475, 31e9, 0.18, 9.5e-6, 7), grade);
        Assert.Equal(MaterialCatalogType.Concrete, grade.MaterialType);
        Assert.Equal(grade, catalog.FindGrade("Béton spécial"));
        Assert.Equal(grade, catalog.FindGrade("Special concrete"));
        Assert.Null(catalog.FindGrade("special concrete"));
        Assert.Null(catalog.FindGrade(""));
    }

    [Fact]
    public void PreservesUnknownTypeAndResolvesOnlyUniqueNames()
    {
        using var stream = new MemoryStream(Gzip(Payload(Grade(42, "A", "A", "Shared"),
            Grade(6, "B", "Shared"), Grade(5, "C", "Unique", "Unique"))));
        var catalog = Assert.IsType<MaterialCatalogDocument>(TdbFile.Open(stream));

        Assert.Equal(MaterialCatalogType.Unknown, catalog.Grades[0].MaterialType);
        Assert.Equal(42, catalog.Grades[0].TypeCode);
        Assert.Equal(catalog.Grades[0], catalog.FindGrade("A"));
        Assert.Equal(catalog.Grades[2], catalog.FindGrade("Unique"));
        Assert.Null(catalog.FindGrade("Shared"));
        Assert.Null(catalog.FindGrade("Missing"));
    }

    [Fact]
    public void ExportsDecodedGradesAndSectionHeaders()
    {
        using var input = new MemoryStream(Gzip(Payload(Grade(3, "GRADE", "ALT"))));
        var catalog = Assert.IsType<MaterialCatalogDocument>(TdbFile.Open(input));
        using var output = new MemoryStream();
        catalog.WriteJson(output);
        Assert.True(output.CanWrite);

        using var json = JsonDocument.Parse(output.ToArray());
        var grade = json.RootElement.GetProperty("grades")[0];
        Assert.Equal("MaterialCatalog", json.RootElement.GetProperty("kind").GetString());
        Assert.Equal("Reinforcement", grade.GetProperty("materialType").GetString());
        Assert.Equal("ALT", grade.GetProperty("aliases")[0].GetString());
        Assert.Equal(2475, grade.GetProperty("plateDensity").GetDouble());
        Assert.Equal(12, grade.GetProperty("offset").GetInt32());
    }

    [Theory]
    [InlineData(-1, "negative material catalog row count")]
    [InlineData(int.MaxValue, "material catalog section runs past the end")]
    public void RejectsInvalidSectionCounts(int count, string message)
    {
        byte[] data = Payload(Grade(1, "A"));
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(4), count);
        using var stream = new MemoryStream(Gzip(data));
        Assert.Contains(message, Assert.Throws<InvalidDataException>(() => TdbFile.Open(stream)).Message);
    }

    [Fact]
    public void RejectsBadMarkersNonfinitePropertiesAndTrailingBytes()
    {
        byte[] data = Payload(Grade(1, "A"));
        using var trailer = new MemoryStream(Gzip([.. data, 0]));
        Assert.Contains("unexpected data after", Assert.Throws<InvalidDataException>(() => TdbFile.Open(trailer)).Message);

        BinaryPrimitives.WriteDoubleLittleEndian(data.AsSpan(13 + 144), double.NaN);
        using var nonfinite = new MemoryStream(Gzip(data));
        Assert.Equal(157, Assert.Throws<InvalidDataException>(() => TdbFile.Open(nonfinite)).Offset);

        data[12] = 0x0C;
        using var badMarker = new MemoryStream(Gzip(data));
        Assert.Equal(12, Assert.Throws<InvalidDataException>(() => TdbFile.Open(badMarker)).Offset);
    }

    internal static byte[] Payload(params byte[][] grades)
    {
        using var stream = new MemoryStream();
        stream.Write(Le32(3));
        stream.Write(Le32(grades.Length));
        stream.Write(Le32(180));
        foreach (byte[] grade in grades)
        {
            stream.WriteByte(4);
            stream.Write(grade);
        }
        foreach (int width in new[] { 68, 72, 320, 536, 296 })
        {
            stream.Write(Le32(0));
            stream.Write(Le32(width));
        }
        return stream.ToArray();
    }

    internal static byte[] Grade(int type, string name, string alias1 = "", string alias2 = "")
    {
        var data = new byte[180];
        BinaryPrimitives.WriteInt32LittleEndian(data, type);
        Encoding.Latin1.GetBytes(name).CopyTo(data, 4);
        Encoding.Latin1.GetBytes(alias1).CopyTo(data, 36);
        Encoding.Latin1.GetBytes(alias2).CopyTo(data, 68);
        BinaryPrimitives.WriteDoubleLittleEndian(data.AsSpan(136), 2380.5);
        BinaryPrimitives.WriteDoubleLittleEndian(data.AsSpan(144), 2475);
        BinaryPrimitives.WriteDoubleLittleEndian(data.AsSpan(152), 31e9);
        BinaryPrimitives.WriteDoubleLittleEndian(data.AsSpan(160), 0.18);
        BinaryPrimitives.WriteDoubleLittleEndian(data.AsSpan(168), 9.5e-6);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(176), 7);
        return data;
    }
}
