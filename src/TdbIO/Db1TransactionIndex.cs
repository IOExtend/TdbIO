namespace TdbIO;

/// <summary>The transaction counter and id-map references stored before the tables in a model database.</summary>
public sealed class Db1TransactionIndex
{
    internal Db1TransactionIndex(long firstTimeId, long endTimeIdExclusive,
        IReadOnlyList<Db1TransactionStep> steps, IReadOnlyList<uint> trailingSequences)
    {
        FirstTimeId = firstTimeId;
        EndTimeIdExclusive = endTimeIdExclusive;
        Steps = steps;
        TrailingSequences = trailingSequences;
    }

    /// <summary>The initial value of the counter.</summary>
    public long FirstTimeId { get; }

    /// <summary>The final value of the counter and the exclusive upper bound of the TimeId space.</summary>
    public long EndTimeIdExclusive { get; }

    /// <summary>The signed counter steps in file order, including stationary and backward steps.</summary>
    public IReadOnlyList<Db1TransactionStep> Steps { get; }

    /// <summary>The id-map sequence numbers stored after the counter steps, in file order, keeping repeats.</summary>
    public IReadOnlyList<uint> TrailingSequences { get; }
}

/// <summary>A change to the TimeId counter stored in the transaction index.</summary>
/// <param name="IdMapSequence">The associated id-map entry's sequence number, or zero when no entry is associated.</param>
/// <param name="StartTimeId">The counter value before the step.</param>
/// <param name="NextTimeId">The counter value after the step. It can be greater than, equal to, or less than the start.</param>
public readonly record struct Db1TransactionStep(uint IdMapSequence, long StartTimeId, long NextTimeId);
