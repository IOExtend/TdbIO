namespace TdbIO.Internal;

internal static class Db1OwnerRecordReader
{
    internal static IReadOnlyList<Db1OwnerRecord> Read(ReadOnlySpan<byte> payload, IReadOnlyList<TableSection> sections)
    {
        var owners = new List<Db1OwnerRecord>();
        foreach (var section in sections)
        {
            if (section.Key != 62 || section.RowSize is not (164 or 180)) continue;
            foreach (var row in section.Rows)
            {
                if (!row.IsActive) continue;
                long body = row.Offset + 1;
                owners.Add(new(row, Bytes.I32(payload, body),
                    Bytes.Text(payload, body + 4, 80, row.TextEncoding, row.Text?.CodePage),
                    Bytes.Text(payload, body + 84, 80, row.TextEncoding, row.Text?.CodePage),
                    section.RowSize == 180 ? Bytes.Guid(payload, body + 164) : null));
            }
        }
        return owners.AsReadOnly();
    }
}
