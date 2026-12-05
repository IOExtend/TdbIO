using System.Globalization;

namespace TdbIO.Internal;

internal sealed class ObjectGroupReader(string text)
{
    private int position;
    private int line;
    private int lineStart;

    internal (string Version, IReadOnlyList<ObjectGroupRule> Rules) Read()
    {
        string title;
        do title = ReadLine(); while (title.Length == 0);
        if (title != "TITLE_OBJECT_GROUP") throw Error("missing object group header");

        Expect("{");
        string version = ReadSetting("Version=");
        if (version != "1.05") throw new NotSupportedException("Only object group version 1.05 is supported.");
        int count = ReadCount(ReadSetting("Count="));
        var rules = new List<ObjectGroupRule>();
        for (int i = 0; i < count; i++)
        {
            Expect("SECTION_OBJECT_GROUP");
            Expect("{");
            int opening = ReadCount(ReadLine());
            bool enabled = ReadLine() switch
            {
                "0" => false,
                "1" => true,
                _ => throw Error("invalid object group rule checkbox"),
            };
            string category = ReadLine();
            string property = ReadLine();
            string propertyLabel = ReadLine();
            string comparison = ReadLine();
            string comparisonLabel = ReadLine();
            string value = ReadLine();
            int closing = ReadCount(ReadLine());
            string connector = ReadLine();
            Expect("}");
            rules.Add(new(opening, enabled, category, property, propertyLabel, comparison, comparisonLabel, value, closing, connector));
        }
        Expect("}");
        if (!text.AsSpan(position).Trim().IsEmpty)
            throw FormatError.At("unexpected content after the object group", position, line + 1);
        return (version, rules.AsReadOnly());
    }

    private void Expect(string token)
    {
        if (ReadLine() != token)
            throw Error("unexpected object group syntax");
    }

    private string ReadSetting(string name)
    {
        string field = ReadLine();
        if (!field.StartsWith(name, StringComparison.Ordinal))
            throw Error("missing object group setting");
        return field[name.Length..].Trim();
    }

    private int ReadCount(string token) => int.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out int count)
        ? count : throw Error("invalid object group count");

    private string ReadLine()
    {
        line++;
        lineStart = position;
        if (position == text.Length) throw Error("object group ends inside a block");

        ReadOnlySpan<char> remaining = text.AsSpan(position);
        int length = remaining.IndexOfAny('\r', '\n');
        if (length < 0)
        {
            position = text.Length;
            return remaining.Trim().ToString();
        }

        position += length + 1;
        if (remaining[length] == '\r' && position < text.Length && text[position] == '\n')
            position++;
        return remaining[..length].Trim().ToString();
    }

    private InvalidDataException Error(string message) => FormatError.At(message, lineStart, line);
}
