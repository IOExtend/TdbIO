using System.Text;
using TdbIO.Internal;

namespace TdbIO;

public sealed partial class TrimBimDocument
{
    private static readonly Encoding TrimBimStringEncoding = new UTF8Encoding(false, true);

    /// <summary>Enumerates objects with a stored name, source class or description in placement order.</summary>
    /// <exception cref="InvalidDataException">A metadata vector, index or string is invalid.</exception>
    public IEnumerable<TrimBimObjectLabel> ReadObjectLabels()
    {
        var (placements, placementCount) = ReadObjectVector(index: 0, PlacementSize);
        if (placementCount == 0) yield break;

        var types = ReadStrings(_objectVectorsOffset, index: 6);
        var labels = ReadPlacementLabels(placementCount);
        if (types.Length == 0 && labels.Count == 0) yield break;
        for (int index = 0; index < placementCount; index++)
        {
            var (name, description) = labels.GetValueOrDefault(index);
            string? type = ReadLabelString(types, placements + (long)index * PlacementSize + 8);
            if (name != null || type != null || description != null)
                yield return new TrimBimObjectLabel(index, name, type, description);
        }
    }

    private Dictionary<int, (string? Name, string? Description)> ReadPlacementLabels(uint placementCount)
    {
        const int linkSize = 8;
        const int labelSize = 20;
        var labels = new Dictionary<int, (string? Name, string? Description)>();
        var bytes = Payload.Span;
        var (vectors, vectorsCount) = ReadMetadataVectors();
        if (vectorsCount == 0) return labels;
        var (links, linkCount) = ReadOffsetVector(vectors, index: 0, linkSize);
        if (linkCount == 0) return labels;
        if (vectorsCount < 2) throw FormatError.At("Missing TrimBIM object label vector", vectors);

        var (rows, rowCount) = ReadOffsetVector(vectors, index: 1, labelSize);
        var names = ReadStrings(vectors, index: 4);
        var descriptions = ReadStrings(vectors, index: 5);
        for (int index = 0; index < linkCount; index++)
        {
            long link = links + (long)index * linkSize;
            uint objectIndex = Bytes.U32(bytes, link);
            uint labelIndex = Bytes.U32(bytes, link + 4);
            if (objectIndex >= placementCount)
                throw FormatError.At("TrimBIM label object index is outside the placement vector", link);
            if (labelIndex >= rowCount)
                throw FormatError.At("TrimBIM label index is outside the label vector", link + 4);
            long row = rows + (long)labelIndex * labelSize;
            if (!labels.TryAdd((int)objectIndex, (ReadLabelString(names, row + 8), ReadLabelString(descriptions, row + 12))))
                throw FormatError.At("Multiple TrimBIM labels for an object", link);
        }
        return labels;
    }

    private (long Offset, uint Count) ReadMetadataVectors()
    {
        var bytes = Payload.Span;
        long root = FollowOffset(bytes, 0);
        if (ReadTableField(bytes, root, index: 1) is not long field) return default;
        long vectors = FollowOffset(bytes, field);
        return (vectors, ReadVectorCount(bytes, vectors, sizeof(uint)));
    }

    private string[] ReadStrings(long vectors, int index)
    {
        var bytes = Payload.Span;
        if (index >= ReadVectorCount(bytes, vectors, sizeof(uint))) return [];
        var (strings, count) = ReadOffsetVector(vectors, index, sizeof(uint));
        var values = new string[count];
        for (int i = 0; i < count; i++)
        {
            long target = FollowOffset(bytes, strings + sizeof(uint) * (long)i);
            values[i] = ReadTrimBimString(bytes, target);
        }
        return values;
    }

    private static string ReadTrimBimString(ReadOnlySpan<byte> bytes, long target)
    {
        long start = target + sizeof(uint);
        int length = (int)ReadVectorCount(bytes, target, sizeof(byte));
        long end = start + length;
        Bytes.Need(end, 1, bytes.Length, "TrimBIM string terminator");
        if (bytes[(int)end] != 0) throw FormatError.At("Missing TrimBIM string terminator", end);
        return Bytes.LengthDelimitedText(bytes, start, length, TrimBimStringEncoding);
    }

    private static string? ReadTrimBimStringField(ReadOnlySpan<byte> bytes, long table, int index)
        => ReadTableField(bytes, table, index) is long field
            ? ReadTrimBimString(bytes, FollowOffset(bytes, field)) : null;

    private string? ReadLabelString(string[] strings, long indexOffset)
    {
        if (strings.Length == 0) return null;
        string value = ReadIndexedString(strings, indexOffset);
        return value.Length == 0 ? null : value;
    }

    private string ReadIndexedString(string[] strings, long indexOffset)
    {
        uint index = Bytes.U32(Payload.Span, indexOffset);
        if (index >= strings.Length) throw FormatError.At("TrimBIM string index is outside the string vector", indexOffset);
        return strings[index];
    }
}
