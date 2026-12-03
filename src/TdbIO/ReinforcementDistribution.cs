namespace TdbIO;

/// <summary>The stored distribution inputs for a reinforcement group.</summary>
public sealed class ReinforcementDistribution
{
    private const int ByBarCount = 2;

    internal ReinforcementDistribution(int? spacingModeCode, IReadOnlyList<double> spacingValues,
        IReadOnlyList<ModelVector3D> placementPoints)
    {
        SpacingModeCode = spacingModeCode;
        SpacingValues = spacingValues;
        PlacementPoints = placementPoints;
    }

    /// <summary>The spacing mode code, when both stored mode fields agree.</summary>
    public int? SpacingModeCode { get; }

    /// <summary>The stored spacing inputs in order. Their meaning depends on the spacing mode.</summary>
    public IReadOnlyList<double> SpacingValues { get; }

    /// <summary>The requested count when the group stores one positive integral value in bar count mode.</summary>
    public int? RequestedBarCount
    {
        get
        {
            if (SpacingModeCode != ByBarCount || SpacingValues.Count != 1) return null;
            double value = SpacingValues[0];
            return value is >= 1 and <= int.MaxValue && value == Math.Truncate(value) ? (int)value : null;
        }
    }

    /// <summary>The stored placement triples in the local coordinate system, including any zero entries.</summary>
    public IReadOnlyList<ModelVector3D> PlacementPoints { get; }
}
