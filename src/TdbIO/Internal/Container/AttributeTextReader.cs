using System.Globalization;

namespace TdbIO.Internal;

internal sealed class AttributeTextReader(string text)
{
    private int position;
    private int line;
    private int lineStart;

    internal void ReadTitle(string expected)
    {
        string title;
        do title = ReadLine(); while (title.Length == 0);
        if (title != expected) throw Error("missing Tekla attributes header");
        Expect("{");
    }

    internal void ExpectEnd()
    {
        Expect("}");
        if (!text.AsSpan(position).Trim().IsEmpty)
            throw FormatError.At("unexpected content after the Tekla attributes", position, line + 1);
    }

    internal void Expect(string token)
    {
        if (ReadLine() != token)
            throw Error("unexpected Tekla attributes syntax");
    }

    internal string ReadSetting(string name)
    {
        string field = ReadLine();
        if (!field.StartsWith(name, StringComparison.Ordinal))
            throw Error("missing Tekla attributes setting");
        return field[name.Length..].Trim();
    }

    internal int ReadCount(string token) => int.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out int count)
        ? count : throw Error("invalid Tekla attributes count");

    internal string ReadLine()
    {
        line++;
        lineStart = position;
        if (position == text.Length) throw Error("Tekla attributes end inside a block");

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

    internal InvalidDataException Error(string message) => FormatError.At(message, lineStart, line);
}
