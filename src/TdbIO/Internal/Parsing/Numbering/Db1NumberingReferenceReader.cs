namespace TdbIO.Internal;

internal static class Db1NumberingReferenceReader
{
    internal static Dictionary<int, int> ReadModelEntryIds(IReadOnlyList<TableSection> sections)
    {
        var rows = TableRowIndex.ReadFirstNonDeletedRows(sections, ObjectNumberingRow.TableKey,
            ObjectNumberingRow.ExpectedRowSize, row => row.AsObjectNumbering());
        var ids = new Dictionary<int, int>(rows.Count);
        foreach (var row in rows) ids[row.Id] = row.NumberingEntryId;
        return ids;
    }

    internal static IEnumerable<Db1NumberingReference> Read(IReadOnlyList<TableSection> sections)
    {
        var associations = sections.Where(section => section.Key == ObjectNumberingRow.TableKey &&
            section.RowSize == ObjectNumberingRow.ExpectedRowSize).ToArray();
        if (associations.Length == 0) yield break;

        var entries = new Dictionary<int, (int TableKey, TableRow Row)?>();
        var sources = new Dictionary<(int Id, byte Marker), (int TableKey, TableRow Row)?>();
        foreach (var section in sections)
        {
            if (section.Key is not int key) continue;
            switch (key, section.RowSize)
            {
                case (ObjectRow.TableKey, ObjectRow.ExpectedRowSize):
                case (GeneratedReinforcementMemberIdentityRow.TableKey, GeneratedReinforcementMemberIdentityRow.ExpectedRowSize):
                    foreach (var row in section.Rows)
                    {
                        if (!row.IsActive && !row.IsDeleted) continue;
                        var identity = (Id: Bytes.I32(row.Body.Span, 0), row.Marker);
                        if (identity.Id > 0 && !sources.TryAdd(identity, (key, row))) sources[identity] = null;
                    }
                    break;
                case (PartNumberingRow.TableKey, PartNumberingRow.ExpectedRowSize):
                case (AssemblyNumberingRow.TableKey, AssemblyNumberingRow.ExpectedRowSize):
                case (ReinforcementNumberingRow.TableKey, ReinforcementNumberingRow.ExpectedRowSize):
                    foreach (var row in section.Rows)
                    {
                        if (!row.IsActive) continue;
                        int id = Bytes.I32(row.Body.Span, 0);
                        if (id > 0 && !entries.TryAdd(id, (key, row))) entries[id] = null;
                    }
                    break;
            }
        }

        foreach (var section in associations)
        {
            foreach (var row in section.Rows)
            {
                var association = row.AsObjectNumbering();
                var entry = entries.GetValueOrDefault(association.NumberingEntryId);
                var source = sources.GetValueOrDefault((association.Id, row.Marker));
                yield return new Db1NumberingReference(row, association, entry?.TableKey, entry?.Row)
                {
                    SourceTableKey = source?.TableKey,
                    SourceRow = source?.Row,
                };
            }
        }
    }
}
