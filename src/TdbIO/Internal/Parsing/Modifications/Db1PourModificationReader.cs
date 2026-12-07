namespace TdbIO.Internal;

internal static class Db1PourModificationReader
{
    internal readonly record struct PourModification(TableRow Assignment, TableRow? TimeReference);

    internal static Dictionary<long, PourModification> Read(IReadOnlyList<TableSection> sections, IReadOnlyList<TableRow> events)
    {
        var candidates = events.Where(row =>
        {
            var modification = row.AsObjectModification();
            return modification is { ModType: 4, DependencyId: 0, Id: > 0 } &&
                modification.ModTime == row.CreationTimeId - 2;
        }).ToList();
        if (candidates.Count == 0) return [];

        var assignments = PourAssignmentRow.Read(sections)
            .Where(assignment => assignment.PourObjectId >= 0 && assignment.Row.DeletionTimeId > assignment.Row.CreationTimeId)
            .ToLookup(assignment => (assignment.MemberId, assignment.Row.Marker, assignment.Row.DeletionTimeId));
        var changes = new Dictionary<long, PourAssignmentRow>();
        foreach (var row in candidates)
        {
            var matches = assignments[(row.AsObjectModification().Id, row.Marker, row.CreationTimeId + 1)];
            using var matchesEnumerator = matches.GetEnumerator();
            if (!matchesEnumerator.MoveNext()) continue;
            var assignment = matchesEnumerator.Current;
            if (!matchesEnumerator.MoveNext()) changes.Add(row.Offset, assignment);
        }

        var byWriteTime = changes.Values.ToLookup(assignment => (assignment.Row.Marker, assignment.Row.DeletionTimeId));
        var result = new Dictionary<long, PourModification>(changes.Count);
        foreach (var row in candidates)
        {
            if (!changes.TryGetValue(row.Offset, out var assignment)) continue;
            var previous = byWriteTime[(row.Marker, (long)row.AsObjectModification().ModTime - 1)];
            TableRow? timeReference = null;
            if (previous.Count() == 1)
            {
                var target = previous.First();
                if (target.PourObjectId == 0 && target.MemberId != assignment.MemberId)
                    timeReference = target.Row;
            }
            result.Add(row.Offset, new PourModification(assignment.Row, timeReference));
        }

        return result;
    }
}
