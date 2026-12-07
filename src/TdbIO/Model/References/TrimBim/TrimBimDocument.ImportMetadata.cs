using TdbIO.Internal;
using static TdbIO.Internal.TrimBimContainerReader;

namespace TdbIO;

/// <summary>A named metadata value written by the TrimBIM importer.</summary>
/// <param name="Name">The stored field name.</param>
/// <param name="Value">The stored text value.</param>
public readonly record struct TrimBimImportAttribute(string Name, string Value);

public sealed partial class TrimBimDocument
{
    /// <summary>Enumerates saved importer metadata in cache order, including the plugin and converter versions.</summary>
    /// <exception cref="InvalidDataException">An import attribute or its stored strings are malformed.</exception>
    public IEnumerable<TrimBimImportAttribute> ReadImportMetadata()
    {
        long root = FollowOffset(Payload.Span, 0);
        if (ReadTableField(Payload.Span, root, index: 4) is not long field) yield break;
        long vector = FollowOffset(Payload.Span, field);
        uint count = ReadVectorCount(Payload.Span, vector, sizeof(uint));
        for (int index = 0; index < count; index++)
        {
            var bytes = Payload.Span;
            long table = FollowOffset(bytes, vector + (index + 1L) * sizeof(uint));
            string? name = ReadTrimBimStringField(bytes, table, index: 0);
            if (string.IsNullOrEmpty(name)) throw FormatError.At("Missing TrimBIM import attribute name", table);
            yield return new TrimBimImportAttribute(name, ReadTrimBimStringField(bytes, table, index: 1) ?? string.Empty);
        }
    }
}
