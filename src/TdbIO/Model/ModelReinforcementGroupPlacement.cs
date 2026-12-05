namespace TdbIO;

/// <summary>Translations of reinforcing bars from the group's reference path.</summary>
public sealed class ModelReinforcementGroupPlacement
{
    private readonly IReadOnlyList<ModelVector3D>? offsets;
    private readonly ModelVector3D? firstOffset;
    private readonly ModelVector3D interiorStart;
    private readonly ModelVector3D interiorStep;

    internal ModelReinforcementGroupPlacement(IReadOnlyList<ModelVector3D> offsets)
        : this(offsets.Count, offsets[^1])
    {
        this.offsets = offsets;
    }

    internal ModelReinforcementGroupPlacement(int barCount, ModelVector3D lastOffset)
    {
        BarCount = barCount;
        LastOffset = lastOffset;
    }

    internal ModelReinforcementGroupPlacement(int barCount, ModelVector3D firstOffset, ModelVector3D interiorStart,
        ModelVector3D interiorStep, ModelVector3D lastOffset) : this(barCount, lastOffset)
    {
        this.firstOffset = firstOffset;
        this.interiorStart = interiorStart;
        this.interiorStep = interiorStep;
    }

    /// <summary>The number of physical bars.</summary>
    public int BarCount { get; }

    /// <summary>The translation of the last bar from the reference path, in model millimetres.</summary>
    public ModelVector3D LastOffset { get; }

    internal bool HasFirstOffset => firstOffset.HasValue;

    /// <summary>The translation of a physical bar from the reference path, in model millimetres.</summary>
    /// <param name="index">The zero-based index of the bar in distribution order.</param>
    public ModelVector3D GetOffset(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, BarCount);
        if (offsets is not null) return offsets[index];
        if (firstOffset is { } first)
        {
            if (index == 0) return first;
            if (index == BarCount - 1) return LastOffset;
            int step = index - 1;
            return new(interiorStart.X + interiorStep.X * step, interiorStart.Y + interiorStep.Y * step,
                interiorStart.Z + interiorStep.Z * step);
        }
        if (BarCount == 1) return default;
        double fraction = (double)index / (BarCount - 1);
        return new ModelVector3D(LastOffset.X * fraction, LastOffset.Y * fraction, LastOffset.Z * fraction);
    }
}
