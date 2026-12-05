namespace TdbIO;

/// <summary>The stored distribution inputs for a reinforcement group.</summary>
public sealed class ReinforcementDistribution
{
    internal const int ByExactSpacing = 1;
    internal const int ByBarCount = 2;
    internal const int FlexibleEnds = 6;

    internal ReinforcementDistribution(int? spacingModeCode, IReadOnlyList<double> spacingValues,
        IReadOnlyList<ModelVector3D> placementPoints, int? definitionBarCount = null)
    {
        SpacingModeCode = spacingModeCode;
        SpacingValues = spacingValues;
        PlacementPoints = placementPoints;
        DefinitionBarCount = definitionBarCount;
    }

    internal int? DefinitionBarCount { get; }

    /// <summary>The spacing mode code, when both stored mode fields agree.</summary>
    public int? SpacingModeCode { get; }

    /// <summary>The stored spacing inputs in order. Their meaning depends on the spacing mode.</summary>
    public IReadOnlyList<double> SpacingValues { get; }

    /// <summary>The requested count stored in the spacing list or definition in bar count mode.</summary>
    public int? RequestedBarCount
    {
        get
        {
            if (SpacingModeCode != ByBarCount) return null;
            if (SpacingValues.Count == 0) return DefinitionBarCount;
            if (SpacingValues.Count != 1) return null;
            double value = SpacingValues[0];
            return value is >= 1 and <= int.MaxValue && value == Math.Truncate(value) ? (int)value : null;
        }
    }

    /// <summary>The stored placement triples in the local coordinate system, including any zero entries.</summary>
    public IReadOnlyList<ModelVector3D> PlacementPoints { get; }
}
