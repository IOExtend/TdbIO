namespace TdbIO;

/// <summary>A straight variable-length group with equally spaced axes in model millimetres.</summary>
public sealed class ModelVariableReinforcementGeometry
{
    private readonly ModelStraightReinforcementAxis _first;
    private readonly ModelStraightReinforcementAxis _last;

    internal ModelVariableReinforcementGeometry(string grade, string size, double actualDiameter, int count,
        ModelStraightReinforcementAxis first, ModelStraightReinforcementAxis last)
    {
        Grade = grade;
        Size = size;
        ActualDiameter = actualDiameter;
        BarCount = count;
        _first = first;
        _last = last;
    }

    /// <summary>The stored grade matched in the supplied catalog.</summary>
    public string Grade { get; }

    /// <summary>The stored size matched in the supplied catalog.</summary>
    public string Size { get; }

    /// <summary>The actual bar diameter in millimetres.</summary>
    public double ActualDiameter { get; }

    /// <summary>The number of bars from the first to the last stored station, inclusive.</summary>
    public int BarCount { get; }

    /// <summary>Returns the straight axis at a zero-based station.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The index is outside the group's bar count.</exception>
    public ModelStraightReinforcementAxis GetAxis(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, BarCount);
        if (index == 0) return _first;
        if (index == BarCount - 1) return _last;
        double fraction = (double)index / (BarCount - 1);
        return new(Interpolate(_first.Start, _last.Start, fraction), Interpolate(_first.End, _last.End, fraction));
    }

    private static ModelVector3D Interpolate(ModelVector3D first, ModelVector3D last, double fraction) =>
        new(first.X + (last.X - first.X) * fraction,
            first.Y + (last.Y - first.Y) * fraction,
            first.Z + (last.Z - first.Z) * fraction);
}
