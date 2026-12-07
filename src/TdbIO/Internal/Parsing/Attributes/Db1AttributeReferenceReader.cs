using System.Text;

namespace TdbIO.Internal;

/// <summary>Resolves names in active attribute associations using stored value rows and the name code.</summary>
internal static class Db1AttributeReferenceReader
{
    private readonly record struct NamedValue(TableRow Row, string? Name);

    public static IEnumerable<Db1AttributeReference> Read(ReadOnlyMemory<byte> payload, IReadOnlyList<TableSection> sections, DbvAttributeSchema? schema)
    {
        var names = new Dictionary<uint, string?>();
        var numericValues = ReadValues(payload.Span, sections, NumAttrAttrRow.TableKey, NumAttrAttrRow.ExpectedRowSize, 16, names);
        var stringValues = ReadValues(payload.Span, sections, StrAttrAttrRow.TableKey, StrAttrAttrRow.ExpectedRowSize, 8, names);
        if (schema != null)
            foreach (var definition in schema.Definitions)
                RememberName(names, NameCode(Encoding.ASCII.GetBytes(definition.Name)), definition.Name);

        foreach (var section in sections)
        {
            if (section.Key is not int key) continue;
            var values = key switch
            {
                NumAttrRow.TableKey when section.RowSize == NumAttrRow.ExpectedRowSize => numericValues,
                StrAttrRow.TableKey when section.RowSize == StrAttrRow.ExpectedRowSize => stringValues,
                _ => null,
            };
            if (values is null) continue;

            foreach (var row in section.Rows)
            {
                if (!row.IsActive) continue;

                int valueId = Bytes.I32(row.Body.Span, 4);
                int objectId = Bytes.I32(row.Body.Span, 8);
                uint code = Bytes.U32(row.Body.Span, 20);
                NamedValue? value = values.GetValueOrDefault(valueId);
                yield return new Db1AttributeReference(row, key, objectId, valueId,
                    code, value?.Name ?? names.GetValueOrDefault(code), value?.Row);
            }
        }
    }

    private static Dictionary<int, NamedValue?> ReadValues(ReadOnlySpan<byte> payload, IReadOnlyList<TableSection> sections, int key, int width,
        int nameOffset, Dictionary<uint, string?> names)
    {
        const int nameWidth = 21;
        var values = new Dictionary<int, NamedValue?>();
        foreach (var section in sections)
        {
            if (section.Key != key || section.RowSize != width) continue;

            foreach (var row in section.Rows)
            {
                if (!row.IsActive && !row.IsDeleted) continue;

                var body = row.Body.Span;
                var rawName = body.Slice(nameOffset, nameWidth);
                int end = rawName.IndexOf((byte)0);
                if (end >= 0) rawName = rawName[..end];

                string? name = rawName.IsEmpty ? null : Bytes.Text(payload, row.Offset + 1 + nameOffset, nameWidth,
                    row.TextEncoding, row.Text?.CodePage);
                if (name is not null)
                    RememberName(names, NameCode(rawName), name);

                if (!row.IsActive) continue;

                int id = Bytes.I32(body, 0);
                if (!values.TryAdd(id, new NamedValue(row, name)))
                    values[id] = null;
            }
        }

        return values;
    }

    private static void RememberName(Dictionary<uint, string?> names, uint code, string name)
    {
        if (!names.TryAdd(code, name) && names[code] != name)
            names[code] = null;
    }

    private static uint NameCode(ReadOnlySpan<byte> name)
    {
        uint code = 0;
        foreach (byte value in name)
            code = unchecked(code * 65599 + value);
        return code;
    }
}
