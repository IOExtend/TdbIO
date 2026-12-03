namespace TdbIO;

/// <summary>Translations of straight reinforcing bars from the group's reference path.</summary>
public sealed class ModelStraightReinforcementGroup
{
    private readonly ModelReinforcementGroupPlacement placement;

    internal ModelStraightReinforcementGroup(ModelReinforcementGroupPlacement placement) => this.placement = placement;

    /// <summary>The number of physical bars.</summary>
    public int BarCount => placement.BarCount;

    /// <summary>The translation of the last bar from the reference path, in model millimetres.</summary>
    public ModelVector3D LastOffset => placement.LastOffset;

    /// <summary>The translation of a physical bar from the reference path, in model millimetres.</summary>
    /// <param name="index">The zero-based index of the bar in distribution order.</param>
    public ModelVector3D GetOffset(int index) => placement.GetOffset(index);
}
