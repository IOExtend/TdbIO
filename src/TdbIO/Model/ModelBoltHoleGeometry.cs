namespace TdbIO;

/// <summary>The confirmed bolt passages and their available opening rims.</summary>
/// <param name="Passages">The passages in native order.</param>
/// <param name="RoundHoleRims">The available rims at first endpoints, in passage order.</param>
public readonly record struct ModelBoltHoleGeometry(IReadOnlyList<ModelBoltPassage> Passages,
    IReadOnlyList<ModelBoltRoundHoleRim> RoundHoleRims)
{
    /// <summary>The available rims at second endpoints, in passage order.</summary>
    public IReadOnlyList<ModelBoltRoundHoleRim> RoundHoleExitRims { get; internal init; } = [];

    /// <summary>The available centered slot rims at first endpoints, in passage order.</summary>
    public IReadOnlyList<ModelBoltSlotRim> SlotRims { get; internal init; } = [];

    /// <summary>The available centered slot rims at second endpoints, in passage order.</summary>
    public IReadOnlyList<ModelBoltSlotRim> SlotExitRims { get; internal init; } = [];
}

/// <summary>A centered slot outline projected along the bolt axis onto a resolved boundary plane.</summary>
/// <param name="Passage">The associated passage.</param>
/// <param name="RadiusAlong">The projected radial vector along the slot.</param>
/// <param name="RadiusAcross">The projected radial vector transverse to the slot.</param>
/// <param name="HalfExtension">The projected offset from the slot center to one rounded end's center.</param>
public readonly record struct ModelBoltSlotRim(ModelBoltPassage Passage, ModelVector3D RadiusAlong,
    ModelVector3D RadiusAcross, ModelVector3D HalfExtension)
{
    internal bool AtSecondEndpoint { get; init; }

    /// <summary>The saved end of the cutter beyond the second boundary of the matched leg, in model millimetres.</summary>
    public ModelVector3D? ExtendedCutEnd { get; internal init; }

    /// <summary>The associated endpoint on the slot boundary plane, in model millimetres.</summary>
    public ModelVector3D Center => AtSecondEndpoint ? Passage.Second : Passage.First;
}

/// <summary>The analytic rim of a round hole on a supported planar face.</summary>
/// <param name="Passage">The associated passage.</param>
/// <param name="RadiusX">The projected first radial vector in model millimetres.</param>
/// <param name="RadiusY">The projected second radial vector in model millimetres.</param>
public readonly record struct ModelBoltRoundHoleRim(ModelBoltPassage Passage, ModelVector3D RadiusX, ModelVector3D RadiusY)
{
    internal bool AtSecondEndpoint { get; init; }

    /// <summary>The rim centre in model millimetres.</summary>
    public ModelVector3D Center => AtSecondEndpoint ? Passage.Second : Passage.First;
}
