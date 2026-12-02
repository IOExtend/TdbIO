using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public sealed class ProfileCatalogTests
{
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

    private static byte[] Payload() =>
        Concat(Le32(10), Le32(0), Le32(1068), Le32(0), Le32(152),
            Le32(0), Le32(16), Le32(0), Le32(24), Le32(0), Le32(16),
            Le32(0), Le32(52), Le32(0), Le32(560), Le32(0), Le32(296),
            Le32(3), Le32(45),
            Profile(90, 0, "Section-\u00e9"), Profile(91, 90, "250"), Profile(92, 0, "250"),
            [7, 6, 5, 4, 3, 2, 1, 0]);

    private static byte[] Profile(int id, int related, string name)
    {
        var text = new byte[29];
        Encoding.Latin1.GetBytes(name).CopyTo(text, 0);
        return Concat([4], Le32(id), Le32(related), Le32(unchecked((int)0xFEDC1234)), Le32(13), text);
    }
}
