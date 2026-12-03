namespace TdbIO.Internal;

internal static class Db1NumberingReferenceReader
{
    internal static IEnumerable<Db1NumberingReference> Read(IReadOnlyList<TableSection> sections)
    {
        var entries = new Dictionary<int, (int TableKey, TableRow Row)?>();
        foreach (var section in sections)
        {
            if (section.Key is not int key || (key, section.RowSize) is not
                ((PartNumberingRow.TableKey, PartNumberingRow.ExpectedRowSize) or
                 (AssemblyNumberingRow.TableKey, AssemblyNumberingRow.ExpectedRowSize) or
                 (ReinforcementNumberingRow.TableKey, ReinforcementNumberingRow.ExpectedRowSize)))
                continue;

            foreach (var row in section.Rows)
            {
                if (!row.IsActive) continue;
                int id = Bytes.I32(row.Body.Span, 0);
                if (id > 0 && !entries.TryAdd(id, (key, row))) entries[id] = null;
            }
        }

        foreach (var section in sections)
        {
            if (section.Key != ObjectNumberingRow.TableKey || section.RowSize != ObjectNumberingRow.ExpectedRowSize)
                continue;

            foreach (var row in section.Rows)
            {
                var association = row.AsObjectNumbering();
                var entry = entries.GetValueOrDefault(association.NumberingEntryId);
                yield return new Db1NumberingReference(row, association, entry?.TableKey, entry?.Row);
            }
        }
    }
}
