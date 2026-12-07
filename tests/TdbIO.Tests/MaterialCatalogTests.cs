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

    [Fact]
    public void ReadsPropertiesDefinitionsAndLabelsWithTheirStoredKeys()
    {
        byte[] data = BuildPayload([Grade(1, "GRADE", "ALIAS")],
            [IntegerProperty("GRADE", "OPTION", int.MinValue)],
            [NumberProperty("GRADE", "STRENGTH", 587.25), NumberProperty("GRADE", "STRENGTH", 555.125),
                NumberProperty("NO GRADE", "STRENGTH", 600.5)],
            [Definition(8, "STRENGTH", "strength_label"), Definition(9, "OPTION", "Design option")],
            [Label(10, "strength_label", "Rated strength")]);
        using var stream = new MemoryStream(Gzip(data));
        var catalog = Assert.IsType<MaterialCatalogDocument>(TdbFile.Open(stream));

        Assert.Equal([1, 1, 3, 0, 2, 1], catalog.Sections.Select(section => section.RowCount));
        Assert.Equal(new(201, "GRADE", "OPTION", int.MinValue, true), catalog.Properties[0]);
        Assert.Equal(new(278, "GRADE", "STRENGTH", 587.25, false), catalog.Properties[1]);
        Assert.Equal([int.MinValue, 587.25, 555.125], catalog.GetProperties("GRADE").Select(property => property.Value));
        Assert.Empty(catalog.GetProperties("ALIAS"));
        Assert.Equal(600.5, Assert.Single(catalog.GetProperties("NO GRADE")).Value);
        Assert.Null(catalog.FindGrade("NO GRADE"));
        Assert.Equal("strength_label", catalog.FindPropertyDefinition("STRENGTH")?.Label);
        Assert.Equal("Rated strength", catalog.FindLabel("strength_label")?.Text);
        Assert.Equal("Design option", catalog.FindPropertyDefinition("OPTION")?.Label);
        Assert.Null(catalog.FindLabel("Design option"));

        using var json = JsonDocument.Parse(catalog.ToJson());
        Assert.Equal(int.MinValue, json.RootElement.GetProperty("properties")[0].GetProperty("value").GetInt32());
        Assert.False(json.RootElement.GetProperty("properties")[1].GetProperty("isInteger").GetBoolean());
        Assert.Equal(587.25, json.RootElement.GetProperty("properties")[1].GetProperty("value").GetDouble());
        Assert.Equal("strength_label", json.RootElement.GetProperty("propertyDefinitions")[0].GetProperty("label").GetString());
        Assert.Equal("Rated strength", json.RootElement.GetProperty("labels")[0].GetProperty("text").GetString());
    }

    [Fact]
    public void RepeatedDefinitionsAndLabelsRemainAvailableWithoutResolvingAnAmbiguousKey()
    {
        byte[] data = BuildPayload([], [], [],
            [Definition(1, "PROPERTY", "label_key"), Definition(2, "PROPERTY", "label_key")],
            [Label(3, "label_key", "First"), Label(4, "label_key", "Second")]);
        using var stream = new MemoryStream(Gzip(data));
        var catalog = Assert.IsType<MaterialCatalogDocument>(TdbFile.Open(stream));
        Assert.Equal(2, catalog.PropertyDefinitions.Count);
        Assert.Equal(2, catalog.Labels.Count);
        Assert.Null(catalog.FindPropertyDefinition("PROPERTY"));
        Assert.Null(catalog.FindLabel("label_key"));
        Assert.Null(catalog.FindLabel("missing"));
    }

    [Fact]
    public void RejectsNonfiniteAdditionalPropertyValuesAtTheStoredOffset()
    {
        byte[] data = BuildPayload([], [], [NumberProperty("GRADE", "PROPERTY", double.PositiveInfinity)], [], []);
        using var stream = new MemoryStream(Gzip(data));
        Assert.Equal(93, Assert.Throws<InvalidDataException>(() => TdbFile.Open(stream)).Offset);
    }

    internal static byte[] Payload(params byte[][] grades) => BuildPayload(grades, [], [], [], []);

    private static byte[] BuildPayload(byte[][] grades, byte[][] integers, byte[][] numbers, byte[][] definitions,
        byte[][] labels)
    {
        using var stream = new MemoryStream();
        stream.Write(Le32(3));
        WriteSection(180, grades);
        WriteSection(68, integers);
        WriteSection(72, numbers);
        WriteSection(320, []);
        WriteSection(536, definitions);
        WriteSection(296, labels);
        return stream.ToArray();

        void WriteSection(int width, byte[][] rows)
        {
            stream.Write(Le32(rows.Length));
            stream.Write(Le32(width));
            foreach (var row in rows)
            {
                stream.WriteByte(4);
                stream.Write(row);
            }
        }
    }

    private static byte[] IntegerProperty(string grade, string name, int value)
    {
        var body = new byte[68];
        Ascii(grade).CopyTo(body, 0);
        Ascii(name).CopyTo(body, 32);
        BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(64), value);
        return body;
    }

    private static byte[] NumberProperty(string grade, string name, double value)
    {
        var body = new byte[72];
        Ascii(grade).CopyTo(body, 0);
        Ascii(name).CopyTo(body, 32);
        BinaryPrimitives.WriteDoubleLittleEndian(body.AsSpan(64), value);
        return body;
    }

    private static byte[] Definition(int id, string name, string label)
    {
        var body = new byte[536];
        Le32(id).CopyTo(body, 0);
        Ascii(name).CopyTo(body, 16);
        Ascii(label).CopyTo(body, 272);
        return body;
    }

    private static byte[] Label(int id, string key, string text)
    {
        var body = new byte[296];
        Le32(id).CopyTo(body, 0);
        Ascii(key).CopyTo(body, 4);
        Ascii(text).CopyTo(body, 36);
        return body;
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
