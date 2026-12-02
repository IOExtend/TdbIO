namespace TdbIO.Internal;

internal static class ProfileCatalogISections
{
    internal static Dictionary<string, ProfileCatalogISection> Index(IEnumerable<ProfileCatalogEntry> entries,
        IEnumerable<ProfileCatalogDefinition> definitions, IEnumerable<ProfileCatalogProperty> properties)
    {
        var definitionsByName = definitions.ToLookup(definition => definition.Name, StringComparer.Ordinal);
        var propertiesById = properties.Where(property => property.Field4 == 1 && property.Field12 == 0 &&
            (property.Code is >= 2 and <= 7 or 177)).ToLookup(property => property.ProfileId);
        var result = new Dictionary<string, ProfileCatalogISection>(StringComparer.Ordinal);

        foreach (var names in entries.GroupBy(entry => entry.Name, StringComparer.Ordinal))
        {
            if (names.Key.Length == 0 || names.Count() != 1) continue;
            var matchingDefinitions = definitionsByName[names.Key];
            if (matchingDefinitions.Count() != 1) continue;

            ProfileCatalogDefinition definition = matchingDefinitions.First();
            if (definition is not { FamilyCode: 1, ShapeCode: 1001 }) continue;
            if (Read(propertiesById[names.First().Id]) is { } section)
                result.Add(names.Key, section);
        }
        return result;
    }

    private static ProfileCatalogISection? Read(IEnumerable<ProfileCatalogProperty> properties)
    {
        var values = new Dictionary<int, double>();
        foreach (ProfileCatalogProperty property in properties)
            if (!values.TryAdd(property.Code, property.Value))
                return null;

        const int flangeSlopeCode = 177;
        if (values.GetValueOrDefault(flangeSlopeCode) != 0 ||
            !values.TryGetValue(2, out double height) || !values.TryGetValue(3, out double width) ||
            !values.TryGetValue(4, out double web) || !values.TryGetValue(5, out double flange) ||
            !values.TryGetValue(6, out double radius) || !values.TryGetValue(7, out double savedArea))
            return null;

        if (web <= 0 || flange <= 0 || radius < 0 || savedArea <= 0 ||
            radius >= (width - web) / 2 || radius >= (height - 2 * flange) / 2)
            return null;

        double area = 2 * width * flange + (height - 2 * flange) * web + (4 - Math.PI) * radius * radius;
        // Catalog areas are rounded. Reject inconsistent dimensions before constructing a section from them.
        if (!double.IsFinite(area) || Math.Abs(area - savedArea) > savedArea * 0.01)
            return null;

        return new(height, width, web, flange, radius);
    }
}
