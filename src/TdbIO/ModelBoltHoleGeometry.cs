namespace TdbIO;

/// <summary>The confirmed bolt passages and their available round hole rims.</summary>
/// <param name="Passages">The passages in native order.</param>
/// <param name="RoundHoleRims">The available rims at first endpoints, in passage order.</param>
public readonly record struct ModelBoltHoleGeometry(IReadOnlyList<ModelBoltPassage> Passages,
    IReadOnlyList<ModelBoltRoundHoleRim> RoundHoleRims)
{
    /// <summary>The available rims at second endpoints, in passage order.</summary>
    public IReadOnlyList<ModelBoltRoundHoleRim> RoundHoleExitRims { get; internal init; } = [];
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
