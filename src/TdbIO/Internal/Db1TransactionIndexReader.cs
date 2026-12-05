namespace TdbIO.Internal;

internal static class Db1TransactionIndexReader
{
    internal static Db1TransactionIndex Read(ReadOnlySpan<byte> payload, long offset, IReadOnlyList<IdMapEntry> idMap)
    {
        int idMapCount = idMap.Count;
        long end = SectionWalker.FindTransactionIndexEnd(payload);
        // The id-map reader already checked the first word (5).
        Bytes.Need(offset, 8, end, "transaction index header");
        uint count = Bytes.U32(payload, offset + 4);
        long sequences = offset + 8;
        long tail = sequences + 8L * count;
        if (tail + 24 > end)
            throw FormatError.At("transaction index count runs past the table area", offset + 4);
        if ((end - tail) % 4 != 0)
            throw FormatError.At("transaction index tail has an incomplete word", end - (end - tail) % 4);
        if (Bytes.U32(payload, tail) != idMapCount + 1L)
            throw FormatError.At("transaction index tail count differs from the id-map count", tail);

        long limit = Bytes.I32(payload, tail + 4);
        long first = limit - TransactionStepReader.CounterUnit * (long)count;
        if (Bytes.U32(payload, end - 12) != 0)
            throw FormatError.At("expected zero before the last transaction index counter", end - 12);
        if (Bytes.I32(payload, end - 8) != limit - TransactionStepReader.CounterUnit)
            throw FormatError.At("inconsistent last transaction index counter", end - 8);
        if (Bytes.U32(payload, end - 4) != 2)
            throw FormatError.At("transaction index must end before two boundary records", end - 4);

        var trailing = new List<uint>();
        for (long p = tail + 8; p < end - 12; p += 4)
        {
            uint sequence = Bytes.U32(payload, p);
            if (sequence == 0 && p == end - 16) break;
            if (sequence == 0 || sequence > idMapCount)
                throw FormatError.At("transaction index tail sequence is outside the id map", p);
            trailing.Add(sequence);
        }

        var steps = TransactionStepReader.Read(payload, sequences, count, first, limit,
            minimumSequence: 0, idMapCount, static (sequence, start, next) => new Db1TransactionStep(sequence, start, next));
        return new Db1TransactionIndex(first, limit, steps, trailing.AsReadOnly(), idMap);
    }
}
