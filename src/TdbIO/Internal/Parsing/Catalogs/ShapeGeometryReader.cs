using System.Xml.Linq;

namespace TdbIO.Internal;

internal static class ShapeGeometryReader
{
    internal static ShapeGeometryDocument Read(byte[] payload)
    {
        var xml = new ShapeXml(payload);
        var root = xml.ReadRoot("Polymesh");
        Guid? id = root.Attribute("Guid") is { } guid ? xml.Identifier(guid, guid.Value) : null;
        XElement? container = xml.Optional(root, "Points");
        var direct = root.Elements("Point");
        if (container != null && direct.Any())
            throw xml.Error(container, "shape contains both wrapped and direct points");
        if (container == null && !direct.Any())
            throw xml.Error(root, "missing Points element");
        var points = (container == null ? direct : xml.Children(container, "Point")).Select(xml.Point).ToArray();
        var faces = xml.Children(xml.Required(root, "Faces"), "Face").Select(face => new ShapeGeometryFace(
            Loop(xml.Required(face, "OuterLoop")),
            Array.AsReadOnly(xml.Children(xml.Required(face, "InnerLoops"), "Loop").Select(Loop).ToArray()))).ToArray();
        var edges = xml.Children(xml.Required(root, "Edges"), "Edge").Select(edge => new ShapeGeometryEdge(
            Index(xml.Required(edge, "FirstVertexIndex")), Index(xml.Required(edge, "SecondVertexIndex")),
            xml.Text(edge, "EdgeType"))).ToArray();
        return new(payload, id, points, faces, edges);

        IReadOnlyList<int> Loop(XElement loop)
        {
            int[] indices = xml.Children(loop, "Index").Select(Index).ToArray();
            if (indices.Length < 3)
                throw xml.Error(loop, "shape face loop needs at least three indices");
            return Array.AsReadOnly(indices);
        }

        int Index(XElement element)
        {
            int index = xml.Integer(element);
            if ((uint)index >= (uint)points.Length)
                throw xml.Error(element, "shape vertex index is outside the point list");
            return index;
        }
    }
}
