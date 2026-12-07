using System.Text;

using static TdbIO.Internal.LegacyReferenceCacheReader;

namespace TdbIO.Internal;

internal static partial class LegacyReferenceRecordReader
{
    private const uint ImportMessageRecord = 3;
    private const uint ClassCountRecord = 4;
    private const uint PrimitiveCountRecord = 5;
    private const uint CacheBoundsRecord = 6;
    private const int ImportMessageHeaderSize = 2 * sizeof(uint);
    private const int ClassCountRecordSize = 4 * sizeof(uint);
    private const int PrimitiveCountRecordSize = 5 * sizeof(uint);
    private const int CacheBoundsRecordSize = sizeof(uint) + 6 * sizeof(double);
    private static readonly Encoding InfoTextEncoding = new UTF8Encoding(false, true);

    public static LegacyReferenceInfoDocument ReadInfo(byte[] data)
    {
        var messages = new List<string>();
        var counts = new List<LegacyReferenceClassCount>();
        LegacyReferencePrimitiveCounts? primitives = null;
        LegacyReferenceCacheBounds? bounds = null;
        int unsupported = 0;
        var ids = new HashSet<uint>();
        foreach (var (id, body, size) in ReadRecords(data))
        {
            if (size < sizeof(uint)) throw FormatError.At("Missing reference cache info record kind", body);
            if (!ids.Add(id)) throw FormatError.At("Duplicate reference cache info ID", body - RecordHeaderSize);
            switch (Bytes.U32(data, body))
            {
                case ImportMessageRecord:
                    if (size < ImportMessageHeaderSize ||
                        Bytes.U32(data, body + sizeof(uint)) != size - ImportMessageHeaderSize)
                        throw FormatError.At("Invalid reference cache import message length", body);
                    messages.Add(Bytes.LengthDelimitedText(data, body + ImportMessageHeaderSize,
                        size - ImportMessageHeaderSize, InfoTextEncoding));
                    break;
                case ClassCountRecord:
                    if (size != ClassCountRecordSize)
                        throw FormatError.At("Invalid reference cache class count size", body - sizeof(uint));
                    counts.Add(new LegacyReferenceClassCount(Bytes.U32(data, body + 4),
                        Bytes.U32(data, body + 8), Bytes.U32(data, body + 12)));
                    break;
                case PrimitiveCountRecord:
                    if (size != PrimitiveCountRecordSize)
                        throw FormatError.At("Invalid reference cache primitive count size", body - sizeof(uint));
                    if (primitives.HasValue) throw FormatError.At("Duplicate reference cache primitive counts", body);
                    primitives = new LegacyReferencePrimitiveCounts(Bytes.U32(data, body + 4),
                        Bytes.U32(data, body + 8), Bytes.U32(data, body + 12), Bytes.U32(data, body + 16));
                    break;
                case CacheBoundsRecord:
                    if (size != CacheBoundsRecordSize)
                        throw FormatError.At("Invalid reference cache bounds size", body - sizeof(uint));
                    if (bounds.HasValue) throw FormatError.At("Duplicate reference cache bounds", body);
                    var min = ReadVector(data, body + sizeof(uint));
                    var max = ReadVector(data, body + sizeof(uint) + 3 * sizeof(double));
                    if (min.X > max.X || min.Y > max.Y || min.Z > max.Z)
                        throw FormatError.At("Inverted reference cache bounds", body);
                    bounds = new LegacyReferenceCacheBounds(min, max);
                    break;
                default:
                    unsupported++;
                    break;
            }
        }

        return new LegacyReferenceInfoDocument(messages.AsReadOnly(), counts.AsReadOnly(), primitives, bounds, unsupported);
    }
}
