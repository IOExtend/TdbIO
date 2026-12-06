namespace TdbIO;

/// <summary>The source of a resolved segment along a bolt axis.</summary>
public enum ModelBoltPassageSource
{
    /// <summary>The segment was resolved from the base geometry of the linked part.</summary>
    BaseGeometry,

    /// <summary>The segment was resolved as part of a split-plate layout.</summary>
    SplitPlate,

    /// <summary>The nominal leg boundaries of a bolt opening whose axis reaches the interior of a bent plate crease.</summary>
    BentPlateCrease,

    /// <summary>The nominal web boundaries of a bolt opening at an I-section root fillet.</summary>
    ISectionWebFillet,

    /// <summary>The full width of an I-section flange at its junction with the web.</summary>
    ISectionFlangeWidth,
}

/// <summary>A resolved interval along one point of a stored bolt pattern.</summary>
/// <param name="PatternPointIndex">The zero-based index of the stored bolt pattern point.</param>
/// <param name="Part">The linked part crossed by the bolt.</param>
/// <param name="First">The first endpoint in model millimetres.</param>
/// <param name="Second">The second endpoint in model millimetres.</param>
/// <param name="Source">The geometry used to resolve the interval and its endpoint order.</param>
public readonly record struct ModelBoltPassage(int PatternPointIndex, ModelPart Part, ModelVector3D First,
    ModelVector3D Second, ModelBoltPassageSource Source);
