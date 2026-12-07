using System.Text;

namespace TdbIO.Internal;

internal static class ProfileCatalogReader
{
    internal const int SupportedVersion = 10;
    private const int RulesRowSize = 1068;
    private const int DefinitionRowSize = 152;
    private const int PropertySectionIndex = 3;
    private const int PropertyRowSize = 24;
    private const int TextPropertySectionIndex = 4;
    private const int TextPropertyRowSize = 16;
    private const int PropertyDefinitionSectionIndex = 6;
    private const int PropertyDefinitionRowSize = 560;
    private const int NameIndexRowSize = 45;
    private static ReadOnlySpan<int> SectionRowSizes => [RulesRowSize, DefinitionRowSize, 16, PropertyRowSize,
        TextPropertyRowSize, 52, PropertyDefinitionRowSize, 296, NameIndexRowSize];

    internal static bool HasHeader(ReadOnlySpan<byte> data) =>
        data.Length >= 12 && Bytes.I32(data, 0) == SupportedVersion && Bytes.I32(data, 8) == RulesRowSize;

    internal static ProfileCatalogDocument Read(byte[] data, Encoding? textEncoding)
    {
        var sections = new ProfileCatalogSection[SectionRowSizes.Length];
        int at = sizeof(int);
        for (int i = 0; i < sections.Length; i++)
        {
            int width = SectionRowSizes[i];
            var (count, rows) = CatalogSectionReader.Read(data, at, width, "profile catalog");
            sections[i] = new(at, count, width, rows);
            at += 8 + rows.Length;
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
        var textProperties = ReadTextProperties(data, sections[TextPropertySectionIndex], profiles);
        var propertyDefinitions = ReadPropertyDefinitions(data, sections[PropertyDefinitionSectionIndex], textEncoding);
        return new(data, sections, profiles, properties, definitions, textProperties, propertyDefinitions, at);
    }

    private static ProfileCatalogTextProperty[] ReadTextProperties(byte[] data, ProfileCatalogSection section,
        ProfileCatalogEntry[] profiles)
    {
        if (section.RowCount == 0) return [];
        var profilesById = profiles.ToLookup(profile => profile.Id);
        var result = new ProfileCatalogTextProperty[section.RowCount];
        for (int i = 0; i < result.Length; i++)
        {
            int offset = section.Offset + 8 + i * (TextPropertyRowSize + 1);
            int body = offset + 1;
            int valueId = Bytes.I32(data, body + 12);
            var matches = profilesById[valueId];
            string? value = matches.Count() == 1 ? matches.First().Name : null;
            result[i] = new(offset, Bytes.I32(data, body), Bytes.I32(data, body + 4),
                Bytes.I32(data, body + 8), valueId, value);
        }
        return result;
    }

    private static ProfileCatalogPropertyDefinition[] ReadPropertyDefinitions(byte[] data, ProfileCatalogSection section,
        Encoding? textEncoding)
    {
        var result = new ProfileCatalogPropertyDefinition[section.RowCount];
        for (int i = 0; i < result.Length; i++)
        {
            int offset = section.Offset + 8 + i * (PropertyDefinitionRowSize + 1);
            int body = offset + 1;
            result[i] = new(offset, Bytes.I32(data, body), Bytes.I32(data, body + 4),
                Bytes.Text(data, body + 8, 256, textEncoding), Bytes.Text(data, body + 264, 32, textEncoding),
                Bytes.Text(data, body + 296, 256, textEncoding), Bytes.I32(data, body + 552), Bytes.I32(data, body + 556));
        }
        return result;
    }
}
