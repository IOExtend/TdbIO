using System.Globalization;

namespace TdbIO.Internal;

internal static class Db2NumberingReader
{
    public static IReadOnlyList<Db2NumberingSeries> Read(IReadOnlyList<Db2Record> records)
    {
        const int rowSize = 80;
        const int labelSize = 52;
        var series = new List<Db2NumberingSeries>();
        foreach (var record in records)
        {
            if (record.Key != 22 || record.RowSize != rowSize) continue;
            var rows = record.Rows.Span;
            for (int offset = 0; offset < rows.Length; offset += 1 + rowSize)
            {
                if (rows[offset] != 4) continue;
                var body = rows.Slice(offset + 1, rowSize);
                int length = body[..labelSize].IndexOf((byte)0);
                if (length < 0) continue;
                long markerOffset = record.RowsOffset + offset;
                string label = Bytes.DecodeText(body[..length], markerOffset + 1, encoding: null);
                int slash = label.LastIndexOf('/');
                if (slash < 0 || !int.TryParse(label.AsSpan(slash + 1), NumberStyles.AllowLeadingSign,
                        CultureInfo.InvariantCulture, out int startNumber))
                    continue;

                series.Add(new Db2NumberingSeries(markerOffset, label, label[..slash], startNumber,
                    Bytes.U32(body, 52), Bytes.U32(body, 56), Bytes.U32(body, 72)));
            }
        }
        return series.AsReadOnly();
    }
}
