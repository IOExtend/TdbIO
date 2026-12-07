using System.Text;

namespace TdbIO.Internal;

internal static class DbvRowReader
{
    internal static string ReadAsciiName(TableRow row, int width, string kind)
    {
        const int nameOffset = 4;
        var field = row.Body.Span.Slice(nameOffset, width);
        int end = field.IndexOf((byte)0);
        long offset = row.Offset + 1 + nameOffset;
        if (end <= 0)
            throw FormatError.At($"DBV@ {kind} name must be nonempty and zero-terminated", offset);

        int bad = field[..end].IndexOfAnyExceptInRange((byte)0x20, (byte)0x7E);
        if (bad >= 0)
            throw FormatError.At($"DBV@ {kind} name has a byte that is not printable ASCII", offset + bad);
        return Encoding.ASCII.GetString(field[..end]);
    }
}
