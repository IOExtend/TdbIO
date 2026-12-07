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

        var assignments = sections
            .Where(section => section.Key == RelationRow.TableKey && section.RowSize == RelationRow.ExpectedRowSize)
            .SelectMany(section => section.Rows)
            .Where(row => row.DeletionTimeId > row.CreationTimeId &&
                Bytes.I32(row.Body.Span, 4) == PourObjectReader.PourMemberRelationType && Bytes.I32(row.Body.Span, 12) >= 0)
            .ToLookup(row => (Bytes.I32(row.Body.Span, 8), row.Marker, row.DeletionTimeId));
        var changes = new Dictionary<long, TableRow>();
        foreach (var row in candidates)
        {
            var matches = assignments[(row.AsObjectModification().Id, row.Marker, row.CreationTimeId + 1)];
            using var matchesEnumerator = matches.GetEnumerator();
            if (!matchesEnumerator.MoveNext()) continue;
            var assignment = matchesEnumerator.Current;
            if (!matchesEnumerator.MoveNext()) changes.Add(row.Offset, assignment);
        }

        var byWriteTime = changes.Values.ToLookup(row => (row.Marker, row.DeletionTimeId));
        var result = new Dictionary<long, PourModification>(changes.Count);
        foreach (var row in candidates)
        {
            if (!changes.TryGetValue(row.Offset, out var assignment)) continue;
            var previous = byWriteTime[(row.Marker, (long)row.AsObjectModification().ModTime - 1)];
            TableRow? timeReference = null;
            if (previous.Count() == 1)
            {
                var target = previous.First();
                if (Bytes.I32(target.Body.Span, 12) == 0 &&
                    Bytes.I32(target.Body.Span, 8) != Bytes.I32(assignment.Body.Span, 8))
                    timeReference = target;
            }
            result.Add(row.Offset, new PourModification(assignment, timeReference));
        }

        return result;
    }
}
