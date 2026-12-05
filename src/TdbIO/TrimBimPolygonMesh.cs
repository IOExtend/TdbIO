namespace TdbIO;

/// <summary>A stored polygon mesh in a TRB8 cache.</summary>
/// <param name="MeshIndex">The index in the combined polygon meshes, with plain meshes first.</param>
/// <param name="VertexCount">The number of vertices in the mesh.</param>
/// <param name="Vertices">The stored mesh-local vertices in index order.</param>
/// <param name="Polygons">The outer contours followed by the hole contours, in stored order.</param>
public readonly record struct TrimBimPolygonMesh(int MeshIndex, int VertexCount, IEnumerable<ModelVector3D> Vertices,
    IEnumerable<TrimBimPolygon> Polygons)
{
    /// <summary>The stored normal of each vertex, in the same order as <see cref="Vertices"/>, when present.</summary>
    public IEnumerable<ModelVector3D>? Normals { get; init; }

    /// <summary>The stored texture coordinate of each vertex, in the same order as <see cref="Vertices"/>, when present.</summary>
    public IEnumerable<TrimBimTextureCoordinate>? TextureCoordinates { get; init; }
}

/// <summary>A stored texture coordinate in a TrimBIM mesh.</summary>
/// <param name="U">The stored U coordinate.</param>
/// <param name="V">The stored V coordinate.</param>
public readonly record struct TrimBimTextureCoordinate(float U, float V);
