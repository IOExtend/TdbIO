namespace TdbIO;

/// <summary>The displacements that fit a placed straight section to its assigned end planes.</summary>
/// <param name="Axis">The unit direction along the reference axis from start to end.</param>
/// <param name="StartNormal">The outward normal for the fitted start face, when assigned.</param>
/// <param name="EndNormal">The outward normal for the fitted end face, when assigned.</param>
/// <param name="Displacements">The axial displacements in the order of the supplied vertices.</param>
public readonly record struct ModelStraightSectionFit(ModelVector3D Axis, ModelVector3D? StartNormal,
    ModelVector3D? EndNormal, IReadOnlyList<ModelStraightSectionDisplacement> Displacements);

/// <summary>An axial displacement for a point on either end face of a straight section.</summary>
/// <param name="Millimetres">The signed distance to move along the reference axis.</param>
/// <param name="IsStart">Whether this point is on the start face.</param>
public readonly record struct ModelStraightSectionDisplacement(double Millimetres, bool IsStart);
