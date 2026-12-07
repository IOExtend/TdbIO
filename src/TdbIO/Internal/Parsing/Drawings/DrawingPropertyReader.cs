using System.Text;

namespace TdbIO.Internal;

internal static class DrawingPropertyReader
{
    private const int PropertyNameLength = 21;
    private const int TextPropertyValueLength = 81;
    private const int PropertyIdOffset = 1;
    private const int PropertyTypeOffset = PropertyIdOffset + sizeof(uint);
    private const int PropertyValueOffset = PropertyTypeOffset + sizeof(uint);
    private const int NumericNameOffset = PropertyValueOffset + sizeof(double);
    private const int TextValueOffset = PropertyValueOffset + PropertyNameLength;
    private const string ViewPropertyPresetKey = "gr_cl_view_prop";

    internal const int PropertyLinkRowSize = 3 * sizeof(uint);
    internal const int NumericPropertyRowSize = NumericNameOffset + PropertyNameLength - 1;
    internal const int TextPropertyRowSize = TextValueOffset + TextPropertyValueLength - 1;

    public static DrawingPropertyLink ReadLink(ReadOnlySpan<byte> payload, long row) =>
        new(row, Bytes.U32(payload, row + 1), Bytes.U32(payload, row + 5), Bytes.U32(payload, row + 9));

    public static DrawingNumericProperty ReadNumeric(ReadOnlySpan<byte> payload, long row)
    {
        uint type = Bytes.U32(payload, row + PropertyTypeOffset);
        if (type is not (0 or 1))
            throw FormatError.At("unexpected drawing numeric property type", row + PropertyTypeOffset);
        return new DrawingNumericProperty(row, Bytes.U32(payload, row + PropertyIdOffset), type,
            ReadName(payload, row + NumericNameOffset), Bytes.F64(payload, row + PropertyValueOffset));
    }

    public static DrawingTextProperty ReadText(ReadOnlySpan<byte> payload, long row, Encoding? encoding)
    {
        if (Bytes.U32(payload, row + PropertyTypeOffset) != 2)
            throw FormatError.At("unexpected drawing text property type", row + PropertyTypeOffset);
        return new DrawingTextProperty(row, Bytes.U32(payload, row + PropertyIdOffset),
            ReadName(payload, row + PropertyValueOffset),
            Bytes.Text(payload, row + TextValueOffset, TextPropertyValueLength, encoding ?? TextDecoding.StrictAscii));
    }

    public static uint? ReadNextObjectId(IEnumerable<DrawingNumericProperty> properties)
    {
        uint? counter = null;
        foreach (var property in properties)
        {
            if (property.Name != "gr_next_object_id")
                continue;

            if (counter.HasValue)
                throw FormatError.At("repeated drawing object ID counter", property.Offset + NumericNameOffset);
            double value = property.Value;
            if (value is not (>= 0 and <= uint.MaxValue) || value != Math.Truncate(value))
                throw FormatError.At("invalid drawing object ID counter", property.Offset + PropertyValueOffset);

            counter = (uint)value;
        }
        return counter;
    }

    public static IEnumerable<DrawingViewPropertyPreset> ReadViewPresets(IEnumerable<DrawingTextProperty> textProperties,
        IEnumerable<DrawingView> viewRecords, IEnumerable<DrawingPropertyLink> textLinks)
    {
        var properties = new Dictionary<uint, DrawingTextProperty>();
        foreach (DrawingTextProperty property in textProperties)
        {
            if (!properties.TryAdd(property.Id, property))
                throw FormatError.At("repeated drawing text property identifier", property.Offset + 1);
        }

        var views = new Dictionary<uint, DrawingView>();
        foreach (DrawingView view in viewRecords)
        {
            if (!views.TryAdd(view.Number, view))
                throw FormatError.At("repeated drawing view number", view.Offset + 9);
        }

        foreach (DrawingPropertyLink link in textLinks)
        {
            if (!properties.TryGetValue(link.PropertyId, out DrawingTextProperty property))
                throw FormatError.At("drawing text property link has no target", link.Offset + 5);
            if (property.Name != ViewPropertyPresetKey || link.ScopeId == 0) continue;
            if (!views.TryGetValue(link.ScopeId, out DrawingView view))
                throw FormatError.At("drawing view property preset has no view", link.Offset + 9);

            yield return new DrawingViewPropertyPreset(view, link, property.Value);
        }
    }

    private static string ReadName(ReadOnlySpan<byte> payload, long offset)
    {
        string name = Bytes.Text(payload, offset, PropertyNameLength, TextDecoding.StrictAscii);
        if (name.Length == 0) throw FormatError.At("drawing property name is empty", offset);
        return name;
    }
}
