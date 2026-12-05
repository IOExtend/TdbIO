using System.Buffers.Text;
using System.Collections.Frozen;
using TdbIO.Internal;

namespace TdbIO;

/// <summary>Reads saved per-user visibility settings for external model references.</summary>
public static class ReferenceModelVisibility
{
    /// <summary>Reads the visible reference object GUIDs from the REFE records in an <c>xs_user.*</c> file.
    /// GUIDs correspond to <see cref="Db1ReferenceModel.ObjectGuid"/>.</summary>
    /// <param name="userSettings">The contents of the user settings file chosen by the caller.</param>
    /// <returns>The visible GUIDs, or an empty set when the file has no visible records.</returns>
    /// <exception cref="InvalidDataException">A REFE record is malformed or a GUID is repeated.</exception>
    public static IReadOnlySet<Guid> ReadVisibleGuids(ReadOnlySpan<byte> userSettings)
    {
        var entries = new Dictionary<Guid, bool>();
        int offset = userSettings.StartsWith("\uFEFF"u8) ? 3 : 0;
        int lineNumber = 1;
        while (offset < userSettings.Length)
        {
            var remaining = userSettings[offset..];
            int newline = remaining.IndexOf((byte)'\n');
            var line = (newline < 0 ? remaining : remaining[..newline]).Trim(" \t\r"u8);
            int separator = line.IndexOfAny((byte)' ', (byte)'\t');
            int keyLength = separator < 0 ? line.Length : separator;
            if (line[..keyLength].SequenceEqual("REFE"u8))
                ReadEntry(line[keyLength..].TrimStart(" \t"u8), offset, lineNumber, entries);

            if (newline < 0) break;
            offset += newline + 1;
            lineNumber++;
        }
        return entries.Where(entry => entry.Value).Select(entry => entry.Key).ToFrozenSet();
    }

    private static void ReadEntry(ReadOnlySpan<byte> fields, int offset, int lineNumber, Dictionary<Guid, bool> entries)
    {
        const int guidLength = 36;
        if (fields.Length < guidLength + 2 || fields[guidLength] is not ((byte)' ' or (byte)'\t')
            || !Utf8Parser.TryParse(fields[..guidLength], out Guid guid, out int consumed, 'D') || consumed != guidLength)
            throw FormatError.At("Invalid reference model visibility record", offset, lineNumber);

        var flag = fields[(guidLength + 1)..].TrimStart(" \t"u8);
        bool visible;
        if (flag.SequenceEqual("1"u8)) visible = true;
        else if (flag.SequenceEqual("0"u8)) visible = false;
        else throw FormatError.At("Invalid reference model visibility flag", offset, lineNumber);

        if (!entries.TryAdd(guid, visible))
            throw FormatError.At("Repeated reference model visibility GUID", offset, lineNumber);
    }
}
