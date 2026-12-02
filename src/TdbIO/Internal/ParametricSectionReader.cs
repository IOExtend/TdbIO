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

    internal static ModelRectangularSection? ReadRectangle(ObjectRow part, PartAttrRow attributes, string parameters)
    {
        if (part is not { Type: 2, Subtype: 0 } ||
            attributes is not { ObjType: 2, Profile: "PL", FormType: 0 or 10 })
            return null;

        ReadOnlySpan<char> values = parameters.AsSpan();
        int separator = values.IndexOf('*');
        if (separator < 0 || !ReadPositiveNumber(values[..separator], out double first) ||
            !ReadPositiveNumber(values[(separator + 1)..], out double second))
            return null;

        return new(Math.Max(first, second), Math.Min(first, second));
    }

    internal static ModelAngleSectionPlacement? ReadAnglePlacement(TableRow? positioning) =>
        ReadSectionOffsets(positioning) is { Plane: 1, Depth: 1, Start: >= 0, End: <= 0 } offsets
            ? new(offsets.Start, offsets.End, offsets.Height, offsets.Width)
            : null;

    internal static ModelRectangularSectionPlacement? ReadRectanglePlacement(
        ModelRectangularSection section, TableRow? positioning)
    {
        if (ReadSectionOffsets(positioning) is not { Plane: 0 or 2, Depth: 1 or 2 } offsets ||
            (offsets is { Plane: 0, Depth: 1 } && offsets.Width != 0))
            return null;

        double heightOffset = offsets.Plane == 0 ? offsets.Height : -(section.Height / 2 + offsets.Height);
        double depthOffset = section.Width / 2 + offsets.Width;
        double widthOffset = offsets.Depth == 1 ? depthOffset : -depthOffset;
        return new(offsets.Start, offsets.End, heightOffset, widthOffset);
    }

    internal static ModelChannelSectionPlacement? ReadChannelPlacement(
        ObjectRow part, PartAttrRow attributes, string parameters, TableRow? positioning)
    {
        if (part is not { Type: 2, Subtype: 0 } ||
            attributes is not { ObjType: 2, Profile: "UPE", FormType: 0 or 10 } ||
            !ReadPositiveNumber(parameters.AsSpan(), out _) ||
            ReadSectionOffsets(positioning) is not { Depth: 1, Start: 0, End: 0, Height: 0, Width: 0 } offsets)
            return null;

        return offsets.Plane switch
        {
            0 => new(0),
            1 => new(0.5),
            2 => new(-0.5),
            _ => null,
        };
    }

    private static SectionOffsets? ReadSectionOffsets(TableRow? positioning)
    {
        if (positioning is not { } row)
            return null;

        ReadOnlySpan<byte> body = row.Body.Span;
        if (Bytes.I32(body, 36) != 0 || Bytes.F32(body, 40) != 0 ||
            Bytes.F32(body, 8) != 0 || Bytes.F32(body, 12) != 0 ||
            Bytes.F32(body, 20) != 0 || Bytes.F32(body, 24) != 0)
            return null;

        float start = Bytes.F32(body, 4);
        float end = Bytes.F32(body, 16);
        float height = Bytes.F32(body, 32);
        float width = Bytes.F32(body, 48);
        return float.IsFinite(start) && float.IsFinite(end) && float.IsFinite(height) && float.IsFinite(width)
            ? new(Bytes.I32(body, 28), Bytes.I32(body, 44), start, end, height, width)
            : null;
    }

    private readonly record struct SectionOffsets(int Plane, int Depth, double Start, double End, double Height, double Width);

    private static bool ReadPositiveNumber(ReadOnlySpan<char> value, out double number) =>
        double.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out number) &&
        double.IsFinite(number) && number > 0;
}
