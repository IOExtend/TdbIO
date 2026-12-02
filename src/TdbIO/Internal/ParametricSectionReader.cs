using System.Globalization;

namespace TdbIO.Internal;

internal static class ParametricSectionReader
{
    internal static ModelRoundSection? ReadRound(ObjectRow part, PartAttrRow attributes, string parameters)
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

    internal static ModelAngleSection? ReadAngle(ObjectRow part, PartAttrRow attributes, string parameters)
    {
        if (part is not { Type: 2, Subtype: 0 } ||
            attributes is not { ObjType: 2, Profile: "L", FormType: 0 or 10 })
            return null;

        ReadOnlySpan<char> values = parameters.AsSpan();
        Span<Range> fields = stackalloc Range[4];
        int count = values.Split(fields, '*');
        if (count is not (2 or 3) || !ReadPositiveNumber(values[fields[0]], out double height) ||
            !ReadPositiveNumber(values[fields[count - 1]], out double thickness))
            return null;

        double width = height;
        if (count == 3 && !ReadPositiveNumber(values[fields[1]], out width))
            return null;

        return thickness < Math.Min(height, width) ? new(height, width, thickness) : null;
    }

    internal static ModelAngleSectionPlacement? ReadAnglePlacement(TableRow? positioning)
    {
        if (positioning is not { } row)
            return null;

        ReadOnlySpan<byte> body = row.Body.Span;
        if (Bytes.I32(body, 28) != 1 || Bytes.I32(body, 36) != 0 || Bytes.I32(body, 44) != 1 ||
            Bytes.F32(body, 8) != 0 || Bytes.F32(body, 12) != 0 || Bytes.F32(body, 20) != 0 ||
            Bytes.F32(body, 24) != 0 || Bytes.F32(body, 40) != 0)
            return null;

        float start = Bytes.F32(body, 4);
        float end = Bytes.F32(body, 16);
        float height = Bytes.F32(body, 32);
        float width = Bytes.F32(body, 48);
        return start >= 0 && end <= 0 && float.IsFinite(start) && float.IsFinite(end) &&
            float.IsFinite(height) && float.IsFinite(width)
            ? new(start, end, height, width) : null;
    }

    private static bool ReadPositiveNumber(ReadOnlySpan<char> value, out double number) =>
        double.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out number) &&
        double.IsFinite(number) && number > 0;
}
