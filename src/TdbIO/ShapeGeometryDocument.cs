using TdbIO.Internal;

namespace TdbIO;

/// <summary>A <c>Polymesh</c> from the shape catalog's <c>ShapeGeometries</c> directory.</summary>
public sealed class ShapeGeometryDocument : TdbDocument
{
    private ShapeGeometryDocument(byte[] payload, Guid? geometryId, ModelVector3D[] points,
        ShapeGeometryFace[] faces, ShapeGeometryEdge[] edges)
        : base(TdbFileKind.ShapeGeometry, [])
    {
        Payload = payload;
        GeometryId = geometryId;
        Points = Array.AsReadOnly(points);
        Faces = Array.AsReadOnly(faces);
        Edges = Array.AsReadOnly(edges);
    }

    /// <summary>The optional geometry GUID written in the XML root.</summary>
    public Guid? GeometryId { get; }
    /// <summary>The stored points in shape coordinates and file order.</summary>
    public IReadOnlyList<ModelVector3D> Points { get; }
    /// <summary>The stored polygon faces, including holes.</summary>
    public IReadOnlyList<ShapeGeometryFace> Faces { get; }
    /// <summary>The explicit edges stored in the geometry file.</summary>
    public IReadOnlyList<ShapeGeometryEdge> Edges { get; }
    /// <summary>The complete unpacked XML bytes.</summary>
    public ReadOnlyMemory<byte> Payload { get; }

    /// <summary>Returns the decoded geometry as JSON.</summary>
    public string ToJson(bool indented = false) => ShapeJsonWriter.ToJson(WriteJson, indented);

    /// <summary>Writes the decoded geometry as UTF-8 JSON without closing the stream.</summary>
    public void WriteJson(Stream stream, bool indented = false) => ShapeJsonWriter.Write(this, stream, indented);

    internal static ShapeGeometryDocument Create(byte[] payload)
    {
        var xml = new ShapeXml(payload);
        var root = xml.ReadRoot("Polymesh");
        Guid? id = root.Attribute("Guid") is { } guid ? xml.Identifier(guid, guid.Value) : null;
        var points = xml.Children(xml.Required(root, "Points"), "Point").Select(xml.Point).ToArray();
        var faces = xml.Children(xml.Required(root, "Faces"), "Face").Select(face => new ShapeGeometryFace(
            Loop(xml.Required(face, "OuterLoop")),
            Array.AsReadOnly(xml.Children(xml.Required(face, "InnerLoops"), "Loop").Select(Loop).ToArray()))).ToArray();
        var edges = xml.Children(xml.Required(root, "Edges"), "Edge").Select(edge => new ShapeGeometryEdge(
            Index(xml.Required(edge, "FirstVertexIndex")), Index(xml.Required(edge, "SecondVertexIndex")),
            xml.Text(edge, "EdgeType"))).ToArray();
        return new(payload, id, points, faces, edges);

        IReadOnlyList<int> Loop(System.Xml.Linq.XElement loop)
        {
            int[] indices = xml.Children(loop, "Index").Select(Index).ToArray();
            if (indices.Length < 3)
                throw xml.Error(loop, "shape face loop needs at least three indices");
            return Array.AsReadOnly(indices);
        }

        int Index(System.Xml.Linq.XElement element)
        {
            int index = xml.Integer(element);
            if ((uint)index >= (uint)points.Length)
                throw xml.Error(element, "shape vertex index is outside the point list");
            return index;
        }
    }
}

/// <summary>The stored zero-based point indices of a polygon face.</summary>
/// <param name="OuterLoop">The indices of its outer boundary in file order.</param>
/// <param name="InnerLoops">The inner boundaries in file order.</param>
public readonly record struct ShapeGeometryFace(IReadOnlyList<int> OuterLoop, IReadOnlyList<IReadOnlyList<int>> InnerLoops);

/// <summary>A stored shape edge and its classification.</summary>
/// <param name="FirstVertexIndex">The first zero-based point index.</param>
/// <param name="SecondVertexIndex">The second zero-based point index.</param>
/// <param name="EdgeType">The stored edge classification text.</param>
public readonly record struct ShapeGeometryEdge(int FirstVertexIndex, int SecondVertexIndex, string EdgeType);
