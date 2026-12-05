namespace TdbIO.Internal;

/// <summary>Reads rowid tables from the main file of a SQLite database.</summary>
internal sealed class SqliteTableReader
{
    private readonly byte[] _file;
    private readonly int _pageSize;
    private readonly int _usable;
    private readonly HashSet<uint> _visited = [];

    internal SqliteTableReader(byte[] file)
    {
        if (!file.AsSpan().StartsWith("SQLite format 3\0"u8))
            throw FormatError.At("not an SQLite 3 database", 0);
        Bytes.Need(0, HistoryReader.HeadLength, file.Length, "SQLite header");
        int size = Bytes.U16BE(file, 16);
        _pageSize = size == 1 ? 65536 : size;
        _usable = _pageSize - file[20];
        if (_pageSize < 512 || (_pageSize & (_pageSize - 1)) != 0 || _usable < 480)
            throw FormatError.At("invalid SQLite page size", 16);
        if (file.Length % _pageSize != 0)
            throw FormatError.At("incomplete SQLite page", file.Length - file.Length % _pageSize);
        uint count = Bytes.U32BE(file, 28);
        if (count != 0 && Bytes.U32BE(file, 24) == Bytes.U32BE(file, 92) && count != file.Length / _pageSize)
            throw FormatError.At("SQLite page count does not match the file length", 28);
        if (file[18] is not (1 or 2) || file[19] is not (1 or 2))
            throw FormatError.At("unsupported SQLite read or write version", 18);
        if (Bytes.U32BE(file, 56) != 1)
            throw FormatError.At("expected a UTF-8 SQLite database", 56);
        _file = file;
    }

    internal delegate void VisitRow(long rowId, ReadOnlySpan<byte> payload, int offset);

    internal void ReadRows(uint root, VisitRow visit)
    {
        var remaining = new Stack<(uint PageNumber, int PointerOffset)>();
        remaining.Push((root, 0));
        long? previousRowId = null;
        while (remaining.TryPop(out var entry))
        {
            int pageStart = TakePage(entry.PageNumber, entry.PointerOffset);
            ReadOnlySpan<byte> page = _file.AsSpan(pageStart, _usable);
            int header = entry.PageNumber == 1 ? HistoryReader.HeadLength : 0;
            bool interior = page[header] == 5;
            if (!interior && page[header] != 13)
                throw FormatError.At("expected a SQLite rowid table page", pageStart + header);

            int cells = Bytes.U16BE(page, header + 3);
            int pointers = header + (interior ? 12 : 8);
            int content = Bytes.U16BE(page, header + 5);
            if (content == 0) content = 65536;
            if (content < pointers + cells * 2 || content > _usable)
                throw FormatError.At("invalid SQLite cell area", pageStart + header + 5);

            if (interior)
            {
                int right = header + 8;
                remaining.Push((Bytes.U32BE(page, right), pageStart + right));
                for (int i = cells - 1; i >= 0; i--)
                {
                    int cell = CellOffset(i, 5);
                    remaining.Push((Bytes.U32BE(page, cell), pageStart + cell));
                }
            }
            else
            {
                for (int i = 0; i < cells; i++)
                {
                    int cell = CellOffset(i, 2);
                    ReadLeafCell(page, pageStart, cell, ref previousRowId, visit);
                }
            }

            int CellOffset(int index, int width)
            {
                int pointer = pointers + index * 2;
                int position = Bytes.U16BE(_file, pageStart + pointer);
                if (position < content || position > _usable - width)
                    throw FormatError.At("invalid SQLite cell pointer", pageStart + pointer);
                return position;
            }
        }
    }

    private void ReadLeafCell(ReadOnlySpan<byte> page, int pageStart, int cell, ref long? previousRowId,
        VisitRow visit)
    {
        int cursor = cell;
        ulong size = ReadVarint(page, ref cursor, pageStart);
        long rowId = unchecked((long)ReadVarint(page, ref cursor, pageStart));
        if (rowId <= previousRowId) throw FormatError.At("out-of-order SQLite row ID", pageStart + cell);
        previousRowId = rowId;
        if (size > (ulong)_file.Length)
            throw FormatError.At("invalid SQLite record size", pageStart + cell);
        if (size <= (ulong)(_usable - 35))
        {
            Bytes.Need(pageStart + cursor, (int)size, pageStart + page.Length, "SQLite record");
            visit(rowId, page.Slice(cursor, (int)size), pageStart + cursor);
            return;
        }

        // SQLite keeps a calculated prefix in the leaf and stores the remainder on overflow pages.
        int minimum = (_usable - 12) * 32 / 255 - 23;
        int local = minimum + ((int)size - minimum) % (_usable - 4);
        if (local > _usable - 35) local = minimum;
        Bytes.Need(pageStart + cursor, local + 4, pageStart + page.Length, "SQLite record and overflow pointer");

        byte[] payload = new byte[(int)size];
        page.Slice(cursor, local).CopyTo(payload);
        int pointer = pageStart + cursor + local;
        uint next = Bytes.U32BE(_file, pointer);
        while (local < payload.Length)
        {
            int pageOffset = TakePage(next, pointer);
            int length = Math.Min(_usable - 4, payload.Length - local);
            _file.AsSpan(pageOffset + 4, length).CopyTo(payload.AsSpan(local));
            local += length;
            pointer = pageOffset;
            next = Bytes.U32BE(_file, pointer);
        }
        if (next != 0) throw FormatError.At("unexpected SQLite overflow page", pointer);
        visit(rowId, payload, pageStart + cursor);
    }

    private int TakePage(uint number, int pointer)
    {
        if (number == 0 || number > _file.Length / _pageSize || !_visited.Add(number))
            throw FormatError.At("invalid or repeated SQLite page reference", pointer);
        return ((int)number - 1) * _pageSize;
    }

    internal static ulong ReadVarint(ReadOnlySpan<byte> bytes, ref int cursor, int offset)
    {
        ulong value = 0;
        for (int i = 0; i < 9 && cursor < bytes.Length; i++)
        {
            byte current = bytes[cursor++];
            if (i == 8) return (value << 8) | current;
            value = (value << 7) | (uint)(current & 127);
            if ((current & 128) == 0) return value;
        }
        throw FormatError.At("incomplete SQLite varint", offset + cursor);
    }
}
