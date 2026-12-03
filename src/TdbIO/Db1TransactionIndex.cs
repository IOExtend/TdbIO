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
        Ranges = BuildRanges(steps);
    }

    /// <summary>The initial value of the counter.</summary>
    public long FirstTimeId { get; }

    /// <summary>The final value of the counter and the exclusive upper bound of the TimeId space.</summary>
    public long EndTimeIdExclusive { get; }

    /// <summary>The signed counter steps in file order, including stationary and backward steps.</summary>
    public IReadOnlyList<Db1TransactionStep> Steps { get; }

    /// <summary>The surviving TimeId ranges after applying the counter steps in file order. A backward step
    /// removes the portion it crosses, and a later advance can assign that portion to another id-map sequence.</summary>
    public IReadOnlyList<Db1TransactionRange> Ranges { get; }

    /// <summary>The id-map sequence numbers stored after the counter steps, in file order, keeping repeats.</summary>
    public IReadOnlyList<uint> TrailingSequences { get; }

    /// <summary>Finds the surviving range that contains <paramref name="timeId"/>, or null if it is outside the ranges.</summary>
    public Db1TransactionRange? FindRange(long timeId)
    {
        int lower = 0;
        int upper = Ranges.Count;
        while (lower < upper)
        {
            int middle = lower + (upper - lower) / 2;
            var candidate = Ranges[middle];
            if (timeId < candidate.StartTimeId)
                upper = middle;
            else if (timeId >= candidate.EndTimeIdExclusive)
                lower = middle + 1;
            else
                return candidate;
        }
        return null;
    }

    private static IReadOnlyList<Db1TransactionRange> BuildRanges(IReadOnlyList<Db1TransactionStep> steps)
    {
        var ranges = new List<Db1TransactionRange>();
        foreach (var step in steps)
        {
            long next = step.NextTimeId;
            if (next > step.StartTimeId)
            {
                ranges.Add(new(step.IdMapSequence, step.StartTimeId, next));
            }
            else if (next < step.StartTimeId)
            {
                while (ranges.Count > 0 && ranges[^1].StartTimeId >= next)
                    ranges.RemoveAt(ranges.Count - 1);
                if (ranges.Count > 0)
                    ranges[^1] = ranges[^1] with { EndTimeIdExclusive = next };
            }
        }
        return ranges.AsReadOnly();
    }
}

/// <summary>A change to the TimeId counter stored in the transaction index.</summary>
/// <param name="IdMapSequence">The associated id-map entry's sequence number, or zero when no entry is associated.</param>
/// <param name="StartTimeId">The counter value before the step.</param>
/// <param name="NextTimeId">The counter value after the step. It can be greater than, equal to, or less than the start.</param>
public readonly record struct Db1TransactionStep(uint IdMapSequence, long StartTimeId, long NextTimeId);

/// <summary>A surviving half-open interval of TimeIds.</summary>
/// <param name="IdMapSequence">The associated id-map sequence number, or zero when no entry is associated.</param>
/// <param name="StartTimeId">The first TimeId in the interval.</param>
/// <param name="EndTimeIdExclusive">The first TimeId after the interval.</param>
public readonly record struct Db1TransactionRange(uint IdMapSequence, long StartTimeId, long EndTimeIdExclusive);
