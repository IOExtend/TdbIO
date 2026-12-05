namespace TdbIO.Internal;

internal static class AssemblyModelReader
{
    internal static (List<ModelAssembly> Assemblies, Dictionary<int, ModelAssembly> ById, List<AssemblyRow> Rows) Read(
        IReadOnlyList<TableSection> sections,
        IReadOnlyDictionary<int, ObjectRow> objects,
        IReadOnlyDictionary<int, int> phases,
        IReadOnlyDictionary<int, int> objNumberIds,
        ObjectAttributeReader attributes)
    {
        var assemblyRows = TableRowIndex.ReadFirstNonDeletedRows(sections, AssemblyRow.TableKey, AssemblyRow.ExpectedRowSize,
            r => r.AsAssembly());
        var assNumRows = TableRowIndex.ReadFirstNonDeletedRows(sections, AssemblyNumberingRow.TableKey, AssemblyNumberingRow.ExpectedRowSize,
            r => r.AsAssemblyNumbering());
        var assNumbering = new Dictionary<int, AssemblyNumberingRow>(assNumRows.Count);
        foreach (var an in assNumRows) assNumbering[an.Id] = an;

        var assemblies = new List<ModelAssembly>(assemblyRows.Count);
        var assembliesById = new Dictionary<int, ModelAssembly>(assemblyRows.Count);
        foreach (var a in assemblyRows)
        {
            var obj = objects.GetValueOrDefault(a.Id);
            int phase = phases.GetValueOrDefault(a.Id);
            int anId = objNumberIds.TryGetValue(a.Id, out int mappedAnId) ? mappedAnId : a.Id;
            assNumbering.TryGetValue(anId, out var an);
            var (strAttrs, numAttrs, numericOffsets) = attributes.ForObject(a.Id);

            var assembly = new ModelAssembly(
                a.Id,
                obj.Guid,
                obj.Type,
                obj.Subtype,
                phase,
                obj.ParentId > 0 ? obj.ParentId : null,
                a.Name,
                an.Prefix ?? string.Empty,
                an.StartNumber,
                an.FPos,
                a.Type,
                a.Class,
                strAttrs,
                numAttrs)
            {
                NumericAttributeOffsets = numericOffsets,
                ParentAssemblyId = obj.AssemblyId > 0 && obj.AssemblyId != a.Id ? obj.AssemblyId : null,
                MainObjectId = a.MainPartId > 0 ? a.MainPartId : null,
            };

            assemblies.Add(assembly);
            assembliesById[a.Id] = assembly;
        }

        return (assemblies, assembliesById, assemblyRows);
    }
}
