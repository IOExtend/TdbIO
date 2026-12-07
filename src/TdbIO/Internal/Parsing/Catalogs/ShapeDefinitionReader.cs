namespace TdbIO.Internal;

internal static class ShapeDefinitionReader
{
    internal static ShapeDefinitionDocument Read(byte[] payload)
    {
        var xml = new ShapeXml(payload);
        var root = xml.ReadRoot("ImportPart");
        string? version = (string?)root.Attribute("version");
        if (version is not (null or "1.0"))
            throw xml.Error(root, "expected shape definition version 1.0");

        var info = xml.Required(root, "Info");
        var extrema = xml.Required(info, "Extrema");
        var shape = xml.Required(info, "Guid");
        var geometry = xml.Required(info, "BrepStorageId");
        bool legacy = version is null;
        bool? isSolid = legacy ? xml.Boolean(xml.Required(info, "IsSolid")) : null;
        ShapeCoordinateSystem? coordinateSystem = legacy && xml.Optional(info, "CoordSys") is { } axes
            ? new(xml.VectorAttributes(xml.Required(axes, "Origin"), omitZeroComponents: true),
                xml.VectorAttributes(xml.Required(axes, "AxisX"), omitZeroComponents: true),
                xml.VectorAttributes(xml.Required(axes, "AxisY"), omitZeroComponents: true))
            : null;

        return new(payload, version ?? string.Empty, xml.Text(info, "Name"), xml.Identifier(shape, shape.Value),
            xml.Identifier(geometry, geometry.Value),
            xml.VectorAttributes(xml.Required(extrema, "MinPoint"), omitZeroComponents: legacy),
            xml.VectorAttributes(xml.Required(extrema, "MaxPoint"), omitZeroComponents: legacy),
            legacy ? 0 : xml.Integer(xml.Required(info, "BrepGeomType")),
            info.Element("BrepType") is null ? null : xml.Text(info, "BrepType"),
            legacy ? string.Empty : xml.Text(info, "Fingerprint"), isSolid, coordinateSystem);
    }
}
