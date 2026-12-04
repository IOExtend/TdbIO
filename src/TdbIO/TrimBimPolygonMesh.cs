namespace TdbIO;

/// <summary>A stored polygon mesh in a TRB8 cache.</summary>
/// <param name="MeshIndex">The index in the polygon mesh vector.</param>
/// <param name="VertexCount">The number of vertices in the mesh.</param>
/// <param name="Vertices">The stored mesh-local vertices in index order.</param>
/// <param name="Polygons">The outer contours followed by the hole contours, in stored order.</param>
public readonly record struct TrimBimPolygonMesh(int MeshIndex, int VertexCount, IEnumerable<ModelVector3D> Vertices,
    IEnumerable<TrimBimPolygon> Polygons);
