namespace TdbIO.Internal;

internal static class ProfileCatalogSections
{
    internal static (Dictionary<string, ProfileCatalogISection>, Dictionary<string, ModelRoundSection>,
        Dictionary<string, ProfileCatalogRectangularHollowSection>, Dictionary<string, ProfileCatalogAngleSection>,
        Dictionary<string, ProfileCatalogChannelSection>, Dictionary<string, ProfileCatalogDimensions>) Index(
        IEnumerable<ProfileCatalogEntry> entries, IEnumerable<ProfileCatalogDefinition> definitions,
        IEnumerable<ProfileCatalogProperty> properties)
    {
        var definitionsByName = definitions.ToLookup(definition => definition.Name, StringComparer.Ordinal);
        var propertiesById = properties.Where(property => property.Field4 == 1 && property.Field12 == 0 &&
            (property.Code is >= 2 and <= 8 or 10 or 11 or 14 or 123 or 177 or 227 or 228 or 486 or 588 or 651
                or 1519 or 1520 or 475006 or 939869 or 939941)).ToLookup(property => property.ProfileId);
        var iSections = new Dictionary<string, ProfileCatalogISection>(StringComparer.Ordinal);
        var circularHollowSections = new Dictionary<string, ModelRoundSection>(StringComparer.Ordinal);
        var angleSections = new Dictionary<string, ProfileCatalogAngleSection>(StringComparer.Ordinal);
        var channelSections = new Dictionary<string, ProfileCatalogChannelSection>(StringComparer.Ordinal);
        var rectangularHollowSections = new Dictionary<string, ProfileCatalogRectangularHollowSection>(StringComparer.Ordinal);
        var dimensions = new Dictionary<string, ProfileCatalogDimensions>(StringComparer.Ordinal);

        foreach (var names in entries.GroupBy(entry => entry.Name, StringComparer.Ordinal))
        {
            if (names.Key.Length == 0 || names.Count() != 1) continue;
            var matchingDefinitions = definitionsByName[names.Key];
            var definition = matchingDefinitions.Count() == 1 ? matchingDefinitions.First() : default;
            var entry = names.First();
            var values = propertiesById[entry.Id];
            bool imperialI = definition is { FamilyCode: 1, ShapeCode: 1001 } && entry.Field12 == 20;
            bool imperialAngle = definition is { FamilyCode: 2, ShapeCode: 2001 } && entry.Field12 == 24;
            bool slopedChannel = definition is { FamilyCode: 9, ShapeCode: 9001 } && entry.Field12 == 23;
            if (definition is { FamilyCode: 1, ShapeCode: 1001 } &&
                (ReadParallelISection(values.Where(property => property.Code is <= 7 or 177)) ??
                    (imperialI ? ReadImperialISection(values.Where(property =>
                        property.Code is >= 2 and <= 6 or 14 or 177 or 939941)) : null)) is { } iSection)
            {
                iSections.Add(names.Key, iSection);
                if (imperialI) dimensions.Add(names.Key, new(iSection.Height, iSection.Width));
            }
            if (definition is { FamilyCode: 7, ShapeCode: 7001 } &&
                ReadCircularHollowSection(values.Where(property => property.Code is 7 or 486 or 588)) is { } circular)
                circularHollowSections.Add(names.Key, circular);
            if (definition is { FamilyCode: 8, ShapeCode: 8002 } &&
                ReadRectangularHollowSection(values.Where(property => property.Code is 2 or 3 or 7 or 8 or 10 or 11 or 486 or 651))
                    is { } rectangular)
                rectangularHollowSections.Add(names.Key, rectangular);
            if (definition is { FamilyCode: 2, ShapeCode: 2001 } &&
                (ReadAngleSection(values.Where(property => property.Code is 2 or 3 or 6 or 7 or 8 or 123 or 227 or 228)) ??
                    (imperialAngle ? ReadImperialAngle(values.Where(property =>
                        property.Code is 2 or 5 or 6 or 14 or 123 or 1519 or 1520)) : null)) is { } angle)
            {
                angleSections.Add(names.Key, angle);
                if (imperialAngle) dimensions.Add(names.Key, new(angle.Section.Height, angle.Section.Width));
            }
            var channel = definition switch
            {
                { FamilyCode: 4, ShapeCode: 4001 } =>
                    ReadParallelChannel(values.Where(property => property.Code is >= 2 and <= 8 or 10 or 123 or 177)),
                _ when slopedChannel =>
                    ReadSlopedChannel(values.Where(property => property.Code is >= 2 and <= 6 or 123 or 475006 or 939869)),
                _ => null,
            };
            if (channel is { } channelSection)
            {
                channelSections.Add(names.Key, channelSection);
                if (slopedChannel) dimensions.Add(names.Key, new(channelSection.Height, channelSection.Width));
            }

            if (!imperialI && !imperialAngle && !slopedChannel &&
                IndexUniqueProperties(values.Where(property => property.Code is 2 or 3)) is { } size &&
                size.GetValueOrDefault(2) is > 0 and var height && size.GetValueOrDefault(3) is > 0 and var width)
                dimensions.Add(names.Key, new(height, width));
        }
        return (iSections, circularHollowSections, rectangularHollowSections, angleSections, channelSections, dimensions);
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

        if (!FitsISection(height, width, web, flange, radius))
            return null;

        double area = 2 * width * flange + (height - 2 * flange) * web + (4 - Math.PI) * radius * radius;
        return MatchesRoundedProperty(area, savedArea) ? new(height, width, web, flange, radius) : null;
    }

    private static ProfileCatalogISection? ReadImperialISection(IEnumerable<ProfileCatalogProperty> properties)
    {
        var values = IndexUniqueProperties(properties);
        if (values is null || values.GetValueOrDefault(177) != 0 || !(values.GetValueOrDefault(14) > 0) ||
            !values.TryGetValue(6, out double height) || !values.TryGetValue(5, out double width) ||
            !values.TryGetValue(4, out double web) || !values.TryGetValue(3, out double flange) ||
            !values.TryGetValue(2, out double radius) || !values.TryGetValue(939941, out double filletDistance))
            return null;

        // The published distance from the flange face to the fillet tangent is stored to four decimals.
        return FitsISection(height, width, web, flange, radius) && Math.Abs(flange + radius - filletDistance) <= 0.0001
            ? new(height, width, web, flange, radius) : null;
    }

    private static bool FitsISection(double height, double width, double web, double flange, double radius) =>
        web > 0 && flange > 0 && radius >= 0 && radius < (width - web) / 2 && radius < (height - 2 * flange) / 2;

    private static ProfileCatalogChannelSection? ReadParallelChannel(IEnumerable<ProfileCatalogProperty> properties)
    {
        var values = IndexUniqueProperties(properties);
        if (values is null || values.GetValueOrDefault(123) != 0 || values.GetValueOrDefault(177) != 0 ||
            !values.TryGetValue(2, out double height) || !values.TryGetValue(3, out double width) ||
            !values.TryGetValue(4, out double web) || !values.TryGetValue(5, out double flange) ||
            !values.TryGetValue(6, out double radius) || !values.TryGetValue(7, out double savedArea) ||
            !values.TryGetValue(8, out double savedCoverArea) || !values.TryGetValue(10, out double savedMoment))
            return null;

        double clear = height - 2 * flange;
        if (!(web > 0 && flange > 0 && radius >= 0 && radius < width - web && radius < clear / 2))
            return null;

        double area = 2 * width * flange + clear * web + 2 * (1 - Math.PI / 4) * radius * radius;
        double perimeter = 2 * height + 4 * width - 2 * web - 2 * (2 - Math.PI / 2) * radius;
        double moment = (width * height * height * height - (width - web) * clear * clear * clear) / 12 +
            2 * CornerMoment(radius, clear / 2 - radius);
        const double coverLength = 1000; // The catalog stores exposed area per metre in mm².
        return MatchesRoundedProperty(area, savedArea) &&
            MatchesRoundedProperty(perimeter * coverLength, savedCoverArea) && MatchesRoundedProperty(moment, savedMoment)
            ? new(height, width, web, flange, radius)
            : null;
    }

    private static ProfileCatalogChannelSection? ReadSlopedChannel(IEnumerable<ProfileCatalogProperty> properties)
    {
        var values = IndexUniqueProperties(properties);
        if (values is null || values.GetValueOrDefault(123) != 0 ||
            !values.TryGetValue(2, out double radius) || !values.TryGetValue(3, out double flange) ||
            !values.TryGetValue(4, out double web) || !values.TryGetValue(5, out double width) ||
            !values.TryGetValue(6, out double height) || !values.TryGetValue(475006, out double slope) ||
            !values.TryGetValue(939869, out double filletDistance) ||
            !(slope > 0 && web > 0 && flange > 0 && radius > 0 && web + radius < width &&
              Math.Abs(filletDistance - (flange + radius)) <= 0.0001))
            return null;

        var section = new ProfileCatalogChannelSection(height, width, web, flange, radius) { FlangeSlope = slope };
        return section.InnerWebTangentHeight > 0 && section.InnerFlangeTipHeight < height / 2 ? section : null;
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

    private static ProfileCatalogAngleSection? ReadImperialAngle(IEnumerable<ProfileCatalogProperty> properties)
    {
        var values = IndexUniqueProperties(properties);
        if (values is null || values.ContainsKey(123) || !(values.GetValueOrDefault(14) > 0) ||
            !values.TryGetValue(6, out double height) || !values.TryGetValue(5, out double width) ||
            !values.TryGetValue(1519, out double thickness) || !values.TryGetValue(1520, out double otherThickness) ||
            !values.TryGetValue(2, out double root))
            return null;

        return thickness > 0 && thickness == otherThickness && root >= 0 && thickness + root < Math.Min(height, width)
            ? new(new(height, width, thickness), root, ToeRadius: 0) : null;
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

    private static double RoundedRectangleMoment(double height, double width, double radius) =>
        width * height * height * height / 12 - 4 * CornerMoment(radius, height / 2 - radius);

    private static double CornerMoment(double radius, double offset)
    {
        // Shift the moment of a square minus a quarter disk from the disk centre to the section axis.
        double r2 = radius * radius;
        return r2 * (offset * offset * (1 - Math.PI / 4) + offset * radius / 3 + r2 * (1.0 / 3 - Math.PI / 16));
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
