using TdbIO.Internal;
using static TdbIO.Internal.TrimBimContainerReader;

namespace TdbIO;

public sealed partial class TrimBimDocument
{
    private const int PropertySetVector = 7;
    private const int PropertyDefinitionVector = 10;
    private const int FirstMeasurementVector = 11;
    private const int PropertyTextVector = 16;
    private const int PropertyNumberVector = 17;

    /// <summary>Enumerates saved property sets and their object placements, in cache order.
    /// Numeric values use the saved property units.</summary>
    /// <exception cref="InvalidDataException">A property set, definition or value is malformed.</exception>
    public IEnumerable<TrimBimPropertySet> ReadPropertySets() => ReadPropertySets(null);

    private IEnumerable<TrimBimPropertySet> ReadPropertySets(string? requestedName)
    {
        var (metadata, count) = ReadMetadataVectors();
        if (count <= PropertySetVector) yield break;
        var (sets, setCount) = ReadOffsetVector(metadata, PropertySetVector, sizeof(uint));
        if (setCount == 0) yield break;
        if (count <= PropertyDefinitionVector)
            throw FormatError.At("Missing TrimBIM property definitions", metadata);

        var names = ReadStrings(metadata, index: 8);
        var keys = ReadStrings(metadata, index: 9);
        var texts = ReadStrings(metadata, PropertyTextVector);
        var defs = ReadPropertyDefinitions(metadata, names, keys);
        var (_, placements) = ReadObjectVector(index: 0, PlacementSize);
        for (int index = 0; index < setCount; index++)
        {
            var bytes = Payload.Span;
            long table = FollowOffset(bytes, sets + (long)index * sizeof(uint));
            long? field = ReadTableField(bytes, table, index: 0);
            uint definition = field is long offset ? Bytes.U32(bytes, offset) : 0;
            if (definition >= defs.Length)
                throw FormatError.At("TrimBIM property set definition index is outside the vector", field ?? table);
            var spec = defs[definition];
            if (requestedName == null || spec.Name == requestedName)
                yield return ReadPropertySet(table, metadata, count, placements, spec, texts);
        }
    }

    private (string Name, (string Name, TrimBimPropertyKind Kind)[] Properties)[] ReadPropertyDefinitions(
        long metadata, string[] names, string[] keys)
    {
        var bytes = Payload.Span;
        var (tables, count) = ReadOffsetVector(metadata, PropertyDefinitionVector, sizeof(uint));
        var definitions = new (string, (string, TrimBimPropertyKind)[])[count];
        for (int index = 0; index < count; index++)
        {
            long table = FollowOffset(bytes, tables + (long)index * sizeof(uint));
            long? name = ReadTableField(bytes, table, index: 0);
            uint nameIndex = name is long field ? Bytes.U32(bytes, field) : 0;
            if (nameIndex >= names.Length)
                throw FormatError.At("TrimBIM property set name index is outside the string vector", name ?? table);
            var (keysOffset, propertyCount) = ReadPropertyTableVector(table, index: 1, width: 8);
            var properties = new (string, TrimBimPropertyKind)[propertyCount];
            for (int property = 0; property < propertyCount; property++)
            {
                long offset = keysOffset + (long)property * 8;
                properties[property] = (ReadIndexedString(keys, offset),
                    (TrimBimPropertyKind)Bytes.U32(bytes, offset + 4));
            }
            definitions[index] = (names[nameIndex], properties);
        }
        return definitions;
    }

    private TrimBimPropertySet ReadPropertySet(long table, long metadata, uint count, uint placements,
        (string Name, (string Name, TrimBimPropertyKind Kind)[] Properties) definition, string[] texts)
    {
        var bytes = Payload.Span;
        var (name, spec) = definition;
        var (values, valueCount) = ReadPropertyTableVector(table, index: 1, sizeof(uint));
        if (valueCount != spec.Length)
            throw FormatError.At("TrimBIM property values do not match their definition", values == 0 ? table : values - sizeof(uint));

        var properties = new TrimBimProperty[spec.Length];
        for (int i = 0; i < properties.Length; i++)
        {
            long offset = values + (long)i * sizeof(uint);
            var (key, kind) = spec[i];
            properties[i] = new TrimBimProperty(key, kind, ReadPropertyValue(kind, metadata, count, offset, texts));
        }

        var (objects, objectCount) = ReadPropertyTableVector(table, index: 2, sizeof(uint));
        var indices = new int[objectCount];
        for (int i = 0; i < indices.Length; i++)
        {
            long offset = objects + (long)i * sizeof(uint);
            uint objectIndex = Bytes.U32(bytes, offset);
            if (objectIndex >= placements)
                throw FormatError.At("TrimBIM property set object index is outside the placement vector", offset);
            indices[i] = (int)objectIndex;
        }
        return new TrimBimPropertySet(name, indices, properties);
    }

    private (long Offset, uint Count) ReadPropertyTableVector(long table, int index, int width)
    {
        var bytes = Payload.Span;
        if (ReadTableField(bytes, table, index) is not long field) return default;
        long vector = FollowOffset(bytes, field);
        return (vector + sizeof(uint), ReadVectorCount(bytes, vector, width));
    }

    private object ReadPropertyValue(TrimBimPropertyKind kind, long metadata, uint count, long offset, string[] texts)
    {
        uint raw = Bytes.U32(Payload.Span, offset);
        return kind switch
        {
            <= TrimBimPropertyKind.Angle => ReadPropertyNumber(metadata, count, FirstMeasurementVector + (int)kind, raw, offset),
            TrimBimPropertyKind.Text => ReadIndexedString(texts, offset),
            TrimBimPropertyKind.Integer => unchecked((int)raw),
            TrimBimPropertyKind.Number => ReadPropertyNumber(metadata, count, PropertyNumberVector, raw, offset),
            TrimBimPropertyKind.Boolean when raw <= 1 => raw == 1,
            TrimBimPropertyKind.Boolean => throw FormatError.At("Invalid TrimBIM boolean property value", offset),
            _ => raw,
        };
    }

    private double ReadPropertyNumber(long metadata, uint count, int vectorIndex, uint index, long offset)
    {
        if (vectorIndex >= count)
            throw FormatError.At("Missing TrimBIM numeric property vector", metadata);
        var (numbers, numberCount) = ReadOffsetVector(metadata, vectorIndex, sizeof(double));
        if (index >= numberCount)
            throw FormatError.At("TrimBIM numeric property index is outside the vector", offset);
        long valueOffset = numbers + (long)index * sizeof(double);
        double value = Bytes.F64(Payload.Span, valueOffset);
        if (!double.IsFinite(value))
            throw FormatError.At("Non-finite TrimBIM property value", valueOffset);
        return value;
    }
}
