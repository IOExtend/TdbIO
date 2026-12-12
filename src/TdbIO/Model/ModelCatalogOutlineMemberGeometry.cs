namespace TdbIO;

/// <summary>The placed geometry of a supported fixed catalog profile or parametric profile in model millimetres.</summary>
/// <param name="Outline">The catalog or parametric boundary and circular through holes in section coordinates.</param>
/// <param name="StartOrigin">The stored origin of the first section.</param>
/// <param name="EndOrigin">The translated origin of the last section.</param>
/// <param name="Axis">The unit direction from start to end.</param>
/// <param name="SectionXAxis">The unit direction of positive catalog section X.</param>
/// <param name="SectionYAxis">The unit direction of positive catalog section Y.</param>
public readonly record struct ModelCatalogOutlineMemberGeometry(ProfileCatalogOutline Outline,
    ModelVector3D StartOrigin, ModelVector3D EndOrigin, ModelVector3D Axis,
    ModelVector3D SectionXAxis, ModelVector3D SectionYAxis);
