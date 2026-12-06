using System.Buffers.Text;
using System.Collections.Frozen;
using TdbIO.Internal;

namespace TdbIO;

/// <summary>Reads individually saved settings from a caller-selected <c>xs_user.*</c> file.</summary>
public static class XsUserSettings
{
    /// <summary>Reads the saved current-phase number from the PHAS record.</summary>
    /// <param name="userSettings">The contents of the user settings file chosen by the caller.</param>
    /// <returns>The stored number, or null if the file has no PHAS record.</returns>
    /// <exception cref="InvalidDataException">A PHAS record is malformed or repeated.</exception>
    public static int? ReadCurrentPhaseNumber(ReadOnlySpan<byte> userSettings)
    {
        int? phase = null;
        var reader = new RecordReader(userSettings);
        while (reader.MoveNext())
        {
            if (!reader.Key.SequenceEqual("PHAS"u8)) continue;
            if (!Utf8Parser.TryParse(reader.Fields, out int number, out int consumed) || consumed != reader.Fields.Length)
                throw FormatError.At("Invalid current phase number", reader.Offset, reader.LineNumber);
            if (phase.HasValue)
                throw FormatError.At("Repeated current phase record", reader.Offset, reader.LineNumber);
            phase = number;
        }
        return phase;
    }

    internal static IReadOnlySet<Guid> ReadVisibleReferenceGuids(ReadOnlySpan<byte> userSettings)
    {
        var entries = new Dictionary<Guid, bool>();
        var reader = new RecordReader(userSettings);
        while (reader.MoveNext())
        {
            if (reader.Key.SequenceEqual("REFE"u8))
                ReadReferenceVisibility(reader.Fields, reader.Offset, reader.LineNumber, entries);
        }
        return entries.Where(entry => entry.Value).Select(entry => entry.Key).ToFrozenSet();
    }

    private static void ReadReferenceVisibility(ReadOnlySpan<byte> fields, int offset, int lineNumber, Dictionary<Guid, bool> entries)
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

    private ref struct RecordReader
    {
        private readonly ReadOnlySpan<byte> _source;
        private int _nextOffset;

        internal RecordReader(ReadOnlySpan<byte> source)
        {
            _source = source;
            _nextOffset = source.StartsWith("\uFEFF"u8) ? 3 : 0;
        }

        internal int Offset { get; private set; }
        internal int LineNumber { get; private set; }
        internal ReadOnlySpan<byte> Key { get; private set; }
        internal ReadOnlySpan<byte> Fields { get; private set; }

        internal bool MoveNext()
        {
            if (_nextOffset >= _source.Length) return false;
            Offset = _nextOffset;
            LineNumber++;
            var remaining = _source[Offset..];
            int newline = remaining.IndexOf((byte)'\n');
            _nextOffset = newline < 0 ? _source.Length : Offset + newline + 1;

            var line = (newline < 0 ? remaining : remaining[..newline]).Trim(" \t\r"u8);
            int separator = line.IndexOfAny((byte)' ', (byte)'\t');
            int keyLength = separator < 0 ? line.Length : separator;
            Key = line[..keyLength];
            Fields = line[keyLength..].TrimStart(" \t"u8);
            return true;
        }
    }
}
