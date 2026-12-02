namespace TdbIO.Internal;

internal static class ProfileCatalogSections
{
    internal static (Dictionary<string, ProfileCatalogISection>, Dictionary<string, ModelRoundSection>,
        Dictionary<string, ProfileCatalogRectangularHollowSection>, Dictionary<string, ProfileCatalogAngleSection>) Index(
        IEnumerable<ProfileCatalogEntry> entries, IEnumerable<ProfileCatalogDefinition> definitions,
        IEnumerable<ProfileCatalogProperty> properties)
    {
        var definitionsByName = definitions.ToLookup(definition => definition.Name, StringComparer.Ordinal);
        var propertiesById = properties.Where(property => property.Field4 == 1 && property.Field12 == 0 &&
            (property.Code is >= 2 and <= 8 or 10 or 11 or 123 or 177 or 227 or 228 or 486 or 588 or 651)).ToLookup(property => property.ProfileId);
        var iSections = new Dictionary<string, ProfileCatalogISection>(StringComparer.Ordinal);
        var circularHollowSections = new Dictionary<string, ModelRoundSection>(StringComparer.Ordinal);
        var angleSections = new Dictionary<string, ProfileCatalogAngleSection>(StringComparer.Ordinal);
        var rectangularHollowSections = new Dictionary<string, ProfileCatalogRectangularHollowSection>(StringComparer.Ordinal);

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
            if (definition is { FamilyCode: 8, ShapeCode: 8002 } &&
                ReadRectangularHollowSection(values.Where(property => property.Code is 2 or 3 or 7 or 8 or 10 or 11 or 486 or 651))
                    is { } rectangular)
                rectangularHollowSections.Add(names.Key, rectangular);
            if (definition is { FamilyCode: 2, ShapeCode: 2001 } &&
                ReadAngleSection(values.Where(property => property.Code is 2 or 3 or 6 or 7 or 8 or 123 or 227 or 228))
                    is { } angle)
                angleSections.Add(names.Key, angle);
        }
        return (iSections, circularHollowSections, rectangularHollowSections, angleSections);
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
        return MatchesRoundedProperty(area, savedArea) ? new(height, width, web, flange, radius) : null;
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
        return MatchesRoundedProperty(area, savedArea) ? new(diameter, inner) : null;
    }

    private static ProfileCatalogAngleSection? ReadAngleSection(IEnumerable<ProfileCatalogProperty> properties)
    {
        var values = IndexUniqueProperties(properties);
        if (values is null || !values.TryGetValue(2, out double height) || !values.TryGetValue(3, out double width) ||
            !values.TryGetValue(227, out double thickness) || !values.TryGetValue(228, out double otherThickness) ||
            !values.TryGetValue(6, out double root) || !values.TryGetValue(123, out double toe) ||
            !values.TryGetValue(8, out double savedCoverArea))
            return null;

        if (!(thickness > 0 && thickness == otherThickness && toe >= 0 && toe <= thickness &&
            root >= 0 && root + toe < Math.Min(height, width) - thickness))
            return null;

        double perimeter = 2 * (height + width) - (2 - Math.PI / 2) * (root + 2 * toe);
        double area = thickness * (height + width - thickness) + (1 - Math.PI / 4) * (root * root - 2 * toe * toe);
        return MatchesRoundedProperty(perimeter * 1000, savedCoverArea) &&
            (!values.TryGetValue(7, out double savedArea) || MatchesRoundedProperty(area, savedArea))
            ? new(new(height, width, thickness), root, toe) : null;
    }

    private static ProfileCatalogRectangularHollowSection? ReadRectangularHollowSection(
        IEnumerable<ProfileCatalogProperty> properties)
    {
        var values = IndexUniqueProperties(properties);
        if (values is null ||
            !values.TryGetValue(2, out double height) || !values.TryGetValue(3, out double width) ||
            !values.TryGetValue(486, out double wall) || !values.TryGetValue(651, out double outerRadius) ||
            !values.TryGetValue(7, out double savedArea) || !values.TryGetValue(8, out double savedCoverArea) ||
            !values.TryGetValue(10, out double savedMomentX) || !values.TryGetValue(11, out double savedMomentY))
            return null;

        if (!(wall > 0 && outerRadius >= 0 && Math.Max(outerRadius, wall) < Math.Min(height, width) / 2))
            return null;

        var section = new ProfileCatalogRectangularHollowSection(height, width, wall, outerRadius);
        double innerHeight = height - 2 * wall;
        double innerWidth = width - 2 * wall;
        double innerRadius = section.InnerCornerRadius;
        double area = height * width - innerHeight * innerWidth -
            (4 - Math.PI) * (outerRadius * outerRadius - innerRadius * innerRadius);
        double perimeter = 2 * (height + width) - (8 - 2 * Math.PI) * outerRadius;
        double momentX = RoundedRectangleMoment(height, width, outerRadius) -
            RoundedRectangleMoment(innerHeight, innerWidth, innerRadius);
        double momentY = RoundedRectangleMoment(width, height, outerRadius) -
            RoundedRectangleMoment(innerWidth, innerHeight, innerRadius);
        const double coverLength = 1000; // The catalog stores exposed area per metre in mm².
        return MatchesRoundedProperty(area, savedArea) &&
            MatchesRoundedProperty(perimeter * coverLength, savedCoverArea) &&
            MatchesRoundedProperty(momentX, savedMomentX) && MatchesRoundedProperty(momentY, savedMomentY)
            ? section : null;
    }

    private static double RoundedRectangleMoment(double height, double width, double radius)
    {
        // Each rounded corner removes a square minus a quarter disk. Shift its moment about
        // the disk centre to the rectangle's centroidal axis using its area and first moment.
        double offset = height / 2 - radius;
        double r2 = radius * radius;
        double cut = r2 * (offset * offset * (1 - Math.PI / 4) +
            offset * radius / 3 + r2 * (1.0 / 3 - Math.PI / 16));
        return width * height * height * height / 12 - 4 * cut;
    }

    private static Dictionary<int, double>? IndexUniqueProperties(IEnumerable<ProfileCatalogProperty> properties)
    {
        var values = new Dictionary<int, double>();
        foreach (ProfileCatalogProperty property in properties)
            if (!values.TryAdd(property.Code, property.Value))
                return null;
        return values;
    }

    // The measurements in the catalog are rounded.
    private static bool MatchesRoundedProperty(double calculated, double saved) =>
        saved > 0 && double.IsFinite(calculated) && Math.Abs(calculated - saved) <= saved * 0.01;
}
