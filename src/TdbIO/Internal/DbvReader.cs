using System.Globalization;
using System.Text;

namespace TdbIO.Internal;

/// <summary>Reads the unpacked bytes of a DBV@ file:
/// <c>"DBV@" n name P[6] marker A[4] records B C K L1[K] L2[K] T[6] C9[T5] sections</c>. Nothing is aligned. Values that
/// differ from the ones always seen are kept with a warning; broken structure is an error.</summary>
internal static class DbvReader
{
    private const uint ListMarker = 0xDBCEC0BC;
    private const uint C9Marker = 0xDBCEC0C9;
    private const int RecordLength = 24;
    private const int C9Length = 20;

    // Signature, name length, a one-byte name, the prologue, the list marker and the list header.
    private const int MinLength = 8 + 1 + 24 + 4 + 16;

    /// <param name="payload">The unpacked bytes of the file.</param>
    /// <param name="warnings">Receives a line for every value that differs from the ones always seen.</param>
    /// <param name="textEncoding">Kept for the typed decoders of the rows (<see cref="TableRow.TextEncoding"/>).</param>
    public static DbvDocument Read(byte[] payload, List<string> warnings, Encoding? textEncoding = null)
    {
        ArgumentNullException.ThrowIfNull(payload);
        ReadOnlySpan<byte> d = payload;
        long length = d.Length;
        if (!d.StartsWith("DBV@"u8)) throw FormatError.At("not a DBV@ file", 0);
        if (length < MinLength) throw FormatError.At(Invariant($"DBV@ data of {length} bytes is shorter than {MinLength}"), 0);

        uint n = Bytes.U32(d, 4);
        if (n < 1 || 8L + n + 24 + 4 > length) throw FormatError.At(Invariant($"DBV@ name length {n} is out of range"), 4);
        ReadOnlySpan<byte> nameBytes = d.Slice(8, (int)n);
        int bad = nameBytes.IndexOfAnyExceptInRange((byte)0x20, (byte)0x7E);
        if (bad >= 0) throw FormatError.At("DBV@ name has a byte that is not printable ASCII", 8 + bad);
        string name = Encoding.ASCII.GetString(nameBytes);

        long p = 8 + n;
        var prologue = ReadU32s(d, p, 6);
        Expect(warnings, prologue[0] == 1, "prologue word P[0]", p);
        for (int i = 2; i <= 4; i++) Expect(warnings, prologue[i] == 0, Invariant($"prologue word P[{i}]"), p + 4 * i);
        Expect(warnings, prologue[5] == 1, "prologue word P[5]", p + 20);
        p += 24;

        if (Bytes.U32(d, p) != ListMarker) throw FormatError.At("unsupported DBV@ layout: the list marker is missing", p);
        p += 4;
        Bytes.Need(p, 16, length, "DBV@ list header");
        var listHeader = ReadU32s(d, p, 4);
        Expect(warnings, listHeader[0] == 0, "list header word A[0]", p);
        Expect(warnings, listHeader[1] == 1, "list header word A[1]", p + 4);
        Expect(warnings, listHeader[2] == 13, "list header word A[2]", p + 8);
        if (listHeader[3] == 0) throw FormatError.At("DBV@ record count word A[3] is 0", p + 12);
        long recordCount = listHeader[3] - 1L;
        p += 16;

        Bytes.Need(p, RecordLength * recordCount, length, "DBV@ GUID records");
        var records = new DbvGuidRecord[recordCount];
        for (int k = 0; k < records.Length; k++, p += RecordLength)
        {
            uint index = Bytes.U32(d, p + 4);
            if (index != k + 1L)
                throw FormatError.At(Invariant($"DBV@ GUID record {k + 1} has the index {index}"), p + 4);
            // .NET reads the first three groups little-endian, which is how the file stores them.
            records[k] = new DbvGuidRecord(Bytes.U32(d, p), index, new Guid(d.Slice((int)p + 8, 16)));
        }

        Bytes.Need(p, 12, length, "DBV@ list lengths");
        long transactionHeaderOffset = p;
        uint b = Bytes.U32(d, p), c = Bytes.U32(d, p + 4), k32 = Bytes.U32(d, p + 8);
        Expect(warnings, c == 5, "word C", p + 4);
        long listLength = k32;
        Bytes.Need(p, 12 + 8 * listLength + 24, length, "DBV@ lists");
        // The step lists are read on request so callers of the table reader retain its permissive behaviour.
        p += 12 + 8 * listLength;

        var t = ReadU32s(d, p, 6);
        if (t[0] != listHeader[3])
            throw FormatError.At(Invariant($"DBV@ word T[0] = {t[0]} differs from the record count word A[3] = {listHeader[3]}"), p);
        Expect(warnings, t[1] == b + (long)TransactionStepReader.CounterUnit * listLength, "word T[1]", p + 4);
        Expect(warnings, t[2] == 0, "word T[2]", p + 8);
        Expect(warnings, t[3] == 0, "word T[3]", p + 12);
        Expect(warnings, t[4] == t[1] - (long)TransactionStepReader.CounterUnit, "word T[4]", p + 16);
        p += 24;

        if (t[5] > (length - p) / C9Length)
            throw FormatError.At(Invariant($"DBV@ C9 record count T[5] = {t[5]} is more than the data can hold"), p - 4);
        var c9 = new DbvC9Record[t[5]];
        for (int i = 0; i < c9.Length; i++, p += C9Length)
        {
            if (Bytes.U32(d, p) != C9Marker) throw FormatError.At(Invariant($"DBV@ C9 record {i} has no C9 marker"), p);
            c9[i] = new DbvC9Record(Bytes.I32(d, p + 4), Bytes.I32(d, p + 8), Bytes.I32(d, p + 12), Bytes.I32(d, p + 16));
            Expect(warnings, c9[i] == new DbvC9Record(0, 1, 0, -1), Invariant($"C9 record {i}"), p + 4);
        }

        var sections = SectionWalker.Walk(payload, (int)p, 0, SectionMode.Dbv, warnings, textEncoding);
        return new DbvDocument(warnings.AsReadOnly(), name, Array.AsReadOnly(prologue), Array.AsReadOnly(listHeader),
            Array.AsReadOnly(records), b, t[1], t[4], Array.AsReadOnly(c9), sections, payload, transactionHeaderOffset);
    }

    internal static IReadOnlyList<DbvTransactionStep> ReadTransactionSteps(ReadOnlySpan<byte> payload,
        long offset, uint first, uint limit, int recordCount)
    {
        if (Bytes.U32(payload, offset + 4) != 5)
            throw FormatError.At("unknown DBV@ transaction index layout", offset + 4);
        uint count = Bytes.U32(payload, offset + 8);
        long sequences = offset + 12;
        if (limit != first + (long)TransactionStepReader.CounterUnit * count)
            throw FormatError.At("DBV@ transaction index has an inconsistent final counter", sequences + 8L * count + 4);
        return TransactionStepReader.Read(payload, sequences, count, first, limit,
            minimumSequence: 1, recordCount, static (sequence, start, next) => new DbvTransactionStep(sequence, start, next));
    }

    internal static IEnumerable<DbvOption> ReadOptions(ReadOnlyMemory<byte> payload, IReadOnlyList<TableSection> sections)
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
                if (row.Marker == 1)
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
        string name = ReadAsciiName(row, nameLength, "option");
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

    private static bool ReadBooleanOption(ReadOnlySpan<byte> payload, long offset) => payload[(int)offset] switch
    {
        0 => false,
        1 => true,
        _ => throw FormatError.At("DBV@ boolean option value is neither 0 nor 1", offset),
    };

    private static uint[] ReadU32s(ReadOnlySpan<byte> d, long at, int count)
    {
        var values = new uint[count];
        for (int i = 0; i < count; i++) values[i] = Bytes.U32(d, at + 4L * i);
        return values;
    }

    // Values other than the ones always seen are kept; the warning names the field and offset, never file text.
    private static void Expect(List<string> warnings, bool usual, string what, long at)
    {
        if (!usual) warnings.Add(Invariant($"DBV@ {what} at offset 0x{at:X} has an unusual value"));
    }

    private static string Invariant(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
