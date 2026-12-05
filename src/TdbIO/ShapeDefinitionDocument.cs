using TdbIO.Internal;

namespace TdbIO;

/// <summary>A definition from the shape catalog's <c>Shapes</c> directory.</summary>
public sealed class ShapeDefinitionDocument : TdbDocument
{
    private ShapeDefinitionDocument(byte[] payload, string name, Guid shapeId, Guid geometryId,
        ModelVector3D minimum, ModelVector3D maximum, int geometryTypeCode, string? brepType, string fingerprint)
        : base(TdbFileKind.ShapeDefinition, [])
    {
        Payload = payload;
        Name = name;
        ShapeId = shapeId;
        GeometryId = geometryId;
        Minimum = minimum;
        Maximum = maximum;
        GeometryTypeCode = geometryTypeCode;
        BrepType = brepType;
        Fingerprint = fingerprint;
    }

    /// <summary>The version of the shape definition XML.</summary>
    public string Version => "1.0";
    /// <summary>The name stored in the shape catalog.</summary>
    public string Name { get; }
    /// <summary>The shape GUID used by model parts.</summary>
    public Guid ShapeId { get; }
    /// <summary>The geometry storage GUID used in the <c>ShapeGeometries</c> directory.</summary>
    public Guid GeometryId { get; }
    /// <summary>The stored minimum extrema in shape coordinates.</summary>
    public ModelVector3D Minimum { get; }
    /// <summary>The stored maximum extrema in shape coordinates.</summary>
    public ModelVector3D Maximum { get; }
    /// <summary>The stored <c>BrepGeomType</c> code.</summary>
    public int GeometryTypeCode { get; }
    /// <summary>The stored <c>BrepType</c> text, when present.</summary>
    public string? BrepType { get; }
    /// <summary>The stored fingerprint text.</summary>
    public string Fingerprint { get; }
    /// <summary>The complete unpacked XML bytes.</summary>
    public ReadOnlyMemory<byte> Payload { get; }

    /// <summary>Returns the decoded definition as JSON.</summary>
    public string ToJson(bool indented = false) => ShapeJsonWriter.ToJson(WriteJson, indented);

    /// <summary>Writes the decoded definition as UTF-8 JSON without closing the stream.</summary>
    public void WriteJson(Stream stream, bool indented = false) => ShapeJsonWriter.Write(this, stream, indented);

    internal static ShapeDefinitionDocument Create(byte[] payload)
    {
        var xml = new ShapeXml(payload);
        var root = xml.ReadRoot("ImportPart");
        if ((string?)root.Attribute("version") != "1.0")
            throw xml.Error(root, "expected shape definition version 1.0");

        var info = xml.Required(root, "Info");
        var extrema = xml.Required(info, "Extrema");
        var shape = xml.Required(info, "Guid");
        var geometry = xml.Required(info, "BrepStorageId");
        return new(payload, xml.Text(info, "Name"), xml.Identifier(shape, shape.Value),
            xml.Identifier(geometry, geometry.Value), xml.Extrema(xml.Required(extrema, "MinPoint")),
            xml.Extrema(xml.Required(extrema, "MaxPoint")), xml.Integer(xml.Required(info, "BrepGeomType")),
            info.Element("BrepType") is null ? null : xml.Text(info, "BrepType"), xml.Text(info, "Fingerprint"));
    }
}
