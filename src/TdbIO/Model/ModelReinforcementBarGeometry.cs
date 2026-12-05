namespace TdbIO;

/// <summary>A supported reinforcing bar or the reference bar of a translated group.</summary>
/// <param name="Grade">The steel grade matched in the supplied catalog.</param>
/// <param name="Size">The bar size matched in the supplied catalog.</param>
/// <param name="ActualDiameter">The actual bar diameter in millimetres.</param>
/// <param name="Path">The straight or bent centerline in model millimetres.</param>
/// <param name="Placement">The translations of a group, or null for a single bar.</param>
public sealed record ModelReinforcementBarGeometry(string Grade, string Size, double ActualDiameter,
    ModelReinforcementPath Path, ModelReinforcementGroupPlacement? Placement);
