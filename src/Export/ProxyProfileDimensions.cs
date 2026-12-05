using System.Globalization;

namespace TdbIO.Internal.Export;

internal static class ProxyProfileDimensions
{
    // Profile dimensions are only used for the exporters' rectangular proxy geometry.
    internal static (double HalfWidthMm, double HalfHeightMm, bool FromName) Estimate(string profile)
    {
        const double defaultHalfSize = 75.0;
        // A catalog shape ID does not encode section dimensions.
        if (string.IsNullOrEmpty(profile) || Guid.TryParseExact(profile, "D", out _))
            return (defaultHalfSize, defaultHalfSize, false);

        string name = profile.ToUpperInvariant();
        if (name.StartsWith("PL", StringComparison.OrdinalIgnoreCase))
        {
            var parts = name[2..].Split(['*', 'x', 'X']);
            if (parts.Length < 2)
                return (defaultHalfSize, defaultHalfSize, false);

            bool hasThickness = double.TryParse(parts[0], CultureInfo.InvariantCulture, out double thickness);
            bool hasWidth = double.TryParse(parts[1], CultureInfo.InvariantCulture, out double width);
            if ((hasThickness && !double.IsFinite(thickness)) || (hasWidth && !double.IsFinite(width)))
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture, $"Non-finite dimension in profile '{profile}'."));

            if (hasThickness && hasWidth && thickness > 0 && width > 0)
                return (width * 0.5, thickness * 0.5, true);
        }
        else
        {
            int start = 0;
            while (start < name.Length && !char.IsDigit(name[start])) start++;
            int end = start;
            while (end < name.Length && char.IsDigit(name[end])) end++;
            if (end > start && int.TryParse(name[start..end], CultureInfo.InvariantCulture, out int size) && size > 10)
            {
                double width = name.StartsWith("IPE") ? size * 0.5 : size;
                return (width * 0.5, size * 0.5, true);
            }
        }

        return (defaultHalfSize, defaultHalfSize, false);
    }
}
