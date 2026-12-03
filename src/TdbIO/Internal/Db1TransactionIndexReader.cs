namespace TdbIO.Internal;

internal static class Db1TransactionIndexReader
{
    private const int CounterUnit = 32;

    internal static Db1TransactionIndex Read(ReadOnlySpan<byte> payload, long offset, int idMapCount)
    {
        long end = SectionWalker.FindTransactionIndexEnd(payload);
        // The id-map reader already checked the first word (5).
        Bytes.Need(offset, 8, end, "transaction index header");
        uint count = Bytes.U32(payload, offset + 4);
        long sequences = offset + 8;
        long adjustments = sequences + 4L * count;
        long tail = adjustments + 4L * count;
        if (tail + 24 > end)
            throw FormatError.At("transaction index count runs past the table area", offset + 4);
        if ((end - tail) % 4 != 0)
            throw FormatError.At("transaction index tail has an incomplete word", end - (end - tail) % 4);
        if (Bytes.U32(payload, tail) != idMapCount + 1L)
            throw FormatError.At("transaction index tail count differs from the id-map count", tail);

        long limit = Bytes.I32(payload, tail + 4);
        long first = limit - CounterUnit * (long)count;
        if (Bytes.U32(payload, end - 12) != 0)
            throw FormatError.At("expected zero before the last transaction index counter", end - 12);
        if (Bytes.I32(payload, end - 8) != limit - CounterUnit)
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

        var steps = new Db1TransactionStep[count];
        long position = first;
        for (int i = 0; i < steps.Length; i++)
        {
            uint sequence = Bytes.U32(payload, sequences + 4L * i);
            if (sequence > idMapCount)
                throw FormatError.At("transaction index step sequence is outside the id map", sequences + 4L * i);
            long at = adjustments + 4L * i;
            int adjustment = Bytes.I32(payload, at);
            if (adjustment % CounterUnit != 0)
                throw FormatError.At("transaction index counter adjustment is not divisible by 32", at);
            long next = position + CounterUnit - adjustment;
            steps[i] = new Db1TransactionStep(sequence, position, next);
            position = next;
        }
        if (position != limit)
            throw FormatError.At("transaction index steps do not reach the stored final counter", tail + 4);

        return new Db1TransactionIndex(first, limit, Array.AsReadOnly(steps), trailing.AsReadOnly());
    }
}
