namespace TdbIO.Internal;

internal static class TransactionStepReader
{
    internal const int CounterUnit = 32;

    // Both containers store the sequence numbers first, followed by their signed counter adjustments.
    internal static IReadOnlyList<T> Read<T>(ReadOnlySpan<byte> payload, long sequences, uint count, long first,
        long limit, uint minimumSequence, int recordCount, Func<uint, long, long, T> create)
    {
        long adjustments = sequences + 4L * count;
        var steps = new T[count];
        long position = first;
        for (int i = 0; i < steps.Length; i++)
        {
            long sequenceOffset = sequences + 4L * i;
            uint sequence = Bytes.U32(payload, sequenceOffset);
            if (sequence < minimumSequence || sequence > recordCount)
                throw FormatError.At("transaction index step sequence is outside the record list", sequenceOffset);
            long adjustmentOffset = adjustments + 4L * i;
            int adjustment = Bytes.I32(payload, adjustmentOffset);
            if (adjustment % CounterUnit != 0)
                throw FormatError.At("transaction index counter adjustment is not divisible by 32", adjustmentOffset);
            long next = position + CounterUnit - adjustment;
            steps[i] = create(sequence, position, next);
            position = next;
        }
        if (position != limit)
            throw FormatError.At("transaction index steps do not reach the stored final counter", adjustments + 4L * count + 4);
        return Array.AsReadOnly(steps);
    }
}
