namespace TdbIO;

/// <summary>The stored dimensions and pitches of a supported bent reinforcement mesh.</summary>
/// <param name="CrossSize">The catalog size label of the bent bars.</param>
/// <param name="LongitudinalSize">The catalog size label of the straight bars.</param>
/// <param name="CrossSpacing">Distance between bent bars along the longitudinal direction, in millimetres.</param>
/// <param name="LongitudinalSpacing">Distance between straight bars along the developed bend, in millimetres.</param>
/// <param name="Width">Stored developed width in millimetres.</param>
/// <param name="Length">Stored longitudinal length in millimetres.</param>
/// <param name="FirstCrossBarStation">The offset of the first bent bar along the longitudinal direction, in millimetres.</param>
/// <param name="FirstLongitudinalBarStation">The offset of the first straight bar along the developed bend, in millimetres.</param>
/// <param name="CrossBarsBelow">Whether bent bars lie below the longitudinal layer in the stored cross-bar convention.</param>
public sealed record ModelReinforcementMeshDefinition(string CrossSize, string LongitudinalSize,
    double CrossSpacing, double LongitudinalSpacing, double Width, double Length,
    double FirstCrossBarStation, double FirstLongitudinalBarStation, bool CrossBarsBelow);
