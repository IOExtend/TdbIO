namespace TdbIO.Internal;

internal static class Db1ModificationEventReader
{
    private const int GroupedDependencyTableKey = 10000212;
    private const int GroupedDependencyRowSize = 32;

    private readonly record struct Dependency(int TableKey, TableRow Row);

    internal static IEnumerable<Db1ModificationEvent> Read(IReadOnlyList<TableSection> sections)
    {
        var events = sections
            .Where(section => section.Key == ObjectModificationRow.TableKey && section.RowSize == ObjectModificationRow.ExpectedRowSize)
            .SelectMany(section => section.Rows).ToList();
        if (events.Count == 0) yield break;
        var eventsById = events.ToLookup(row => Bytes.I32(row.Body.Span, 0));
        var timeReferences = Db1ModificationTimeReferenceReader.Create(sections, events);
        var pourModifications = Db1PourModificationReader.Read(sections, events);
        var objects = sections
            .Where(section => section.Key == ObjectRow.TableKey && section.RowSize == ObjectRow.ExpectedRowSize)
            .SelectMany(section => section.Rows)
            .GroupBy(row => (Bytes.I32(row.Body.Span, 0), row.Marker))
            .Where(group => group.Count() == 1).ToDictionary(group => group.Key, group => group.First());
        var attributes = sections.Where(section => (section.Key, section.RowSize) is
                (NumAttrRow.TableKey, NumAttrRow.ExpectedRowSize) or (StrAttrRow.TableKey, StrAttrRow.ExpectedRowSize))
            .SelectMany(section => section.Rows.Select(row => new Dependency(section.Key.GetValueOrDefault(), row)))
            .ToLookup(entry => Bytes.I32(entry.Row.Body.Span, 0));
        var groupedDependencies = sections
            .Where(section => section.Key == GroupedDependencyTableKey && section.RowSize == GroupedDependencyRowSize)
            .SelectMany(section => section.Rows)
            .ToLookup(row => (Bytes.I32(row.Body.Span, 0), Bytes.I32(row.Body.Span, 8), row.Marker));

        foreach (var row in events)
        {
            var modification = row.AsObjectModification();
            TableRow? modelObject = null;
            if (modification.ModType is not (>= 101 and <= 107) &&
                objects.TryGetValue((modification.Id, row.Marker), out var matched))
                modelObject = matched;

            Dependency? dependency = null;
            if (modification is { ModType: 54, DependencyId: > 0 })
            {
                var matches = groupedDependencies[(modification.DependencyId, modification.Id, row.Marker)].ToArray();
                if (matches.Length > 0)
                {
                    yield return new Db1ModificationEvent(row, modification, modelObject, GroupedDependencyTableKey, null)
                    {
                        GroupedDependencyRows = Array.AsReadOnly(matches),
                    };
                    continue;
                }
            }

            int id = modification.DependencyId;
            if (id > 0)
            {
                if (modification.ModType is 5 or 52 && id != modification.ModificationId &&
                    TableRowIndex.FindUnique(eventsById, id) is { } referencedEvent)
                    dependency = new Dependency(ObjectModificationRow.TableKey, referencedEvent);
                else if (modification.ModType == 53)
                    dependency = FindAttribute(attributes[id], row, modification);
            }

            var timeReference = timeReferences.Find(row, modification);
            if (dependency is { } target && modification.ModType is 52 or 53 &&
                ((long)modification.ModTime - 1 == target.Row.CreationTimeId ||
                 (long)modification.ModTime - 1 == target.Row.DeletionTimeId))
                timeReference = new Db1ModificationTimeReference(target.TableKey, target.Row);

            TableRow? pourAssignment = null;
            if (pourModifications.TryGetValue(row.Offset, out var pourModification))
            {
                pourAssignment = pourModification.Assignment;
                if (pourModification.TimeReference is { } previousAssignment)
                    timeReference = new Db1ModificationTimeReference(RelationRow.TableKey, previousAssignment);
            }

            yield return new Db1ModificationEvent(row, modification, modelObject, dependency?.TableKey, dependency?.Row)
            {
                TimeReference = timeReference,
                UpdatedPourAssignmentRow = pourAssignment,
            };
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
