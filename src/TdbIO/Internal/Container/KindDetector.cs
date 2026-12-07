namespace TdbIO.Internal;

/// <summary>Tells the kind of a file from its first bytes.</summary>
internal static class KindDetector
{
    /// <summary>Bytes inflated from a gzip head to classify it; enough for the longest signature.</summary>
    public const int PeekLength = 128;

    /// <summary>The kind of unpacked gzip data, from its first bytes.</summary>
    public static TdbFileKind FromUnpacked(ReadOnlySpan<byte> head)
    {
        if (head.StartsWith("Xsteel"u8))
        {
            if (head.Length < 7) return TdbFileKind.Unknown;
            return head[6] switch
            {
                XsteelHeader.Db1Type => TdbFileKind.Db1,
                XsteelHeader.Db2Type => TdbFileKind.Db2,
                XsteelHeader.DrawingType => TdbFileKind.Drawing,
                XsteelHeader.DrawingDatabaseType => TdbFileKind.DrawingDatabase,
                _ => TdbFileKind.Unknown,
            };
        }
        if (head.StartsWith(IdRangeReader.Signature)) return TdbFileKind.IdRanges;
        if (head.StartsWith(GuidMapperReader.Signature)) return TdbFileKind.GuidMapper;
        if (head.StartsWith("DBV@"u8)) return TdbFileKind.Dbv;
        if (ProfileCatalogReader.HasHeader(head)) return TdbFileKind.ProfileCatalog;
        if (MaterialCatalogReader.HasHeader(head)) return TdbFileKind.MaterialCatalog;
        return ShapeXmlKind(head);
    }

    /// <summary>The kind of a file from its first bytes as stored. Gzip data is classified by its unpacked head.
    /// Reports, property presets and older reference cache files also require a file name.</summary>
    public static TdbFileKind FromRaw(ReadOnlySpan<byte> head, string? fileName)
    {
        TdbFileKind kind;
        if (Gzip.IsGzip(head))
        {
            Span<byte> unpacked = stackalloc byte[PeekLength];
            int n = Gzip.Peek(head, unpacked);
            kind = FromUnpacked(unpacked[..n]);
            if (kind == TdbFileKind.Unknown)
            {
                var cacheKind = LegacyReferenceCacheReader.KindFromName(fileName);
                if (cacheKind != TdbFileKind.Unknown && (n == 0 ? IsEmptyGzip(head)
                    : LegacyReferenceCacheReader.HasRecordHeader(unpacked[..n], cacheKind)))
                    return cacheKind;
            }
        }
        else if (DrawingLayoutHeader.TryRead(head, out _, out _)) kind = TdbFileKind.DrawingLayout;
        else if (DrawingSnapshotHeaderReader.HasHeader(head)) kind = TdbFileKind.DrawingSnapshot;
        else if (TrimBimContainerReader.HasHeader(head)) kind = TdbFileKind.TrimBim;
        else if (head.StartsWith(SqliteHeader.Signature)) kind = TdbFileKind.History;
        else if (Nc1LineReader.HasHeader(head)) kind = TdbFileKind.Nc1;
        else if (IsTemplate(head)) kind = TdbFileKind.Template;
        else if (HasAttributeTitle(head, "TITLE_OBJECT_GROUP"u8)) kind = TdbFileKind.ObjectGroup;
        else if (HasAttributeTitle(head, "REPRESENTATIONS"u8)) kind = TdbFileKind.ObjectRepresentation;
        // Modern rectangular and radial presets share the same text structure.
        else if (fileName?.EndsWith(".grd", StringComparison.OrdinalIgnoreCase) == true &&
            RectangularGridPresetDocument.HasHeader(head)) kind = TdbFileKind.RectangularGridPreset;
        else if (fileName?.EndsWith(".rgrd", StringComparison.OrdinalIgnoreCase) == true &&
            RectangularGridPresetDocument.HasLayoutHeader(head)) kind = TdbFileKind.RadialGridPreset;
        else if (fileName?.EndsWith(".grdp", StringComparison.OrdinalIgnoreCase) == true &&
            GridLinePresetDocument.HasHeader(head)) kind = TdbFileKind.GridLinePreset;
        else if (fileName?.EndsWith(".mvi", StringComparison.OrdinalIgnoreCase) == true &&
            ModelViewPresetDocument.HasHeader(head)) kind = TdbFileKind.ModelViewPreset;
        else
        {
            kind = BoltCatalogReader.Detect(head);
            if (kind == TdbFileKind.Unknown) kind = ShapeXmlKind(head);
        }

        // Gzip data is never a report: Open unpacks it and rejects what it does not recognise.
        if (kind == TdbFileKind.Unknown && !Gzip.IsGzip(head) && fileName != null
            && fileName.EndsWith(".xsr", StringComparison.OrdinalIgnoreCase))
            return TdbFileKind.Report;
        return kind;
    }

    private static bool IsEmptyGzip(ReadOnlySpan<byte> head)
    {
        try
        {
            return Gzip.Unpack(head.ToArray(), maxUnpacked: 0).Length == 0;
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }

    private static ReadOnlySpan<byte> Utf8Bom => [0xEF, 0xBB, 0xBF];

    private static TdbFileKind ShapeXmlKind(ReadOnlySpan<byte> head)
    {
        if (head.StartsWith(Utf8Bom)) head = head[3..];
        head = head.TrimStart(" \t\r\n"u8);
        if (head.StartsWith("<?xml "u8))
        {
            int end = head.IndexOf("?>"u8);
            if (end < 0) return TdbFileKind.Unknown;
            head = head[(end + 2)..].TrimStart(" \t\r\n"u8);
        }
        if (IsRoot(head, "<Polymesh"u8)) return TdbFileKind.ShapeGeometry;
        if (IsRoot(head, "<ImportPart"u8)) return TdbFileKind.ShapeDefinition;
        return TdbFileKind.Unknown;

        static bool IsRoot(ReadOnlySpan<byte> bytes, ReadOnlySpan<byte> name) =>
            bytes.Length > name.Length && bytes.StartsWith(name) && " \t\r\n/>"u8.Contains(bytes[name.Length]);
    }

    // Optional UTF-8 BOM, blanks (space, CR, LF), then the word "template" as a whole identifier.
    private static bool IsTemplate(ReadOnlySpan<byte> head)
    {
        if (head.StartsWith(Utf8Bom)) head = head[3..];
        head = head.TrimStart(" \r\n"u8);
        if (!head.StartsWith("template"u8)) return false;
        return head.Length == 8 || !IsIdentifierByte(head[8]);
    }

    private static bool HasAttributeTitle(ReadOnlySpan<byte> head, ReadOnlySpan<byte> title)
    {
        if (head.StartsWith(Utf8Bom)) head = head[3..];
        head = head.TrimStart(" \t\r\n"u8);
        return head.StartsWith(title) && (head.Length == title.Length || " \t\r\n"u8.Contains(head[title.Length]));
    }

    private static bool IsIdentifierByte(byte b) =>
        b is >= (byte)'A' and <= (byte)'Z' or >= (byte)'a' and <= (byte)'z' or >= (byte)'0' and <= (byte)'9' or (byte)'_';
}
