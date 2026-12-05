using System.Globalization;

namespace TdbIO.Internal;

internal static class ObjectRepresentationReader
{
    internal static (string Version, IReadOnlyList<ObjectRepresentationRule> Rules) Read(string text)
    {
        var reader = new AttributeTextReader(text);
        reader.ReadTitle("REPRESENTATIONS");
        string version = reader.ReadSetting("Version=");
        if (version is not ("1.03" or "1.04"))
            throw new NotSupportedException("Only object representation versions 1.03 and 1.04 are supported.");

        int count = reader.ReadCount(reader.ReadSetting("Count="));
        var rules = new List<ObjectRepresentationRule>();
        for (int i = 0; i < count; i++)
        {
            reader.Expect("SECTION_UTILITY_LIMITS");
            reader.Expect("{");
            double[] limits = [ReadLimit(), ReadLimit(), ReadLimit(), ReadLimit()];
            reader.Expect("}");

            reader.Expect("SECTION_OBJECT_REP");
            reader.Expect("{");
            string group = reader.ReadLine().Replace('\u0002', ' ');
            if (string.IsNullOrWhiteSpace(group)) throw reader.Error("missing object representation group name");
            int color = ReadInteger();
            int visibility = ReadInteger();
            reader.Expect("}");

            reader.Expect("SECTION_OBJECT_REP_BY_ATTRIBUTE");
            reader.Expect("{");
            string attribute = reader.ReadLine().Replace('\u0002', ' ');
            reader.Expect("}");

            ObjectRepresentationRgb? rgb = null;
            if (version == "1.04")
            {
                reader.Expect("SECTION_OBJECT_REP_RGB_VALUE");
                reader.Expect("{");
                (int r, int g, int b) = (ReadInteger(), ReadInteger(), ReadInteger());
                reader.Expect("}");
                if ((r, g, b) != (-1, -1, -1))
                {
                    if ((uint)r > 255 || (uint)g > 255 || (uint)b > 255)
                        throw reader.Error("invalid object representation RGB channels");
                    rgb = new((byte)r, (byte)g, (byte)b);
                }
            }
            rules.Add(new(group, color, visibility, attribute is "" or "(SETTING NOT DEFINED)" ? null : attribute,
                rgb, Array.AsReadOnly(limits)));
        }

        reader.ExpectEnd();
        return (version, rules.AsReadOnly());

        int ReadInteger() => int.TryParse(reader.ReadLine(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int value)
            ? value : throw reader.Error("invalid object representation integer");

        double ReadLimit() => double.TryParse(reader.ReadLine(), NumberStyles.Float, CultureInfo.InvariantCulture, out double value) &&
            double.IsFinite(value) ? value : throw reader.Error("invalid object representation utility limit");
    }
}
