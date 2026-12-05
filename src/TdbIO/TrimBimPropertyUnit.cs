namespace TdbIO;

/// <summary>A project's saved unit declaration for a kind of TrimBIM property.</summary>
/// <param name="Kind">The declared measurement kind.</param>
/// <param name="SourceUnitName">The unit name saved in the project declaration.</param>
/// <param name="SourceUnitsPerCacheUnit">The declared multiplier from the stored property number to the source unit.</param>
/// <param name="SiUnitsPerCacheUnit">The multiplier from the stored property number to coherent SI.</param>
public readonly record struct TrimBimPropertyUnit(TrimBimPropertyKind Kind, string SourceUnitName,
    double SourceUnitsPerCacheUnit, double SiUnitsPerCacheUnit);
