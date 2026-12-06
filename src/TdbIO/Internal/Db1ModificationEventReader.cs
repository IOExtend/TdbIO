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
        var groupedEventTimes = events
            .Where(row => Bytes.I32(row.Body.Span, 8) == 54)
            .Select(row => ((long)Bytes.I32(row.Body.Span, 16) - 1, row.Marker)).ToHashSet();
        var groupedEventsByTime = events.Where(row => groupedEventTimes.Contains((row.CreationTimeId, row.Marker)))
            .ToLookup(row => (row.CreationTimeId, row.Marker));
        var timeReferences = Db1ModificationTimeReferenceReader.Create(sections, events);
        var axes = new Lazy<ILookup<int, TableRow>>(() => TableRowIndex.Create(sections,
            CoordsysAxesRow.TableKey, CoordsysAxesRow.ExpectedRowSize, CoordsysAxesRow.IdOffset));
        var phaseRows = Db1PhaseDefinitionReader.ReadRows(sections)
            .Where(row => row.DeletionTimeId > row.CreationTimeId).ToList();
        var phaseDefinitions = phaseRows
            .ToLookup(row => (Bytes.I32(row.Body.Span, 0), row.Marker, row.DeletionTimeId));
        var phaseUpdates = Db1PhaseModificationReader.Read(sections, events, phaseRows);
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
            .Where(section => section.Key == BoltHoleSnapshotRow.TableKey && section.RowSize == BoltHoleSnapshotRow.ExpectedRowSize)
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
            var timeReference = modification.ModType switch
            {
                52 => null,
                54 => FindGroupedEventReference(row, modification, modelObject, groupedEventsByTime, eventsById),
                _ => timeReferences.Find(row, modification, modelObject),
            };
            if (modification is { ModType: 54, DependencyId: > 0 })
            {
                var matches = groupedDependencies[(modification.DependencyId, modification.Id, row.Marker)].ToArray();
                if (matches.Length > 0)
                {
                    yield return new Db1ModificationEvent(row, modification, modelObject, BoltHoleSnapshotRow.TableKey, null)
                    {
                        TimeReference = timeReference,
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

            if (dependency is { } target && modification.ModType is 52 or 53 &&
                ((long)modification.ModTime - 1 == target.Row.CreationTimeId ||
                 (long)modification.ModTime - 1 == target.Row.DeletionTimeId))
                timeReference = new Db1ModificationTimeReference(target.TableKey, target.Row);
            else if (modification.ModType == 52 && modelObject?.AsObject() is { Type: 13, Subtype: 0 } &&
                dependency is { Row: var preceding } && preceding.Marker == row.Marker &&
                preceding.CreationTimeId < (long)modification.ModTime - 1 &&
                preceding.AsObjectModification().Id is > 0 and var precedingId && precedingId != modification.Id)
                timeReference = timeReferences.Find(row, modification, modelObject);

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
                PhaseDefinitionTimeReference = timeReference is null
                    ? FindPhaseDefinitionReference(row, modification, phaseDefinitions) : null,
                UpdatedPhaseDefinitionRow = phaseUpdates.TryGetValue(row.Offset, out var phaseUpdate) ? phaseUpdate : null,
                UpdatedPourAssignmentRow = pourAssignment,
                UpdatedReferenceModelAxesRow = FindUpdatedReferenceModelAxes(row, modification, modelObject, timeReference, axes),
            };
        }
    }

    private static TableRow? FindUpdatedReferenceModelAxes(TableRow row, ObjectModificationRow modification,
        TableRow? modelObject, Db1ModificationTimeReference? timeReference, Lazy<ILookup<int, TableRow>> axes)
    {
        if (modification is not { ModType: 98, DependencyId: 0 } || !row.IsActive ||
            row.DeletionTimeId != (long)modification.ModTime + 1 ||
            timeReference is not { TableKey: CoordsysRow.TableKey, Row: var origin } ||
            origin.CreationTimeId >= origin.DeletionTimeId || modelObject?.AsObject() is not { Type: 48, Subtype: 0 })
            return null;

        int axesId = origin.AsCoordsys().AttrId;
        if (axesId <= 0) return null;

        long axesTimeId = origin.DeletionTimeId - 1;
        return TableRowIndex.FindUnique(axes.Value, axesId) is { } candidate &&
            candidate.CreationTimeId == axesTimeId && candidate.DeletionTimeId == axesTimeId ? candidate : null;
    }

    private static TableRow? FindPhaseDefinitionReference(TableRow row, ObjectModificationRow modification,
        ILookup<(int Id, byte Marker, long TimeId), TableRow> definitions)
    {
        if (modification is not { ModType: 98, Id: > 0, DependencyId: 0 } ||
            modification.ModTime != row.CreationTimeId - 2)
            return null;

        using var matches = definitions[(modification.Id, row.Marker, (long)modification.ModTime - 1)].GetEnumerator();
        if (!matches.MoveNext()) return null;
        var definition = matches.Current;
        return matches.MoveNext() ? null : definition;
    }

    private static Db1ModificationTimeReference? FindGroupedEventReference(TableRow row, ObjectModificationRow modification,
        TableRow? modelObject, ILookup<(long TimeId, byte Marker), TableRow> eventsByTime, ILookup<int, TableRow> eventsById)
    {
        if (modification.Id <= 0 || modification.DependencyId <= 0 || modification.ModTime != row.CreationTimeId - 2) return null;

        var candidates = eventsByTime[((long)modification.ModTime - 1, row.Marker)];
        if (candidates.Count() != 1) return null;
        var previous = candidates.First();
        var precedingEvent = previous.AsObjectModification();
        if (precedingEvent.Id <= 0 || precedingEvent.Id == modification.Id) return null;

        if (precedingEvent is { ModType: 98, DependencyId: 0 } && modification.Id == modification.DependencyId &&
            modelObject is { } owner && owner.AsObject().AssemblyId == precedingEvent.Id)
            return new Db1ModificationTimeReference(ObjectModificationRow.TableKey, previous);

        if (precedingEvent.ModType != 52 ||
            TableRowIndex.FindUnique(eventsById, precedingEvent.DependencyId) is not { } origin ||
            origin.Marker != row.Marker || origin.CreationTimeId >= previous.CreationTimeId ||
            origin.CreationTimeId != (long)precedingEvent.ModTime - 1)
            return null;

        var originEvent = origin.AsObjectModification();
        return originEvent.ModType == 54 && originEvent.DependencyId == modification.DependencyId &&
            originEvent.Id > 0 && originEvent.Id != modification.Id && originEvent.Id != precedingEvent.Id
            ? new Db1ModificationTimeReference(ObjectModificationRow.TableKey, previous)
            : null;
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
