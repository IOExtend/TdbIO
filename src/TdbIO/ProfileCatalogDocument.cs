using System.Text;
using System.Text.Json;
using TdbIO.Internal;

namespace TdbIO;

/// <summary>A version 10 profile catalog (<c>profdb.bin</c>) with its stored name index and raw sections.</summary>
public sealed class ProfileCatalogDocument : TdbDocument
{
    private const int SupportedVersion = 10;
    private const int RulesRowSize = 1068;
    private const int NameIndexRowSize = 45;
    private static ReadOnlySpan<int> SectionRowSizes => [RulesRowSize, 152, 16, 24, 16, 52, 560, 296, NameIndexRowSize];

    private ProfileCatalogDocument(byte[] data, ProfileCatalogSection[] sections, ProfileCatalogEntry[] profiles, int trailerOffset)
        : base(TdbFileKind.ProfileCatalog, [])
    {
        Payload = data;
        Sections = Array.AsReadOnly(sections);
        Profiles = Array.AsReadOnly(profiles);
        Trailer = Payload[trailerOffset..];
    }

    /// <summary>The catalog version.</summary>
    public int Version => SupportedVersion;

    /// <summary>The catalog sections in file order.</summary>
    public IReadOnlyList<ProfileCatalogSection> Sections { get; }

    /// <summary>All entries from the stored profile name index in file order. Names can repeat.</summary>
    public IReadOnlyList<ProfileCatalogEntry> Profiles { get; }

    /// <summary>The complete unpacked catalog.</summary>
    public ReadOnlyMemory<byte> Payload { get; }

    /// <summary>The eight bytes stored after the last section.</summary>
    public ReadOnlyMemory<byte> Trailer { get; }

    internal static bool HasHeader(ReadOnlySpan<byte> data) =>
        data.Length >= 12 && Bytes.I32(data, 0) == SupportedVersion && Bytes.I32(data, 8) == RulesRowSize;

    internal static ProfileCatalogDocument Create(byte[] data, Encoding? textEncoding)
    {
        var sections = new ProfileCatalogSection[SectionRowSizes.Length];
        int at = sizeof(int);
        for (int i = 0; i < sections.Length; i++)
        {
            int rowCount = Bytes.I32(data, at);
            int width = Bytes.I32(data, at + 4);
            if (rowCount < 0)
                throw FormatError.At("negative profile catalog row count", at);
            if (width != SectionRowSizes[i])
                throw FormatError.At("unexpected profile catalog row size", at + 4);

            int stride = width + 1;
            long length = (long)rowCount * stride;
            int start = at + 8;
            Bytes.Need(start, length, data.Length, "profile catalog section");
            int end = start + (int)length;
            for (int row = start; row < end; row += stride)
                if (data[row] != 0x04)
                    throw FormatError.At("unexpected profile catalog row marker", row);

            sections[i] = new(at, rowCount, width, data.AsMemory(start, (int)length));
            at = end;
        }
        if (data.Length - at != 8)
            throw FormatError.At("profile catalog trailer must contain eight bytes", at);

        ProfileCatalogSection index = sections[^1];
        var profiles = new ProfileCatalogEntry[index.RowCount];
        for (int i = 0; i < profiles.Length; i++)
        {
            int offset = index.Offset + 8 + i * (NameIndexRowSize + 1);
            int body = offset + 1;
            int related = Bytes.I32(data, body + 4);
            profiles[i] = new(offset, Bytes.I32(data, body), related == 0 ? null : related,
                Bytes.U32(data, body + 8), Bytes.I32(data, body + 12), Bytes.Text(data, body + 16, 29, textEncoding));
        }
        return new(data, sections, profiles, at);
    }

    /// <summary>Returns the catalog headers and name index as native JSON.</summary>
    public string ToJson(bool indented = false)
    {
        using var stream = new MemoryStream();
        WriteJson(stream, indented);
        return Encoding.UTF8.GetString(stream.GetBuffer(), 0, (int)stream.Length);
    }

    /// <summary>Writes the catalog headers and name index as native JSON, leaving the stream open.</summary>
    public void WriteJson(Stream stream, bool indented = false)
    {
        using var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = indented });
        writer.WriteStartObject();
        writer.WriteString("kind", Kind.ToString());
        writer.WriteNumber("version", Version);
        writer.WriteStartArray("sections");
        foreach (ProfileCatalogSection section in Sections)
        {
            writer.WriteStartObject();
            writer.WriteNumber("offset", section.Offset);
            writer.WriteNumber("rowCount", section.RowCount);
            writer.WriteNumber("rowSize", section.RowSize);
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
        writer.WriteStartArray("profiles");
        foreach (ProfileCatalogEntry profile in Profiles)
        {
            writer.WriteStartObject();
            writer.WriteNumber("offset", profile.Offset);
            writer.WriteNumber("id", profile.Id);
            if (profile.RelatedProfileId is int id)
                writer.WriteNumber("relatedProfileId", id);
            writer.WriteNumber("field8", profile.Field8);
            writer.WriteNumber("field12", profile.Field12);
            writer.WriteString("name", profile.Name);
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
        writer.WriteBase64String("trailer", Trailer.Span);
        writer.WriteEndObject();
    }
}

/// <summary>The header and raw rows of a profile catalog section.</summary>
/// <param name="Offset">The offset of the section header in the unpacked catalog.</param>
/// <param name="RowCount">The number of rows.</param>
/// <param name="RowSize">The size of each row body, excluding its marker byte.</param>
/// <param name="EncodedRows">The consecutive rows including their one-byte markers.</param>
public readonly record struct ProfileCatalogSection(int Offset, int RowCount, int RowSize, ReadOnlyMemory<byte> EncodedRows);

/// <summary>An entry in the stored profile catalog name index.</summary>
/// <param name="Offset">The offset of the entry's row marker in the unpacked catalog.</param>
/// <param name="Id">The stored profile ID.</param>
/// <param name="RelatedProfileId">The stored link to another profile ID, or null when the field is zero.</param>
/// <param name="Field8">The unclassified 32-bit word at body offset 8.</param>
/// <param name="Field12">The unclassified 32-bit word at body offset 12.</param>
/// <param name="Name">The stored profile name.</param>
public readonly record struct ProfileCatalogEntry(int Offset, int Id, int? RelatedProfileId, uint Field8, int Field12, string Name);
