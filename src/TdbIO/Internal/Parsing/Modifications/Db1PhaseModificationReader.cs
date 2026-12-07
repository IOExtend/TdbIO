namespace TdbIO.Internal;

internal static class Db1PhaseModificationReader
{
    internal static Dictionary<long, TableRow> Read(IReadOnlyList<TableSection> sections,
        IReadOnlyList<TableRow> events, IReadOnlyList<TableRow> definitions)
    {
        var phases = definitions.Where(row => row.IsActive)
            .ToLookup(row => Bytes.I32(row.Body.Span, 0));
        if (phases.Count == 0) return [];

        var candidates = events.Where(row => row.IsActive && row.CreationTimeId < row.DeletionTimeId)
            .Select(row => (Row: row, Modification: row.AsObjectModification()))
            .Where(item => item.Modification is { ModType: 98, DependencyId: 0, Id: > 0 } &&
                item.Row.DeletionTimeId == (long)item.Modification.ModTime + 1 && phases.Contains(item.Modification.Id))
            .ToList();
        if (candidates.Count == 0) return [];

        var comments = sections.Where(section => section.Key == StrAttrRow.TableKey &&
                section.RowSize == StrAttrRow.ExpectedRowSize)
            .SelectMany(section => section.Rows)
            .Where(row => row.IsActive && row.CreationTimeId == row.DeletionTimeId ||
                row.IsDeleted && row.CreationTimeId < row.DeletionTimeId)
            .Select(row => (row.Marker, row.DeletionTimeId, Attribute: row.AsStrAttr()))
            .Where(item => item.Attribute.NameId == Db1PhaseDefinitionReader.CommentNameCode &&
                phases.Contains(item.Attribute.FatherId))
            .ToLookup(item => (item.Attribute.FatherId, item.Marker, item.DeletionTimeId), item => item.Attribute.AttrId);
        var values = TableRowIndex.Create(sections, StrAttrAttrRow.TableKey, StrAttrAttrRow.ExpectedRowSize);

        var result = new Dictionary<long, TableRow>();
        foreach (var (row, modification) in candidates)
        {
            long time = (long)modification.ModTime - 1;
            var active = comments[(modification.Id, 4, time)];
            var deleted = comments[(modification.Id, 12, time)];
            var matches = phases[modification.Id].Where(phase =>
                phase.DeletionTimeId > Math.Max(phase.CreationTimeId, row.CreationTimeId) &&
                Matches(modification.ModTime - phase.DeletionTimeId, time, active, deleted, values));
            using var enumerator = matches.GetEnumerator();
            if (!enumerator.MoveNext()) continue;
            var definition = enumerator.Current;
            if (!enumerator.MoveNext()) result.Add(row.Offset, definition);
        }
        return result;
    }

    private static bool Matches(long offset, long time, IEnumerable<int> active, IEnumerable<int> deleted,
        ILookup<int, TableRow> values)
    {
        // The different write sequences leave either a removed association or a newly written active association.
        if (offset == 3) return !active.Any() && !deleted.Any();
        if (offset == 4) return !active.Any() && FindValue(deleted, values) is not null;
        if (offset is not (6 or 7 or 8) || FindValue(active, values) is not { } value ||
            value.CreationTimeId != value.DeletionTimeId)
            return false;

        return offset == 6 ? value.CreationTimeId < time - 1 : value.CreationTimeId == time - 1;
    }

    private static TableRow? FindValue(IEnumerable<int> ids, ILookup<int, TableRow> values)
    {
        using var matches = ids.GetEnumerator();
        if (!matches.MoveNext()) return null;
        int id = matches.Current;
        return !matches.MoveNext() && TableRowIndex.FindUnique(values, id) is { } value &&
            Db1PhaseDefinitionReader.IsCommentValue(value) ? value : null;
    }
}
