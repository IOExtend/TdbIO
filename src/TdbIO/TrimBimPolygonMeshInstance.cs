namespace TdbIO;

/// <summary>A stored polygon mesh instance in the local coordinates of a source object.</summary>
/// <param name="ObjectIndex">The index in the object placement vector.</param>
/// <param name="MeshIndex">The index of this instance's mesh in the combined polygon meshes.</param>
/// <param name="Origin">The origin of the mesh in the object's coordinates, in metres for IFC caches.</param>
/// <param name="AxisX">The stored mesh X direction in the object's coordinates.</param>
/// <param name="AxisY">The stored mesh Y direction in the object's coordinates.</param>
public readonly record struct TrimBimPolygonMeshInstance(int ObjectIndex, int MeshIndex, ModelVector3D Origin,
    ModelVector3D AxisX, ModelVector3D AxisY)
{
    /// <summary>The stored instance color and alpha, or null when the appearance palette is empty.</summary>
    public TrimBimColor? Color { get; init; }

    /// <summary>The index of the embedded texture, or null for an untextured instance.</summary>
    public int? TextureIndex { get; init; }

    /// <summary>The saved geometry layer name, or null when the layer vector is absent or empty.</summary>
    public string? LayerName { get; init; }
}
