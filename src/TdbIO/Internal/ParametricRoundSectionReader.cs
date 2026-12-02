using System.Globalization;

namespace TdbIO.Internal;

internal static class ParametricRoundSectionReader
{
    internal static ModelRoundSection? Read(ObjectRow part, PartAttrRow attributes, string parameters)
    {
        if (part is not { Type: 2, Subtype: 0 } || attributes.ObjType != 2)
            return null;

        ReadOnlySpan<char> values = parameters.AsSpan();
        if (attributes.Profile == "D" && attributes.FormType is 0 or 10 or 50 &&
            ReadPositiveNumber(values, out double diameter))
            return new(diameter, 0);

        if (attributes.Profile != "PD" || attributes.FormType is not (0 or 10))
            return null;

        int separator = values.IndexOf('*');
        if (separator < 0 || !ReadPositiveNumber(values[..separator], out diameter) ||
            !ReadPositiveNumber(values[(separator + 1)..], out double wall) || wall >= diameter / 2)
            return null;

        double inner = diameter - 2 * wall;
        return inner > 0 && inner < diameter ? new(diameter, inner) : null;
    }

    private static bool ReadPositiveNumber(ReadOnlySpan<char> value, out double number) =>
        double.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out number) &&
        double.IsFinite(number) && number > 0;
}
