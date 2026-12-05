namespace TdbIO.Internal;

internal static class WeldModelReader
{
    internal static (List<ModelWeld> Welds, Dictionary<int, ModelWeld> ById) Read(
        IReadOnlyList<TableSection> sections,
        IReadOnlyDictionary<int, ObjectRow> objects,
        IReadOnlyDictionary<int, int> phases,
        ObjectAttributeReader attributes,
        IReadOnlyDictionary<int, string> stringPool)
    {
        var weldRows = TableRowIndex.ReadFirstNonDeletedRows(sections, WeldingRow.TableKey, WeldingRow.ExpectedRowSize,
            r => r.AsWelding());
        var welds = new List<ModelWeld>(weldRows.Count);
        var weldsById = new Dictionary<int, ModelWeld>(weldRows.Count);
        var weldSeamAttributes = TableRowIndex.Create(sections, WeldSeamAttrRow.TableKey, WeldSeamAttrRow.ExpectedRowSize);
        var weldCommonAttributes = TableRowIndex.Create(sections, WeldCommonAttrRow.TableKey, WeldCommonAttrRow.ExpectedRowSize);
        foreach (var w in weldRows)
        {
            var obj = objects.GetValueOrDefault(w.Id);
            int phase = phases.GetValueOrDefault(w.Id);
            var (strAttrs, numAttrs, numericOffsets) = attributes.ForObject(w.Id);

            WeldCommonAttrRow? common = TableRowIndex.FindUnique(weldCommonAttributes, w.CommonAttrId)?.AsWeldCommonAttr();

            var weld = new ModelWeld(
                w.Id,
                obj.Guid,
                obj.Type,
                obj.Subtype,
                phase,
                obj.ParentId > 0 ? obj.ParentId : null,
                obj.AssemblyId > 0 ? obj.AssemblyId : null,
                w.CommonAttrId,
                strAttrs,
                numAttrs)
            {
                NumericAttributeOffsets = numericOffsets,
                StoredWelding = w,
                StoredSeam1Attributes = TableRowIndex.FindUnique(weldSeamAttributes, w.Seam1Id)?.AsWeldSeamAttr(),
                StoredSeam2Attributes = TableRowIndex.FindUnique(weldSeamAttributes, w.Seam2Id)?.AsWeldSeamAttr(),
                StoredCommonAttributes = common,
                ReferenceText = common is { ReferenceTextId: > 0 } attr ? stringPool.GetValueOrDefault(attr.ReferenceTextId) : null,
            };

            welds.Add(weld);
            weldsById[w.Id] = weld;
        }

        return (welds, weldsById);
    }
}
