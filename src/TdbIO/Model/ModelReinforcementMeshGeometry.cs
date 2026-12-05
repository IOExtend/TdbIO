namespace TdbIO;

/// <summary>Physical axes and catalog sizes of a supported bent reinforcement mesh.</summary>
public sealed class ModelReinforcementMeshGeometry
{
    private readonly Func<int, ModelStraightReinforcementAxis> axisAt;

    internal ModelReinforcementMeshGeometry(ModelReinforcementBarGeometry crossBars, string longitudinalSize,
        double longitudinalDiameter, int longitudinalCount, Func<int, ModelStraightReinforcementAxis> axisAt)
    {
        CrossBars = crossBars;
        LongitudinalSize = longitudinalSize;
        LongitudinalDiameter = longitudinalDiameter;
        LongitudinalCount = longitudinalCount;
        this.axisAt = axisAt;
    }

    /// <summary>The common bent profile, cross-bar diameter and translations in model millimetres.</summary>
    public ModelReinforcementBarGeometry CrossBars { get; }

    /// <summary>The longitudinal bar size label from the reinforcement catalog.</summary>
    public string LongitudinalSize { get; }

    /// <summary>The catalog diameter of a longitudinal bar in millimetres.</summary>
    public double LongitudinalDiameter { get; }

    /// <summary>The number of straight longitudinal bars.</summary>
    public int LongitudinalCount { get; }

    /// <summary>Gets a straight longitudinal axis in model millimetres by its zero-based index.</summary>
    /// <param name="index">The station along the bent profile, in distribution order.</param>
    /// <returns>The straight longitudinal axis.</returns>
    public ModelStraightReinforcementAxis GetLongitudinalAxis(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, LongitudinalCount);
        return axisAt(index);
    }
}
