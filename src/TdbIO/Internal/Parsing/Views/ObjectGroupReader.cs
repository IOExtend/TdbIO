namespace TdbIO.Internal;

internal sealed class ObjectGroupReader(string text)
{
    internal (string Version, IReadOnlyList<ObjectGroupRule> Rules) Read()
    {
        var reader = new AttributeTextReader(text);
        reader.ReadTitle("TITLE_OBJECT_GROUP");
        string version = reader.ReadSetting("Version=");
        if (version is not ("1.04" or "1.05"))
            throw new NotSupportedException("Only object group versions 1.04 and 1.05 are supported.");
        int count = reader.ReadCount(reader.ReadSetting("Count="));
        var rules = new List<ObjectGroupRule>();
        for (int i = 0; i < count; i++)
        {
            reader.Expect("SECTION_OBJECT_GROUP");
            reader.Expect("{");
            int opening = reader.ReadCount(reader.ReadLine());
            bool enabled = reader.ReadLine() switch
            {
                "0" => false,
                "1" => true,
                _ => throw reader.Error("invalid object group rule checkbox"),
            };
            string category = reader.ReadLine();
            string property = reader.ReadLine();
            string propertyLabel = reader.ReadLine();
            string comparison = reader.ReadLine();
            string comparisonLabel = reader.ReadLine();
            string value = reader.ReadLine();
            int closing = reader.ReadCount(reader.ReadLine());
            string connector = reader.ReadLine();
            reader.Expect("}");
            rules.Add(new(opening, enabled, category, property, propertyLabel, comparison, comparisonLabel, value, closing, connector));
        }
        reader.ExpectEnd();
        return (version, rules.AsReadOnly());
    }
}
