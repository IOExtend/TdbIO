namespace TdbIO;

/// <summary>A stored polygon contour in a TRB8 mesh.</summary>
/// <param name="VertexCount">The number of entries in the contour.</param>
/// <param name="VertexIndices">The zero-based mesh-local indices in stored contour order.</param>
public readonly record struct TrimBimPolygon(int VertexCount, IEnumerable<ushort> VertexIndices);
