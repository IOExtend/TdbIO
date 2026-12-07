namespace TdbIO.Internal;

/// <summary>Reads the recognized option sections in DBV@ model and drawing settings.</summary>
internal static class DbvOptionReader
{
    internal static IEnumerable<DbvOption> Read(ReadOnlyMemory<byte> payload, IReadOnlyList<TableSection> sections)
    {
        foreach (var section in sections)
        {
            int descriptorCount = section.RowSize switch
            {
                86 or 2130 => 10,
                98 or 114 => 12,
                _ => 0,
            };
            var descriptors = section.Descriptors;
            if (descriptorCount == 0 || descriptors.Count != descriptorCount ||
                descriptors[0] != 1 || descriptors[1] != 1 || descriptors.Skip(2).Any(static value => value != 0))
                continue;

            foreach (var row in section.Rows)
                if (DbvReader.IsDataMarker(row.Marker))
                    yield return ReadOption(payload.Span, row);
        }
    }

    private static DbvOption ReadOption(ReadOnlySpan<byte> payload, TableRow row)
    {
        const int nameLength = 64;
        const int valueOffset = 72;
        const int textLength = 1024;
        long bodyOffset = row.Offset + 1;
        long value = bodyOffset + valueOffset;
        string name = DbvRowReader.ReadAsciiName(row, nameLength, "option");
        uint field0 = Bytes.U32(payload, bodyOffset);
        return row.Body.Length switch
        {
            86 => new DbvOption<bool>(row, name, field0, ReadBooleanOption(payload, value), ReadBooleanOption(payload, value + 1)),
            98 => new DbvOption<int>(row, name, field0, Bytes.I32(payload, value), Bytes.I32(payload, value + 4)),
            114 => new DbvOption<double>(row, name, field0, Bytes.F64(payload, value), Bytes.F64(payload, value + 8)),
            _ => new DbvOption<string>(row, name, field0, Bytes.Text(payload, value, textLength, row.TextEncoding),
                Bytes.Text(payload, value + textLength, textLength, row.TextEncoding)),
        };
    }

    private static bool ReadBooleanOption(ReadOnlySpan<byte> payload, long offset) => payload[(int)offset] switch
    {
        0 => false,
        1 => true,
        _ => throw FormatError.At("DBV@ boolean option value is neither 0 nor 1", offset),
    };
}
