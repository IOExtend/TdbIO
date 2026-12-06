using System.Text;

namespace TdbIO.Internal;

internal static class ShapeCatalogArchive
{
    internal static (Guid ShapeId, Guid GeometryId, byte[] Geometry) Read(string path, TdbReadOptions? options)
    {
        long limit = (options ?? TdbReadOptions.Default).MaxUnpackedLength;
        // Three entries, each with one bounded XML header (including LF) and one bounded body.
        long archiveLimit = Math.Min(limit, 6L * TdbFile.TextMaxLength);
        using var stream = File.OpenRead(path);
        byte[] file = InputReader.ReadAll(stream, limit, [], nameof(TdbReadOptions.MaxUnpackedLength));
        byte[] data = Gzip.Unpack(file, archiveLimit);
        int offset = 0;
        ReadOnlySpan<byte> info = ReadEntry(data, ref offset, "INFO");
        using var lines = new StringReader(Encoding.UTF8.GetString(info));
        // INFO starts with the display name, then gives the IDs of the next two entries.
        _ = lines.ReadLine();
        if (!Guid.TryParseExact(lines.ReadLine(), "D", out Guid shapeId) ||
            !Guid.TryParseExact(lines.ReadLine(), "D", out Guid geometryId) ||
            lines.ReadLine() is not null)
            throw FormatError.At("invalid shape archive INFO", offset - info.Length);

        var definition = new ShapeXml(ReadEntry(data, ref offset, $"{shapeId:D}.xml").ToArray());
        var identity = definition.Required(definition.ReadRoot("ImportPart"), "Info");
        var shape = definition.Required(identity, "Guid");
        var geometry = definition.Required(identity, "BrepStorageId");
        if (definition.Identifier(shape, definition.Text(identity, "Guid")) != shapeId)
            throw definition.Error(shape, "the definition shape GUID disagrees with the archive INFO");
        if (definition.Identifier(geometry, definition.Text(identity, "BrepStorageId")) != geometryId)
            throw definition.Error(geometry, "the definition geometry GUID disagrees with the archive INFO");

        ReadOnlySpan<byte> mesh = ReadEntry(data, ref offset, $"{geometryId:D}.xml");
        if (offset != data.Length)
            throw FormatError.At("trailing data in the shape archive", offset);
        return (shapeId, geometryId, mesh.ToArray());
    }

    private static ReadOnlySpan<byte> ReadEntry(byte[] data, ref int offset, string expectedName)
    {
        int end = data.AsSpan(offset, Math.Min(data.Length - offset, TdbFile.TextMaxLength)).IndexOf((byte)'\n');
        if (end < 0)
            throw FormatError.At("missing or oversized shape archive entry header", offset);
        var xml = new ShapeXml(data.AsSpan(offset, end).ToArray());
        var header = xml.ReadRoot("FileInfo");
        if (!xml.Text(header, "Name").Equals(expectedName, StringComparison.OrdinalIgnoreCase))
            throw FormatError.At($"expected shape archive entry '{expectedName}'", offset);
        if (xml.Integer(xml.Required(header, "Compressed")) != 0)
            throw FormatError.At("compressed entries in shape archives are unsupported", offset);
        int length = xml.Integer(xml.Required(header, "Size"));
        if (length < 0 || length > TdbFile.TextMaxLength)
            throw FormatError.At("shape archive entry size is outside the text limit", offset);

        offset += end + 1;
        Bytes.Need(offset, length, data.Length, "shape archive entry");
        ReadOnlySpan<byte> payload = data.AsSpan(offset, length);
        offset += length;
        return payload;
    }
}
