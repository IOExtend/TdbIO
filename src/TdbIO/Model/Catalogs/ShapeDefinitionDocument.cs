using TdbIO.Internal;

namespace TdbIO;

/// <summary>A definition from the shape catalog's <c>Shapes</c> directory.</summary>
public sealed class ShapeDefinitionDocument : TdbDocument
{
    internal ShapeDefinitionDocument(byte[] payload, string version, string name, Guid shapeId, Guid geometryId,
        ModelVector3D minimum, ModelVector3D maximum, int geometryTypeCode, string? brepType, string fingerprint,
        bool? isSolid, ShapeCoordinateSystem? coordinateSystem)
        : base(TdbFileKind.ShapeDefinition, [])
    {
        Payload = payload;
        Version = version;
        Name = name;
        ShapeId = shapeId;
        GeometryId = geometryId;
        Minimum = minimum;
        Maximum = maximum;
        GeometryTypeCode = geometryTypeCode;
        BrepType = brepType;
        Fingerprint = fingerprint;
        IsSolid = isSolid;
        CoordinateSystem = coordinateSystem;
    }

    /// <summary>The stored XML version, or an empty string for an unversioned definition.</summary>
    public string Version { get; }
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
    /// <summary>The stored <c>BrepGeomType</c> code, or zero in an unversioned definition.</summary>
    public int GeometryTypeCode { get; }
    /// <summary>The stored <c>BrepType</c> text, when present.</summary>
    public string? BrepType { get; }
    /// <summary>The stored fingerprint text, or an empty string in an unversioned definition.</summary>
    public string Fingerprint { get; }
    /// <summary>The stored solid flag in a legacy definition, when present.</summary>
    public bool? IsSolid { get; }
    /// <summary>The saved coordinate system of a legacy definition, when present.</summary>
    public ShapeCoordinateSystem? CoordinateSystem { get; }
    /// <summary>The complete unpacked XML bytes.</summary>
    public ReadOnlyMemory<byte> Payload { get; }

    /// <summary>Returns the decoded definition as JSON.</summary>
    public string ToJson(bool indented = false) => ShapeJsonWriter.ToJson(WriteJson, indented);

    /// <summary>Writes the decoded definition as UTF-8 JSON without closing the stream.</summary>
    public void WriteJson(Stream stream, bool indented = false) => ShapeJsonWriter.Write(this, stream, indented);

    internal static ShapeDefinitionDocument Create(byte[] payload) => ShapeDefinitionReader.Read(payload);
}

/// <summary>The coordinate system stored in a shape definition.</summary>
/// <param name="Origin">The stored origin.</param>
/// <param name="AxisX">The stored X axis vector.</param>
/// <param name="AxisY">The stored Y axis vector.</param>
public readonly record struct ShapeCoordinateSystem(ModelVector3D Origin, ModelVector3D AxisX, ModelVector3D AxisY);
