namespace TdbIO;

/// <summary>A material interval on a bolt axis confirmed by both mirrored split-plate solutions.</summary>
/// <param name="PatternPointIndex">The zero-based index in the stored bolt point list.</param>
/// <param name="Part">The part that contains the interval.</param>
/// <param name="Start">The endpoint on the negative side along the split plate normal, in model millimetres.</param>
/// <param name="End">The endpoint on the positive side along the split plate normal, in model millimetres.</param>
public readonly record struct ModelBoltSplitPlatePassage(
    int PatternPointIndex, ModelPart Part, ModelVector3D Start, ModelVector3D End);
