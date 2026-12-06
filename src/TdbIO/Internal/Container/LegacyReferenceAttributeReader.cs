using System.Collections.ObjectModel;

namespace TdbIO.Internal;

internal static partial class LegacyReferenceCacheReader
{
    private const int AttributeHeaderSize = 8;
    private const uint ObjectNameAttribute = 29;
    private const uint ObjectMetadataAttribute = 31;
    private const uint ObjectMaterialAttribute = 33;
    private const int ObjectMaterialTailSize = 5;
    private const int ObjectNameTailSize = 96;
    private const int ObjectHistoryTextCount = 13;
    private const int ObjectHistoryFixedSize = 21;

    public static LegacyReferenceAttributesDocument ReadAttributes(byte[] data)
    {
        var labels = new Dictionary<uint, LegacyReferenceObjectLabel>();
        var materialNames = new Dictionary<uint, string>();
        var seen = new HashSet<(uint ObjectId, uint Kind)>();
        foreach (var (_, body, size) in ReadRecords(data))
        {
            if (size < AttributeHeaderSize) throw FormatError.At("Invalid reference cache attribute size", body - 4);
            uint objectId = Bytes.U32(data, body);
            uint kind = Bytes.U32(data, body + sizeof(uint));
            if (kind is not (ObjectNameAttribute or ObjectMetadataAttribute or ObjectMaterialAttribute)) continue;
            if (!seen.Add((objectId, kind)))
                throw FormatError.At(kind == ObjectMaterialAttribute ? "Duplicate reference cache object material attribute"
                    : "Duplicate reference cache object label attribute", body);

            int offset = body + AttributeHeaderSize;
            int end = body + size;
            if (kind == ObjectNameAttribute)
            {
                string? name = ReadAttributeText(data, ref offset, end);
                if (end - offset != ObjectNameTailSize) throw FormatError.At("Invalid reference cache object name record length", offset);
                labels.TryAdd(objectId, new LegacyReferenceObjectLabel(name, null, null));
                continue;
            }

            if (kind == ObjectMaterialAttribute)
            {
                string? name = ReadAttributeText(data, ref offset, end);
                if (end - offset != ObjectMaterialTailSize)
                    throw FormatError.At("Invalid reference cache object material record length", offset);
                if (name != null) materialNames.Add(objectId, name);
                continue;
            }

            // The three label fields follow the saved history strings and its fixed-width fields.
            for (int i = 0; i < ObjectHistoryTextCount; i++)
                offset += sizeof(uint) + ReadAttributeTextLength(data, offset, end);
            Bytes.Need(offset, ObjectHistoryFixedSize, end, "Reference cache object history");
            offset += ObjectHistoryFixedSize;
            var label = new LegacyReferenceObjectLabel(ReadAttributeText(data, ref offset, end),
                ReadAttributeText(data, ref offset, end), ReadAttributeText(data, ref offset, end));
            if (offset != end) throw FormatError.At("Invalid reference cache object label record length", offset);
            labels[objectId] = label;
        }
        return new LegacyReferenceAttributesDocument(new ReadOnlyDictionary<uint, LegacyReferenceObjectLabel>(labels),
            new ReadOnlyDictionary<uint, string>(materialNames));
    }

    private static string? ReadAttributeText(byte[] data, ref int offset, int end)
    {
        int length = ReadAttributeTextLength(data, offset, end);
        int start = offset + sizeof(uint);
        offset = start + length;
        return length == 0 ? null : Bytes.LengthDelimitedText(data, start, length, Utf16Encoding);
    }

    private static int ReadAttributeTextLength(byte[] data, int offset, int end)
    {
        Bytes.Need(offset, sizeof(uint), end, "Reference cache text length");
        long length = 2L * Bytes.U32(data, offset);
        Bytes.Need(offset + sizeof(uint), length, end, "Reference cache text");
        return (int)length;
    }
}
