namespace TdbIO;

/// <summary>Uniform translations of a straight reinforcing bar from its reference path.</summary>
public sealed class ModelStraightReinforcementGroup
{
    internal ModelStraightReinforcementGroup(int barCount, ModelVector3D lastOffset)
    {
        BarCount = barCount;
        LastOffset = lastOffset;
    }

    /// <summary>The number of physical bars.</summary>
    public int BarCount { get; }

    /// <summary>The translation from the first to the last bar, in model millimetres.</summary>
    public ModelVector3D LastOffset { get; }

    /// <summary>The translation of a physical bar from the reference path, in model millimetres.</summary>
    /// <param name="index">The zero-based index of the bar in distribution order.</param>
    public ModelVector3D GetOffset(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, BarCount);
        double fraction = (double)index / (BarCount - 1);
        return new ModelVector3D(LastOffset.X * fraction, LastOffset.Y * fraction, LastOffset.Z * fraction);
    }
}
