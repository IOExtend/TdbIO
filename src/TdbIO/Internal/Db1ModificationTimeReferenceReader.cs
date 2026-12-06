namespace TdbIO.Internal;

internal sealed class Db1ModificationTimeReferenceReader
{
    private readonly record struct ReferenceKey(int ObjectId, byte Marker, long TimeId);

    private readonly ILookup<ReferenceKey, Db1ModificationTimeReference> _rows;

    private Db1ModificationTimeReferenceReader(IEnumerable<(ReferenceKey Key, Db1ModificationTimeReference Row)> rows) =>
        _rows = rows.ToLookup(entry => entry.Key, entry => entry.Row);

    internal static Db1ModificationTimeReferenceReader Create(IReadOnlyList<TableSection> sections, IReadOnlyList<TableRow> events)
    {
        var requested = new HashSet<ReferenceKey>();
        foreach (var row in events)
        {
            var modification = row.AsObjectModification();
            if (UsesTimeReference(row, modification))
                requested.Add(new ReferenceKey(modification.Id, row.Marker, (long)modification.ModTime - 1));
        }

        return new Db1ModificationTimeReferenceReader(ReadCandidates(sections, requested));
    }

    internal Db1ModificationTimeReference? Find(TableRow row, ObjectModificationRow modification, TableRow? modelObject)
    {
        if (!UsesTimeReference(row, modification)) return null;
        long timeId = (long)modification.ModTime - 1;
        Db1ModificationTimeReference? match = null;
        foreach (var candidate in _rows[new ReferenceKey(modification.Id, row.Marker, timeId)])
        {
            if (!Matches(row, modification, modelObject, candidate, timeId)) continue;
            if (match.HasValue) return null;
            match = candidate;
        }
        return match;
    }

    private static bool UsesTimeReference(TableRow row, ObjectModificationRow modification) => modification.ModType switch
    {
        52 => modification.ModTime == row.CreationTimeId - 2,
        1 or 2 or 3 or 5 or 50 or 98 or 103 or 104 or 105 or 107 => true,
        _ => false,
    };

    private static bool Matches(TableRow row, ObjectModificationRow modification, TableRow? modelObject,
        Db1ModificationTimeReference target, long timeId)
    {
        int key = target.TableKey;
        return modification.ModType switch
        {
            1 => key is NumAttrRow.TableKey or StrAttrRow.TableKey,
            2 => key == ObjectPhaseRow.TableKey,
            3 => key == ObjectRow.TableKey,
            5 => key == CoordsysRow.TableKey,
            50 => target.Row.DeletionTimeId == timeId &&
                key is WeldingRow.TableKey or PartRow.TableKey or NumAttrRow.TableKey or CoordsysRow.TableKey,
            52 => key == WeldingRow.TableKey &&
                target.Row.DeletionTimeId == timeId && target.Row.CreationTimeId < timeId,
            98 when key == Db1ReferenceModelReader.TableKey =>
                row.IsActive && modification.DependencyId == 0 && row.DeletionTimeId == timeId + 2 &&
                modelObject?.AsObject() is { Type: 48, Subtype: 0 } &&
                target.Row.DeletionTimeId == timeId && target.Row.CreationTimeId < timeId,
            98 => target.Row.DeletionTimeId == timeId &&
                key is ObjectRow.TableKey or AssemblyRow.TableKey or CoordsysRow.TableKey or PointRow.TableKey or
                    WeldingRow.TableKey or StrAttrRow.TableKey or ReinforcementPathReader.DefinitionTableKey or
                    6 or 37 or 92 or 113 or 122 or 136,
            103 or 104 or 107 => key == StrAttrRow.TableKey && target.Row.CreationTimeId == timeId,
            105 => key == NumAttrRow.TableKey && target.Row.CreationTimeId == timeId,
            _ => false,
        };
    }

    private static IEnumerable<(ReferenceKey, Db1ModificationTimeReference)> ReadCandidates(
        IReadOnlyList<TableSection> sections, HashSet<ReferenceKey> requested)
    {
        if (requested.Count == 0) yield break;
        foreach (var section in sections)
        {
            if (section.Key is not int key) continue;
            bool isAttribute = (key, section.RowSize) is
                (NumAttrRow.TableKey, NumAttrRow.ExpectedRowSize) or (StrAttrRow.TableKey, StrAttrRow.ExpectedRowSize);
            if (!isAttribute && (key, section.RowSize) is not (
                (ObjectRow.TableKey, ObjectRow.ExpectedRowSize) or (AssemblyRow.TableKey, AssemblyRow.ExpectedRowSize) or
                (CoordsysRow.TableKey, CoordsysRow.ExpectedRowSize) or (PartRow.TableKey, PartRow.ExpectedRowSize) or
                (PointRow.TableKey, PointRow.ExpectedRowSize) or (WeldingRow.TableKey, WeldingRow.ExpectedRowSize) or
                (Db1ReferenceModelReader.TableKey, Db1ReferenceModelReader.ExpectedRowSize) or
                (ObjectPhaseRow.TableKey, ObjectPhaseRow.ExpectedRowSize) or
                (ReinforcementPathReader.DefinitionTableKey, ReinforcementPathReader.DefinitionRowSize) or
                (6, 104) or (37, 36) or (92, 96) or (113, 28) or (122, 16) or (136, 48)))
                continue;

            foreach (var row in section.Rows)
            {
                int owner = Bytes.I32(row.Body.Span, isAttribute ? 8 : 0);
                var reference = new Db1ModificationTimeReference(key, row);
                var stamp = new ReferenceKey(owner, row.Marker, row.DeletionTimeId);
                if (requested.Contains(stamp)) yield return (stamp, reference);
                if (!isAttribute || row.CreationTimeId == row.DeletionTimeId) continue;
                stamp = new ReferenceKey(owner, row.Marker, row.CreationTimeId);
                if (requested.Contains(stamp)) yield return (stamp, reference);
            }
        }
    }
}
