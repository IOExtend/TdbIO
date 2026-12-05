using TdbIO.Internal;

namespace TdbIO;

/// <summary>The transaction counter and id-map references stored before the tables in a model database.</summary>
public sealed class Db1TransactionIndex
{
    private readonly IReadOnlyList<IdMapEntry> _idMap;
    private readonly int[] _idMapOffsets;

    internal Db1TransactionIndex(long firstTimeId, long endTimeIdExclusive,
        IReadOnlyList<Db1TransactionStep> steps, IReadOnlyList<uint> trailingSequences, IReadOnlyList<IdMapEntry> idMap)
    {
        FirstTimeId = firstTimeId;
        EndTimeIdExclusive = endTimeIdExclusive;
        Steps = steps;
        TrailingSequences = trailingSequences;
        Ranges = BuildRanges(steps);

        _idMap = idMap;
        _idMapOffsets = new int[idMap.Count];
        // The reader validates sequence numbers as a permutation of 1 through the map size.
        for (int i = 0; i < idMap.Count; i++)
            _idMapOffsets[idMap[i].Sequence - 1] = i;

        var entries = new IdMapEntry[trailingSequences.Count];
        for (int i = 0; i < entries.Length; i++)
            entries[i] = idMap[_idMapOffsets[trailingSequences[i] - 1]];
        TrailingEntries = Array.AsReadOnly(entries);

        if (steps.Count > 0 && FindIdMapEntry(steps[^1].IdMapSequence) is { } entry && entry.Value == firstTimeId)
        {
            FirstTimeIdEntry = entry;
            FinalAllocationTimeIdCount = ReadFinalAllocationTimeIdCount(entry);
        }
    }

    /// <summary>The initial value of the counter.</summary>
    public long FirstTimeId { get; }

    /// <summary>The entry referenced by the final step if its stored value equals <see cref="FirstTimeId"/>.
    /// Null when the index has no such reference.</summary>
    public IdMapEntry? FirstTimeIdEntry { get; }

    /// <summary>The final value of the counter and the exclusive upper bound of the TimeId space.</summary>
    public long EndTimeIdExclusive { get; }

    /// <summary>The stored size of the last allocation before rounding up to a multiple of 32.
    /// Null when the final three ranges do not use the recognized id-map layout.</summary>
    public int? FinalAllocationTimeIdCount { get; }

    /// <summary>The signed counter steps in file order, including stationary and backward steps.</summary>
    public IReadOnlyList<Db1TransactionStep> Steps { get; }

    /// <summary>The surviving TimeId ranges after applying the counter steps in file order. A backward step
    /// removes the portion it crosses, and a later advance can assign that portion to another id-map sequence.</summary>
    public IReadOnlyList<Db1TransactionRange> Ranges { get; }

    /// <summary>The id-map sequence numbers stored after the counter steps, in file order, keeping repeats.</summary>
    public IReadOnlyList<uint> TrailingSequences { get; }

    /// <summary>The resolved entries for <see cref="TrailingSequences"/>, in file order, keeping repeats.</summary>
    public IReadOnlyList<IdMapEntry> TrailingEntries { get; }

    /// <summary>Finds the stored id-map entry for a step or range sequence. Returns null for zero or a missing sequence.</summary>
    public IdMapEntry? FindIdMapEntry(uint sequence) => sequence == 0 || sequence > _idMapOffsets.Length
        ? null
        : _idMap[_idMapOffsets[sequence - 1]];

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

    private int? ReadFinalAllocationTimeIdCount(IdMapEntry finalEntry)
    {
        const int unit = TransactionStepReader.CounterUnit;
        if (finalEntry.Sequence != _idMap.Count ||
            Ranges is not [.., var countRange, var unitRange, var finalRange] ||
            countRange.IdMapSequence + 2 != finalEntry.Sequence ||
            unitRange.IdMapSequence + 1 != finalEntry.Sequence ||
            finalRange.IdMapSequence != finalEntry.Sequence ||
            unitRange.EndTimeIdExclusive - unitRange.StartTimeId != unit ||
            FindIdMapEntry(unitRange.IdMapSequence) is not { Value: 1 } ||
            FindIdMapEntry(countRange.IdMapSequence) is not { Value: > 0 } countEntry)
            return null;

        long roundedCount = (countEntry.Value + (unit - 1L)) / unit * unit;
        return roundedCount == finalRange.EndTimeIdExclusive - finalRange.StartTimeId ? countEntry.Value : null;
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
