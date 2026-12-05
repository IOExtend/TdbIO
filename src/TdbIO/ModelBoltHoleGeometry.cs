namespace TdbIO;

/// <summary>The confirmed bolt passages and the round hole rims resolved on their entry planes.</summary>
/// <param name="Passages">The passages in native order.</param>
/// <param name="RoundHoleRims">The available rims in passage order.</param>
public readonly record struct ModelBoltHoleGeometry(IReadOnlyList<ModelBoltPassage> Passages,
    IReadOnlyList<ModelBoltRoundHoleRim> RoundHoleRims);

/// <summary>The analytic rim of a round hole on a supported planar base face.</summary>
/// <param name="Passage">The associated passage. Its first endpoint is the centre of the rim.</param>
/// <param name="RadiusX">The projected first radial vector in model millimetres.</param>
/// <param name="RadiusY">The projected second radial vector in model millimetres.</param>
public readonly record struct ModelBoltRoundHoleRim(ModelBoltPassage Passage, ModelVector3D RadiusX, ModelVector3D RadiusY);
