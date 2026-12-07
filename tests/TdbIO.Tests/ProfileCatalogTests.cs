using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public sealed class ProfileCatalogTests
{
    [Theory]
    [InlineData(false, false, false, true)]
    [InlineData(true, false, false, false)]
    [InlineData(false, true, false, false)]
    [InlineData(false, false, true, false)]
    public void ReadsFixedOutlineWithAConsecutiveOuterRingAndTangentCircularHole(
        bool missingPoint, bool openCircle, bool repeatedDefinition, bool supported)
    {
        using var stream = new MemoryStream(Gzip(CatalogOutlinePayload(missingPoint, openCircle, repeatedDefinition)));
        var catalog = Assert.IsType<ProfileCatalogDocument>(TdbFile.Open(stream));
        Assert.False(catalog.TryGetOutline(OutlineProfileName.ToLowerInvariant(), out _));
        Assert.Equal(supported, catalog.TryGetOutline(OutlineProfileName, out var section));
        if (!supported)
        {
            Assert.Null(section);
            return;
        }

        Assert.NotNull(section);
        Assert.Equal(new ProfileCatalogDimensions(60, 80), section.Dimensions);
        Assert.Equal([new(-40, -30), new(40, -30), new(40, 15), new(25, 30), new(-40, 30)], section.Boundary);
        Assert.Equal(new ProfileCatalogCircle(new(6, -6), 8), Assert.Single(section.Holes));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReadsTwoArcLoopsUsingTheOutlineExtentsWhenSizePropertiesAreAbsent(bool circularOuter)
    {
        using var stream = new MemoryStream(Gzip(CenteredOutlinePayload(circularOuter)));
        var catalog = Assert.IsType<ProfileCatalogDocument>(TdbFile.Open(stream));

        Assert.False(catalog.TryGetDimensions(CenteredOutlineProfileName, out _));
        Assert.True(catalog.TryGetOutline(CenteredOutlineProfileName, out var outline));
        Assert.Equal(new ProfileCatalogDimensions(circularOuter ? 40 : 30, 40), outline.Dimensions);
        Assert.Equal(circularOuter ? new ProfileCatalogCircle(default, 20) : null, outline.OuterCircle);
        Assert.Equal(new ProfileCatalogCircle(default, 8), Assert.Single(outline.Holes));
    }

    [Fact]
    public void RejectsArcLoopsWhoseOppositePointsDisagree()
    {
        using var stream = new MemoryStream(Gzip(CenteredOutlinePayload(mismatchedArc: true)));
        var catalog = Assert.IsType<ProfileCatalogDocument>(TdbFile.Open(stream));

        Assert.False(catalog.TryGetOutline(CenteredOutlineProfileName, out _));
    }

    [Fact]
    public void ReadsTheStoredCatalogIndexAndPreservesItsSections()
    {
        byte[] payload = Payload();
        byte[] compressed = Gzip(payload);
        Assert.Equal(TdbFileKind.ProfileCatalog, TdbFile.DetectKind(new MemoryStream(compressed), "renamed.file"));
        Assert.Equal(TdbFileKind.Unknown, TdbFile.DetectKind(new MemoryStream(payload), "profdb.bin"));

        using var source = new MemoryStream(compressed);
        var catalog = Assert.IsType<ProfileCatalogDocument>(TdbFile.Open(source, options: new() { TextEncoding = Encoding.Latin1 }));
        Assert.Equal(10, catalog.Version);
        Assert.Equal(payload, catalog.Payload.ToArray());
        Assert.Equal([7, 6, 5, 4, 3, 2, 1, 0], catalog.Trailer.ToArray());
        Assert.Equal(9, catalog.Sections.Count);
        var index = catalog.Sections[^1];
        Assert.Equal(45, index.RowSize);
        Assert.Equal(3, index.RowCount);
        Assert.Equal(3 * 46, index.EncodedRows.Length);
        Assert.Equal(90, catalog.Profiles[0].Id);
        Assert.Equal(0xFEDC1234u, catalog.Profiles[0].Field8);
        Assert.Equal(13, catalog.Profiles[0].Field12);
        Assert.Null(catalog.Profiles[0].RelatedProfileId);
        Assert.Equal("Section-\u00e9", catalog.Profiles[0].Name);
        Assert.Equal(90, catalog.Profiles[1].RelatedProfileId);
        Assert.Equal(["250", "250"], catalog.Profiles.Skip(1).Select(profile => profile.Name));

        using var output = new MemoryStream();
        catalog.WriteJson(output, indented: true);
        Assert.True(output.CanWrite);
        using JsonDocument json = JsonDocument.Parse(output.ToArray());
        Assert.Equal("ProfileCatalog", json.RootElement.GetProperty("kind").GetString());
        Assert.Equal(index.Offset, json.RootElement.GetProperty("sections")[8].GetProperty("offset").GetInt32());
        Assert.Equal(90, json.RootElement.GetProperty("profiles")[1].GetProperty("relatedProfileId").GetInt32());
        Assert.Equal("250", json.RootElement.GetProperty("profiles")[2].GetProperty("name").GetString());
    }

    [Theory]
    [InlineData(-1, "negative profile catalog row count")]
    [InlineData(int.MaxValue, "profile catalog section runs past the end")]
    public void RejectsMalformedCounts(int rowCount, string message)
    {
        byte[] payload = Payload();
        BinaryPrimitives.WriteInt32LittleEndian(payload.AsSpan(4), rowCount);
        var error = Assert.Throws<InvalidDataException>(() => TdbFile.Open(new MemoryStream(Gzip(payload))));
        Assert.Contains(message, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ReadsPropertyDefinitionsAndOnlyResolvesUniqueTextIds()
    {
        using var source = new MemoryStream(Gzip(CatalogWithTextProperties()));
        var catalog = Assert.IsType<ProfileCatalogDocument>(TdbFile.Open(source, options: new() { TextEncoding = Encoding.Latin1 }));

        int firstValue = catalog.Sections[4].Offset + 8;
        Assert.Equal(new ProfileCatalogTextProperty(firstValue, 90, 3, 1001, 81, "Série"), catalog.TextProperties[0]);
        Assert.Equal(new ProfileCatalogTextProperty(firstValue + 17, 90, 1, 1002, 82, null), catalog.TextProperties[1]);
        Assert.Equal(new ProfileCatalogTextProperty(firstValue + 34, 90, 1, 1003, 83, null), catalog.TextProperties[2]);
        int firstDefinition = catalog.Sections[6].Offset + 8;
        Assert.Equal(new ProfileCatalogPropertyDefinition(firstDefinition, 7, -1, "SERIES", "S", "Libellé", -1, -2),
            Assert.Single(catalog.PropertyDefinitions));

        using var json = JsonDocument.Parse(catalog.ToJson());
        var properties = json.RootElement.GetProperty("textProperties");
        Assert.Equal("Série", properties[0].GetProperty("value").GetString());
        Assert.Equal(82, properties[1].GetProperty("valueId").GetInt32());
        Assert.False(properties[1].TryGetProperty("value", out _));
        Assert.False(properties[2].TryGetProperty("value", out _));
        Assert.Equal(-2, json.RootElement.GetProperty("propertyDefinitions")[0].GetProperty("orderNumber").GetInt32());
    }

    internal static byte[] CatalogWithTextProperties()
    {
        var definition = new byte[560];
        Le32(7).CopyTo(definition, 0);
        Le32(-1).CopyTo(definition, 4);
        Ascii("SERIES").CopyTo(definition, 8);
        Ascii("S").CopyTo(definition, 264);
        Encoding.Latin1.GetBytes("Libellé").CopyTo(definition, 296);
        Le32(-1).CopyTo(definition, 552);
        Le32(-2).CopyTo(definition, 556);
        return ProfileCatalogPayload(
            [CatalogName(90, Ascii("SECTION")), CatalogName(81, Encoding.Latin1.GetBytes("Série")),
                CatalogName(82, Ascii("First")), CatalogName(82, Ascii("Second"))],
            [], [], textProperties: [Text(3, 1001, 81), Text(1, 1002, 82), Text(1, 1003, 83)],
            propertyDefinitions: [Concat([4], definition)]);

        static byte[] Text(int field4, int code, int valueId) =>
            Concat([4], Le32(90), Le32(field4), Le32(code), Le32(valueId));
    }

    [Theory]
    [InlineData(16, "unexpected profile catalog row size")]
    [InlineData(76, "unexpected profile catalog row marker")]
    public void RejectsInvalidSectionFields(int offset, string message)
    {
        byte[] payload = Payload();
        payload[offset] ^= 1;
        var error = Assert.Throws<InvalidDataException>(() => TdbFile.Open(new MemoryStream(Gzip(payload))));
        Assert.Contains(message, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RequiresTheTrailerAtTheEndOfTheCatalog()
    {
        byte[] payload = Payload();
        foreach (byte[] changed in new[] { payload[..^1], Concat(payload, [0]) })
        {
            var error = Assert.Throws<InvalidDataException>(() => TdbFile.Open(new MemoryStream(Gzip(changed))));
            Assert.Contains("profile catalog trailer", error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void ReadsDimensionsFromTheirIdsAndKeepsOtherPropertyValues()
    {
        var catalog = ReadCatalog(CatalogProperty(91, 2, 300), CatalogProperty(91, 3, 175),
            CatalogProperty(90, 17, -25.125, field4: 7, field12: 9),
            CatalogProperty(90, 3, 93), CatalogProperty(90, 2, 202));
        Assert.True(catalog.TryGetDimensions("Section-\u00e9", out var dimensions));
        Assert.Equal(new ProfileCatalogDimensions(202, 93), dimensions);
        Assert.False(catalog.TryGetDimensions("section-\u00e9", out _));
        Assert.False(catalog.TryGetDimensions("250", out _));

        Assert.Equal([2, 3, 17, 3, 2], catalog.Properties.Select(property => property.Code));
        Assert.Equal(-25.125, catalog.Properties[2].Value);
        Assert.Equal(9, catalog.Properties[2].Field12);
        using var json = JsonDocument.Parse(catalog.ToJson());
        var property = json.RootElement.GetProperty("properties")[2];
        Assert.Equal(90, property.GetProperty("profileId").GetInt32());
        Assert.Equal(-25.125, property.GetProperty("value").GetDouble());
    }

    [Theory]
    [InlineData(1, 0, 0, false, false)]
    [InlineData(1, 0, 132, true, false)]
    [InlineData(1, 0, 132, false, true)]
    [InlineData(2, 0, 132, false, false)]
    [InlineData(1, 9, 132, false, false)]
    public void SkipsIncompleteOrAmbiguousDimensions(int field4, int field12, double width, bool duplicate, bool expected)
    {
        var properties = new List<byte[]> { CatalogProperty(90, 2, 202), CatalogProperty(90, 3, width, field4, field12) };
        if (duplicate)
            properties.Add(CatalogProperty(90, 3, width));

        Assert.Equal(expected, ReadCatalog(properties.ToArray()).TryGetDimensions("Section-\u00e9", out _));
    }

    [Theory]
    [InlineData(1, 1001, 0.0, 3166.0, true)]
    [InlineData(1, 1001, 0.14, 3166.0, false)]
    [InlineData(1, 1001, 0.0, 4000.0, false)]
    [InlineData(4, 4001, 0.0, 3166.0, false)]
    public void JoinsFixedDefinitionsAndPropertiesForParallelISections(int family, int shape, double slope, double area, bool resolved)
    {
        using var stream = new MemoryStream(Gzip(ProfileCatalogPayload([CatalogName(5, Ascii("SECTION"))],
            [CatalogProperty(5, 2, 200), CatalogProperty(5, 3, 100), CatalogProperty(5, 4, 6), CatalogProperty(5, 5, 10),
             CatalogProperty(5, 6, 10), CatalogProperty(5, 7, area), CatalogProperty(5, 177, slope)],
            [CatalogDefinition("SECTION", family, shape)])));
        var catalog = Assert.IsType<ProfileCatalogDocument>(TdbFile.Open(stream));
        Assert.Equal(shape, Assert.Single(catalog.Definitions).ShapeCode);
        Assert.Equal(resolved, catalog.TryGetParallelISection("SECTION", out var section));
        if (resolved) Assert.Equal(new ProfileCatalogISection(200, 100, 6, 10, 10), section);

        using var json = JsonDocument.Parse(catalog.ToJson());
        Assert.Equal("SECTION", json.RootElement.GetProperty("definitions")[0].GetProperty("name").GetString());
    }

    [Theory]
    [InlineData(7, 7001, 2200.0, true)]
    [InlineData(7, 7001, 1800.0, false)]
    [InlineData(8, 8002, 2200.0, false)]
    public void ResolvesCircularHollowSectionsFromTheDefinitionAndArea(int family, int form, double area, bool resolved)
    {
        using var stream = new MemoryStream(Gzip(ProfileCatalogPayload([CatalogName(5, Ascii("TUBE"))],
            [CatalogProperty(5, 588, 80), CatalogProperty(5, 486, 10), CatalogProperty(5, 7, area)],
            [CatalogDefinition("TUBE", family, form)])));
        var catalog = Assert.IsType<ProfileCatalogDocument>(TdbFile.Open(stream));
        Assert.Equal(resolved, catalog.TryGetCircularHollowSection("TUBE", out var section));
        if (resolved) Assert.Equal(new ModelRoundSection(80, 60), section);
    }

    [Theory]
    [InlineData(0, 1, false, true)]
    [InlineData(7, 0.95, false, false)]
    [InlineData(8, 1.05, false, false)]
    [InlineData(10, 0.95, false, false)]
    [InlineData(11, 1.05, false, false)]
    [InlineData(651, 3, false, false)]
    [InlineData(486, 6, false, false)]
    [InlineData(0, 1, true, false)]
    public void ResolvesRectangularHollowSectionsUsingIndependentCatalogProperties(
        int changedCode, double factor, bool duplicate, bool resolved)
    {
        var properties = new (int Code, double Value)[]
        {
            (2, 120), (3, 80), (486, 8), (651, 16),
            (7, 2779.19), (8, 372531), (10, 4957719), (11, 2604799),
        };
        var rows = properties.Select(property =>
            CatalogProperty(5, property.Code, property.Value * (property.Code == changedCode ? factor : 1))).ToList();
        if (duplicate)
            rows.Add(CatalogProperty(5, 651, 16));
        using var stream = new MemoryStream(Gzip(ProfileCatalogPayload([CatalogName(5, Ascii("SECTION"))],
            rows.ToArray(), [CatalogDefinition("SECTION", 8, 8002)])));
        var catalog = Assert.IsType<ProfileCatalogDocument>(TdbFile.Open(stream));

        Assert.False(catalog.TryGetRectangularHollowSection("section", out _));
        Assert.Equal(resolved, catalog.TryGetRectangularHollowSection("SECTION", out var section));
        Assert.True(catalog.TryGetDimensions("SECTION", out _));
        if (resolved)
        {
            Assert.Equal(new ProfileCatalogRectangularHollowSection(120, 80, 8, 16), section);
            Assert.Equal(8, section.InnerCornerRadius);
        }
    }

    [Theory]
    [InlineData(8, 350558, 1396, true)]
    [InlineData(8, 350558, 0, true)]
    [InlineData(8, 350558, 1500, false)]
    [InlineData(8, 370000, 1396, false)]
    [InlineData(9, 350558, 1396, false)]
    public void ResolvesEqualThicknessCatalogAngles(int secondThickness, double cover, double area, bool resolved)
    {
        var rows = new List<byte[]>
        {
            CatalogProperty(5, 2, 100), CatalogProperty(5, 3, 80), CatalogProperty(5, 227, 8),
            CatalogProperty(5, 228, secondThickness), CatalogProperty(5, 6, 12), CatalogProperty(5, 123, 5),
            CatalogProperty(5, 8, cover),
        };
        if (area != 0)
            rows.Add(CatalogProperty(5, 7, area));
        using var stream = new MemoryStream(Gzip(ProfileCatalogPayload([CatalogName(5, Ascii("ANGLE"))],
            rows.ToArray(), [CatalogDefinition("ANGLE", 2, 2001)])));
        var catalog = Assert.IsType<ProfileCatalogDocument>(TdbFile.Open(stream));
        Assert.False(catalog.TryGetAngleSection("angle", out _));
        Assert.Equal(resolved, catalog.TryGetAngleSection("ANGLE", out var angle));
        if (resolved)
            Assert.Equal(new ProfileCatalogAngleSection(new(100, 80, 8), 12, 5), angle);
    }

    [Theory]
    [InlineData(123, 0, true)]
    [InlineData(123, 1, false)]
    [InlineData(177, 0.05, false)]
    [InlineData(7, 1700, false)]
    [InlineData(8, 470000, false)]
    [InlineData(10, 6000000, false)]
    public void ResolvesParallelChannelsWithSharpFlangeTips(int code, double value, bool resolved)
    {
        var props = new (int Code, double Value)[]
        {
            (2, 140), (3, 65), (4, 6), (5, 8), (6, 10), (7, 1827), (8, 519416),
            (10, 5642562), (123, 0), (177, 0),
        };
        var rows = props.Select(p => CatalogProperty(5, p.Code, p.Code == code ? value : p.Value)).ToArray();
        using var stream = new MemoryStream(Gzip(ProfileCatalogPayload([CatalogName(5, Ascii("CHANNEL"))],
            rows, [CatalogDefinition("CHANNEL", 4, 4001)])));
        var catalog = Assert.IsType<ProfileCatalogDocument>(TdbFile.Open(stream));

        Assert.False(catalog.TryGetParallelChannel("channel", out _));
        Assert.Equal(resolved, catalog.TryGetParallelChannel("CHANNEL", out var section));
        if (resolved)
            Assert.Equal(new ProfileCatalogChannelSection(140, 65, 6, 8, 10), section);
    }

    [Theory]
    [InlineData(23, 20, 0.1, 0, true)]
    [InlineData(24, 20, 0.1, 0, false)]
    [InlineData(23, 20, 1, 0, false)]
    [InlineData(23, 20, 0, 0, false)]
    [InlineData(23, 20, 0.1, 2, false)]
    [InlineData(23, 21, 0.1, 0, false)]
    public void RecognizesSlopedChannelsWithConsistentFilletDimensions(
        int entryKind, double filletDistance, double slope, double toeRadius, bool resolved)
    {
        using var stream = new MemoryStream(Gzip(ProfileCatalogPayload(
            [CatalogName(5, Ascii("MC-TEST"), field12: entryKind)],
            [CatalogProperty(5, 2, 8), CatalogProperty(5, 3, 12), CatalogProperty(5, 4, 10),
                CatalogProperty(5, 5, 70), CatalogProperty(5, 6, 120), CatalogProperty(5, 123, toeRadius),
                CatalogProperty(5, 475006, slope), CatalogProperty(5, 939869, filletDistance)],
            [CatalogDefinition("MC-TEST", 9, 9001)])));
        var catalog = Assert.IsType<ProfileCatalogDocument>(TdbFile.Open(stream));

        Assert.False(catalog.TryGetParallelChannel("MC-TEST", out _));
        Assert.False(catalog.TryGetChannelSection("mc-test", out _));
        Assert.Equal(resolved, catalog.TryGetChannelSection("MC-TEST", out var section));
        Assert.Equal(resolved || entryKind != 23, catalog.TryGetDimensions("MC-TEST", out var dimensions));
        if (entryKind != 23) Assert.Equal(new ProfileCatalogDimensions(8, 12), dimensions);
        if (!resolved) return;
        Assert.Equal(new ProfileCatalogDimensions(120, 70), dimensions);
        Assert.Equal(new ProfileCatalogChannelSection(120, 70, 10, 12, 8) { FlangeSlope = 0.1 }, section);
        Assert.Equal(51.5, section.InnerFlangeTipHeight, 10);
        Assert.Equal(38.2600995031, section.InnerWebTangentHeight, 9);
    }

    [Theory]
    [InlineData(20, 30, true)]
    [InlineData(19, 30, false)]
    [InlineData(20, 31, false)]
    public void ResolvesImperialWideFlangeWithConsistentFilletDistance(int entryKind, double filletDistance, bool resolved)
    {
        using var stream = new MemoryStream(Gzip(ProfileCatalogPayload(
            [CatalogName(5, Ascii("W14X82"), field12: entryKind)],
            [CatalogProperty(5, 2, 20), CatalogProperty(5, 3, 10), CatalogProperty(5, 4, 6),
                CatalogProperty(5, 5, 100), CatalogProperty(5, 6, 200), CatalogProperty(5, 14, 3400),
                CatalogProperty(5, 939941, filletDistance)],
            [CatalogDefinition("W14X82", 1, 1001)])));
        var catalog = Assert.IsType<ProfileCatalogDocument>(TdbFile.Open(stream));

        Assert.Equal(resolved, catalog.TryGetParallelISection("W14X82", out var section));
        Assert.Equal(resolved || entryKind != 20, catalog.TryGetDimensions("W14X82", out var dimensions));
        if (entryKind != 20) Assert.Equal(new ProfileCatalogDimensions(20, 10), dimensions);
        if (resolved) Assert.Equal(new ProfileCatalogDimensions(200, 100), dimensions);
        if (resolved) Assert.Equal(new ProfileCatalogISection(200, 100, 6, 10, 20), section);
    }

    [Theory]
    [InlineData(8, 0, 0, false, true)]
    [InlineData(7, 0, 0, false, false)]
    [InlineData(8, 1, 0, false, false)]
    [InlineData(8, 0, 0.0008, false, true)]
    [InlineData(8, 0, -0.001, false, true)]
    [InlineData(8, 0, 0.0012, false, false)]
    [InlineData(8, 0, 0, true, true)]
    public void PlacesImperialFixedAngleFromItsSavedEnvelopeCentre(int secondThickness, double originError,
        double componentRounding, bool extended, bool resolved)
    {
        using var stream = new MemoryStream(Gzip(ProfileCatalogPayload(
            [CatalogName(5, Ascii("L4X3-1/2X3/8"), field12: 24)],
            [CatalogProperty(5, 2, 12), CatalogProperty(5, 5, 80), CatalogProperty(5, 6, 100),
                CatalogProperty(5, 14, 1400), CatalogProperty(5, 1519, 8), CatalogProperty(5, 1520, secondThickness)],
            [CatalogDefinition("L4X3-1/2X3/8", 2, 2001)])));
        var catalog = Assert.IsType<ProfileCatalogDocument>(TdbFile.Open(stream));
        Assert.Equal(secondThickness == 8, catalog.TryGetDimensions("L4X3-1/2X3/8", out var dimensions));
        if (secondThickness == 8) Assert.Equal(new ProfileCatalogDimensions(100, 80), dimensions);
        double startOffset = extended ? -10 : 10;
        double endOffset = extended ? 15 : -10;
        var part = new ModelPart(20, Guid.Empty, 2, 0, 1, null, null, "", "L4X3-1/2X3/8", "", "", 0, 0, 0,
            "", new(1, 0, 0, 0), new(2, 120, 0, 0), 120 + endOffset - startOffset, null)
        {
            StoredPositioning = new(1, (float)(startOffset + componentRounding), 0, 0,
                (float)(endOffset + componentRounding), 0, 0, 1, (float)(3 + componentRounding), 0, 0, 1, 5),
            LocalFrame = new(new(startOffset, -53, -45 + originError), new(1, new(1, 0, 0), new(0, -1, 0))),
        };

        var geometry = part.ResolveAngleProfileGeometry(catalog);

        if (resolved)
        {
            var angle = Assert.IsType<ModelAngleProfileGeometry>(geometry);
            Assert.Equal(new ModelAngleSection(100, 80, 8), angle.Member.Section);
            Assert.Equal(new ModelVector3D(startOffset, -3, -5), angle.Member.StartCorner);
            Assert.Equal(new ModelVector3D(120 + endOffset, -3, -5), angle.Member.EndCorner);
            Assert.Equal(12, angle.RootRadius);
            Assert.Equal(0, angle.ToeRadius);
        }
        else Assert.Null(geometry);
    }

    [Fact]
    public void RejectsNonfinitePropertyValuesAtTheirOffset()
    {
        var error = Assert.Throws<InvalidDataException>(() => ReadCatalog(CatalogProperty(90, 2, double.NaN)));
        Assert.Contains("profile catalog property must be finite at offset", error.Message, StringComparison.Ordinal);
    }

    private static ProfileCatalogDocument ReadCatalog(params byte[][] properties)
    {
        using var stream = new MemoryStream(Gzip(Payload(properties)));
        return Assert.IsType<ProfileCatalogDocument>(TdbFile.Open(stream, options: new() { TextEncoding = Encoding.Latin1 }));
    }

    private static byte[] Payload(params byte[][] properties) =>
        ProfileCatalogPayload(
            [CatalogName(90, Encoding.Latin1.GetBytes("Section-\u00e9"), field8: 0xFEDC1234, field12: 13),
             CatalogName(91, Ascii("250"), related: 90), CatalogName(92, Ascii("250"))], properties);
}
