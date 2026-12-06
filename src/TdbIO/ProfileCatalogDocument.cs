using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Text.Json;
using TdbIO.Internal;

namespace TdbIO;

/// <summary>A version 10 profile catalog (<c>profdb.bin</c>) with its stored name index and raw sections.</summary>
public sealed class ProfileCatalogDocument : TdbDocument
{
    private const int SupportedVersion = 10;
    private const int RulesRowSize = 1068;
    private const int DefinitionRowSize = 152;
    private const int PropertySectionIndex = 3;
    private const int PropertyRowSize = 24;
    private const int NameIndexRowSize = 45;
    private static ReadOnlySpan<int> SectionRowSizes => [RulesRowSize, DefinitionRowSize, 16, PropertyRowSize, 16, 52, 560, 296, NameIndexRowSize];

    private readonly HashSet<string> profileNames;
    private readonly Dictionary<string, ProfileCatalogDimensions> dimensionsByName;
    private readonly Dictionary<string, ProfileCatalogISection> iSectionsByName;
    private readonly Dictionary<string, ModelRoundSection> circularHollowSectionsByName;
    private readonly Dictionary<string, ProfileCatalogRectangularHollowSection> rectangularHollowSectionsByName;
    private readonly Dictionary<string, ProfileCatalogAngleSection> angleSectionsByName;
    private readonly Dictionary<string, ProfileCatalogChannelSection> channelSectionsByName;
    private readonly Dictionary<string, ProfileCatalogOutline> outlinesByName;

    private ProfileCatalogDocument(byte[] data, ProfileCatalogSection[] sections, ProfileCatalogEntry[] profiles,
        ProfileCatalogProperty[] properties, ProfileCatalogDefinition[] definitions, int trailerOffset)
        : base(TdbFileKind.ProfileCatalog, [])
    {
        Payload = data;
        Sections = Array.AsReadOnly(sections);
        Profiles = Array.AsReadOnly(profiles);
        Properties = Array.AsReadOnly(properties);
        Definitions = Array.AsReadOnly(definitions);
        Trailer = Payload[trailerOffset..];
        profileNames = new HashSet<string>(profiles.Select(profile => profile.Name), StringComparer.Ordinal);
        profileNames.UnionWith(definitions.Select(definition => definition.Name));
        dimensionsByName = IndexDimensions(profiles, properties);
        (iSectionsByName, circularHollowSectionsByName, rectangularHollowSectionsByName, angleSectionsByName, channelSectionsByName) =
            ProfileCatalogSections.Index(profiles, definitions, properties);
        outlinesByName = ProfileCatalogOutlineReader.Index(sections[5], definitions, dimensionsByName);
    }

    internal bool ContainsExactName(string name) => profileNames.Contains(name);

    /// <summary>The catalog version.</summary>
    public int Version => SupportedVersion;

    /// <summary>The catalog sections in file order.</summary>
    public IReadOnlyList<ProfileCatalogSection> Sections { get; }

    /// <summary>All entries from the stored profile name index in file order. Names can repeat.</summary>
    public IReadOnlyList<ProfileCatalogEntry> Profiles { get; }

    /// <summary>The stored numeric profile properties in file order, including unclassified property codes.</summary>
    public IReadOnlyList<ProfileCatalogProperty> Properties { get; }

    /// <summary>The fixed profile definitions in file order, including their stored shape codes.</summary>
    public IReadOnlyList<ProfileCatalogDefinition> Definitions { get; }

    /// <summary>Looks up a verified doubly symmetric I-section with parallel flanges by exact, case-sensitive name.</summary>
    public bool TryGetParallelISection(string profileName, out ProfileCatalogISection section) =>
        iSectionsByName.TryGetValue(profileName, out section);

    /// <summary>Looks up a circular hollow section by exact, case-sensitive name.</summary>
    public bool TryGetCircularHollowSection(string profileName, out ModelRoundSection section) =>
        circularHollowSectionsByName.TryGetValue(profileName, out section);

    /// <summary>Looks up a rectangular hollow section by exact, case-sensitive name.</summary>
    public bool TryGetRectangularHollowSection(string profileName, out ProfileCatalogRectangularHollowSection section) =>
        rectangularHollowSectionsByName.TryGetValue(profileName, out section);

    /// <summary>Looks up an equal-thickness angle section by exact, case-sensitive name.</summary>
    public bool TryGetAngleSection(string profileName, out ProfileCatalogAngleSection section) =>
        angleSectionsByName.TryGetValue(profileName, out section);

    /// <summary>Looks up a channel with parallel flanges by exact, case-sensitive name.</summary>
    public bool TryGetParallelChannel(string profileName, out ProfileCatalogChannelSection section)
    {
        if (TryGetChannelSection(profileName, out section) && section.FlangeSlope == 0)
            return true;
        section = default;
        return false;
    }

    /// <summary>Looks up a supported channel with parallel or sloped flanges by exact, case-sensitive name.</summary>
    public bool TryGetChannelSection(string profileName, out ProfileCatalogChannelSection section) =>
        channelSectionsByName.TryGetValue(profileName, out section);

    /// <summary>Looks up a supported fixed profile outline by exact, case-sensitive name.</summary>
    public bool TryGetOutline(string profileName, [NotNullWhen(true)] out ProfileCatalogOutline? outline) =>
        outlinesByName.TryGetValue(profileName, out outline);

    /// <summary>Looks up the stored height and width of an exact, case-sensitive profile name.
    /// Returns false for a missing or repeated name, duplicate dimensions, or a missing or nonpositive dimension.</summary>
    public bool TryGetDimensions(string profileName, out ProfileCatalogDimensions dimensions) =>
        dimensionsByName.TryGetValue(profileName, out dimensions);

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
        ProfileCatalogSection propertySection = sections[PropertySectionIndex];
        var properties = new ProfileCatalogProperty[propertySection.RowCount];
        for (int i = 0; i < properties.Length; i++)
        {
            int offset = propertySection.Offset + 8 + i * (PropertyRowSize + 1);
            int body = offset + 1;
            double value = Bytes.F64(data, body + 16);
            if (!double.IsFinite(value))
                throw FormatError.At("profile catalog property must be finite", body + 16);
            properties[i] = new(offset, Bytes.I32(data, body), Bytes.I32(data, body + 4),
                Bytes.I32(data, body + 8), Bytes.I32(data, body + 12), value);
        }
        ProfileCatalogSection definitionSection = sections[1];
        var definitions = new ProfileCatalogDefinition[definitionSection.RowCount];
        for (int i = 0; i < definitions.Length; i++)
        {
            int offset = definitionSection.Offset + 8 + i * (DefinitionRowSize + 1);
            int body = offset + 1;
            definitions[i] = new(offset, Bytes.Text(data, body, 61, textEncoding),
                Bytes.I32(data, body + 64), Bytes.I32(data, body + 68));
        }
        return new(data, sections, profiles, properties, definitions, at);
    }

    private static Dictionary<string, ProfileCatalogDimensions> IndexDimensions(
        IEnumerable<ProfileCatalogEntry> profiles, IEnumerable<ProfileCatalogProperty> properties)
    {
        var byId = properties.Where(property => property.Field4 == 1 && property.Field12 == 0 && property.Code is 2 or 3)
            .ToLookup(property => property.ProfileId);
        var result = new Dictionary<string, ProfileCatalogDimensions>(StringComparer.Ordinal);
        foreach (var entries in profiles.GroupBy(profile => profile.Name, StringComparer.Ordinal))
        {
            if (entries.Key.Length == 0 || entries.Count() != 1) continue;

            var values = byId[entries.First().Id];
            if (Dimension(values, 2) is double height && Dimension(values, 3) is double width)
                result.Add(entries.Key, new(height, width));
        }
        return result;

        static double? Dimension(IEnumerable<ProfileCatalogProperty> values, int code)
        {
            double? result = null;
            foreach (ProfileCatalogProperty property in values)
            {
                if (property.Code != code) continue;
                if (result.HasValue || property.Value <= 0) return null;
                result = property.Value;
            }
            return result;
        }
    }

    /// <summary>Returns the catalog headers, profile records and numeric properties as native JSON.</summary>
    public string ToJson(bool indented = false)
    {
        using var stream = new MemoryStream();
        WriteJson(stream, indented);
        return Encoding.UTF8.GetString(stream.GetBuffer(), 0, (int)stream.Length);
    }

    /// <summary>Writes the catalog headers, profile records and numeric properties as native JSON, leaving the stream open.</summary>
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
        writer.WriteStartArray("properties");
        foreach (ProfileCatalogProperty property in Properties)
        {
            writer.WriteStartObject();
            writer.WriteNumber("offset", property.Offset);
            writer.WriteNumber("profileId", property.ProfileId);
            writer.WriteNumber("field4", property.Field4);
            writer.WriteNumber("code", property.Code);
            writer.WriteNumber("field12", property.Field12);
            writer.WriteNumber("value", property.Value);
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
        writer.WriteStartArray("definitions");
        foreach (ProfileCatalogDefinition definition in Definitions)
        {
            writer.WriteStartObject();
            writer.WriteNumber("offset", definition.Offset);
            writer.WriteString("name", definition.Name);
            writer.WriteNumber("familyCode", definition.FamilyCode);
            writer.WriteNumber("shapeCode", definition.ShapeCode);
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

/// <summary>A numeric property row from the catalog.</summary>
/// <param name="Offset">The offset of the entry's row marker in the unpacked catalog.</param>
/// <param name="ProfileId">The ID of the profile to which the property applies.</param>
/// <param name="Field4">The stored word at body offset 4.</param>
/// <param name="Code">The property code. In rows with Field4 equal to 1 and Field12 equal to 0, 2 is height and 3 is width.</param>
/// <param name="Field12">The stored word at body offset 12.</param>
/// <param name="Value">The stored value, in units that depend on the property code.</param>
public readonly record struct ProfileCatalogProperty(int Offset, int ProfileId, int Field4, int Code, int Field12, double Value);

/// <summary>The positive height and width of an indexed profile, in millimetres.</summary>
/// <param name="Height">The stored height.</param>
/// <param name="Width">The stored width.</param>
public readonly record struct ProfileCatalogDimensions(double Height, double Width);

/// <summary>A fixed profile definition in the catalog.</summary>
/// <param name="Offset">The offset of the row marker in the unpacked catalog.</param>
/// <param name="Name">The name that links the definition to the profile name index.</param>
/// <param name="FamilyCode">The stored profile family code.</param>
/// <param name="ShapeCode">The stored shape code within the family.</param>
public readonly record struct ProfileCatalogDefinition(int Offset, string Name, int FamilyCode, int ShapeCode);

/// <summary>The cross-section of a doubly symmetric I-profile with parallel flanges, in millimetres.</summary>
/// <param name="Height">The outside distance between the flanges.</param>
/// <param name="Width">The outside width of either flange.</param>
/// <param name="WebThickness">The width of the web joining the flanges.</param>
/// <param name="FlangeThickness">The thickness of each flange.</param>
/// <param name="RootRadius">The radius at each of the four web-to-flange junctions.</param>
public readonly record struct ProfileCatalogISection(double Height, double Width, double WebThickness, double FlangeThickness, double RootRadius);
