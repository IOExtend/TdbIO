namespace TdbIO.Internal;

internal static class Db1IdListReader
{
    internal const int TableKey = 102;
    internal const int ExpectedRowSize = 60;

    internal static IEnumerable<(int Id, long Offset)> Read(ILookup<int, TableRow> blocks, TableRow row,
        int fieldOffset, string context)
    {
        int id = Bytes.I32(row.Body.Span, fieldOffset);
        if (id == 0) yield break;
        long linkOffset = row.Offset + 1 + fieldOffset;
        const int nextOffset = 4;
        const int countOffset = 8;
        const int firstElementOffset = 20;
        var seen = new HashSet<int>();
        while (id != 0)
        {
            if (!seen.Add(id))
                throw FormatError.At($"cycle in {context} list blocks", linkOffset);
            if (TableRowIndex.FindUnique(blocks, id) is not { } block)
                throw FormatError.At($"missing or ambiguous {context} list block", linkOffset);
            long offset = block.Offset + 1;
            int count = Bytes.I32(block.Body.Span, countOffset);
            if (count < 0 || count > (block.Body.Length - firstElementOffset) / sizeof(int))
                throw FormatError.At($"invalid {context} list count", offset + countOffset);
            for (int i = 0; i < count; i++)
            {
                int at = firstElementOffset + i * sizeof(int);
                int value = Bytes.I32(block.Body.Span, at);
                if (value <= 0)
                    throw FormatError.At($"invalid {context} list identifier", offset + at);
                yield return (value, offset + at);
            }
            id = Bytes.I32(block.Body.Span, nextOffset);
            linkOffset = offset + nextOffset;
        }
    }
}
