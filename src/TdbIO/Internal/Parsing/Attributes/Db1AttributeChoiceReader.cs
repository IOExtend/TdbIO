namespace TdbIO.Internal;

internal static class Db1AttributeChoiceReader
{
    internal static IReadOnlyList<Db1AttributeChoice> Read(IReadOnlyList<TableSection> sections, DbvAttributeSchema schema)
    {
        var definitions = schema.Definitions.GroupBy(definition => definition.Name, StringComparer.Ordinal)
            .Where(group => group.Count() == 1).ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
        var choices = schema.Choices.GroupBy(choice => (choice.AttributeId, choice.ValueCode))
            .Where(group => group.Count() == 1).ToDictionary(group => group.Key, group => group.First());
        var values = TableRowIndex.ReadActiveRows(sections, NumAttrAttrRow.TableKey,
            NumAttrAttrRow.ExpectedRowSize, "numeric attribute value")
            .GroupBy(row => Bytes.I32(row.Body.Span, 0))
            .Where(group => group.Count() == 1).ToDictionary(group => group.Key, group => group.First().AsNumAttrAttr());

        var matches = new List<Db1AttributeChoice>();
        foreach (var row in TableRowIndex.ReadActiveRows(sections, NumAttrRow.TableKey, NumAttrRow.ExpectedRowSize, "numeric attribute"))
        {
            var assignment = row.AsNumAttr();
            if (!values.TryGetValue(assignment.AttrId, out var value) || value.Type != 0 ||
                value.Value is not (>= int.MinValue and <= int.MaxValue) || value.Value != Math.Truncate(value.Value))
                continue;

            if (definitions.TryGetValue(value.Name, out var definition) &&
                choices.TryGetValue((definition.Id, (int)value.Value), out var choice))
                matches.Add(new Db1AttributeChoice(row, assignment, value, definition, choice));
        }
        return matches.AsReadOnly();
    }
}
