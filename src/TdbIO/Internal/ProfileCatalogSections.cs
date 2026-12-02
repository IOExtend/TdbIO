namespace TdbIO.Internal;

internal static class ProfileCatalogSections
{
    internal static (Dictionary<string, ProfileCatalogISection>, Dictionary<string, ModelRoundSection>) Index(
        IEnumerable<ProfileCatalogEntry> entries, IEnumerable<ProfileCatalogDefinition> definitions,
        IEnumerable<ProfileCatalogProperty> properties)
    {
        var definitionsByName = definitions.ToLookup(definition => definition.Name, StringComparer.Ordinal);
        var propertiesById = properties.Where(property => property.Field4 == 1 && property.Field12 == 0 &&
            (property.Code is >= 2 and <= 7 or 177 or 486 or 588)).ToLookup(property => property.ProfileId);
        var iSections = new Dictionary<string, ProfileCatalogISection>(StringComparer.Ordinal);
        var circularHollowSections = new Dictionary<string, ModelRoundSection>(StringComparer.Ordinal);

        foreach (var names in entries.GroupBy(entry => entry.Name, StringComparer.Ordinal))
        {
            if (names.Key.Length == 0 || names.Count() != 1) continue;
            var matchingDefinitions = definitionsByName[names.Key];
            if (matchingDefinitions.Count() != 1) continue;

            var definition = matchingDefinitions.First();
            var values = propertiesById[names.First().Id];
            if (definition is { FamilyCode: 1, ShapeCode: 1001 } &&
                ReadParallelISection(values.Where(property => property.Code is <= 7 or 177)) is { } iSection)
                iSections.Add(names.Key, iSection);
            if (definition is { FamilyCode: 7, ShapeCode: 7001 } &&
                ReadCircularHollowSection(values.Where(property => property.Code is 7 or 486 or 588)) is { } circular)
                circularHollowSections.Add(names.Key, circular);
        }
        return (iSections, circularHollowSections);
    }

    private static ProfileCatalogISection? ReadParallelISection(IEnumerable<ProfileCatalogProperty> properties)
    {
        var values = IndexUniqueProperties(properties);
        const int flangeSlopeCode = 177;
        if (values is null || values.GetValueOrDefault(flangeSlopeCode) != 0 ||
            !values.TryGetValue(2, out double height) || !values.TryGetValue(3, out double width) ||
            !values.TryGetValue(4, out double web) || !values.TryGetValue(5, out double flange) ||
            !values.TryGetValue(6, out double radius) || !values.TryGetValue(7, out double savedArea))
            return null;

        if (web <= 0 || flange <= 0 || radius < 0 ||
            radius >= (width - web) / 2 || radius >= (height - 2 * flange) / 2)
            return null;

        double area = 2 * width * flange + (height - 2 * flange) * web + (4 - Math.PI) * radius * radius;
        return AreaMatches(area, savedArea) ? new(height, width, web, flange, radius) : null;
    }

    private static ModelRoundSection? ReadCircularHollowSection(IEnumerable<ProfileCatalogProperty> properties)
    {
        var values = IndexUniqueProperties(properties);
        if (values is null || !values.TryGetValue(588, out double diameter) ||
            !values.TryGetValue(486, out double wall) || !values.TryGetValue(7, out double savedArea))
            return null;

        double inner = diameter - 2 * wall;
        if (!(inner > 0 && inner < diameter))
            return null;

        double area = Math.PI * wall * (diameter - wall);
        return AreaMatches(area, savedArea) ? new(diameter, inner) : null;
    }

    private static Dictionary<int, double>? IndexUniqueProperties(IEnumerable<ProfileCatalogProperty> properties)
    {
        var values = new Dictionary<int, double>();
        foreach (ProfileCatalogProperty property in properties)
            if (!values.TryAdd(property.Code, property.Value))
                return null;
        return values;
    }

    // Catalog areas are rounded. Require the recorded section area to agree with the dimensions.
    private static bool AreaMatches(double area, double savedArea) =>
        savedArea > 0 && double.IsFinite(area) && Math.Abs(area - savedArea) <= savedArea * 0.01;
}
