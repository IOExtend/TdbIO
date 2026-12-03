namespace TdbIO.Internal;

internal static class Db1ModificationEventReader
{
    private readonly record struct Dependency(int TableKey, TableRow Row);

    internal static IEnumerable<Db1ModificationEvent> Read(IReadOnlyList<TableSection> sections)
    {
        var events = sections
            .Where(section => section.Key == ObjectModificationRow.TableKey && section.RowSize == ObjectModificationRow.ExpectedRowSize)
            .SelectMany(section => section.Rows).ToList();
        if (events.Count == 0) yield break;
        var eventsById = events.ToLookup(row => Bytes.I32(row.Body.Span, 0));
        var objects = sections
            .Where(section => section.Key == ObjectRow.TableKey && section.RowSize == ObjectRow.ExpectedRowSize)
            .SelectMany(section => section.Rows)
            .GroupBy(row => (Bytes.I32(row.Body.Span, 0), row.Marker))
            .Where(group => group.Count() == 1).ToDictionary(group => group.Key, group => group.First());
        var attributes = sections.Where(section => (section.Key, section.RowSize) is
                (NumAttrRow.TableKey, NumAttrRow.ExpectedRowSize) or (StrAttrRow.TableKey, StrAttrRow.ExpectedRowSize))
            .SelectMany(section => section.Rows.Select(row => new Dependency(section.Key.GetValueOrDefault(), row)))
            .ToLookup(entry => Bytes.I32(entry.Row.Body.Span, 0));

        foreach (var row in events)
        {
            var modification = row.AsObjectModification();
            TableRow? modelObject = null;
            if (modification.ModType is not (>= 101 and <= 107) &&
                objects.TryGetValue((modification.Id, row.Marker), out var matched))
                modelObject = matched;

            Dependency? dependency = null;
            int id = modification.DependencyId;
            if (id > 0)
            {
                if (modification.ModType is 5 or 52 && id != modification.ModificationId &&
                    TableRowIndex.FindUnique(eventsById, id) is { } referencedEvent)
                    dependency = new Dependency(ObjectModificationRow.TableKey, referencedEvent);
                else if (modification.ModType == 53)
                    dependency = FindAttribute(attributes[id], row, modification);
            }

            yield return new Db1ModificationEvent(row, modification, modelObject, dependency?.TableKey, dependency?.Row);
        }
    }

    private static Dependency? FindAttribute(IEnumerable<Dependency> candidates, TableRow row, ObjectModificationRow modification)
    {
        long timeId = (long)modification.ModTime - 1;
        Dependency? result = null;
        foreach (var candidate in candidates)
        {
            var value = candidate.Row;
            if (value.Marker != row.Marker || Bytes.I32(value.Body.Span, 8) != modification.Id ||
                timeId != value.CreationTimeId && timeId != value.DeletionTimeId)
                continue;
            if (result.HasValue) return null;
            result = candidate;
        }
        return result;
    }
}
