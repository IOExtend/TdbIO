namespace TdbIO.Internal;

internal static class ModelObjectReader
{
    internal static (Dictionary<int, ModelObject> Objects, Dictionary<int, ReinforcementNumberingRow> ReinforcementNumbering)
        ReadRemaining(IReadOnlyList<TableSection> sections, IReadOnlyList<ObjectRow> objectRows,
            Func<int, bool> hasSpecificObject, IReadOnlyDictionary<int, int> phases,
            IReadOnlyDictionary<int, int> objNumberIds, ObjectAttributeReader attributes)
    {
        var reinforcementNumbering = new Dictionary<int, ReinforcementNumberingRow>();
        foreach (var row in TableRowIndex.ReadFirstNonDeletedRows(sections, ReinforcementNumberingRow.TableKey, ReinforcementNumberingRow.ExpectedRowSize,
                     r => r.AsReinforcementNumbering()))
        {
            reinforcementNumbering[row.Id] = row;
        }

        var connectionRows = TableRowIndex.Create(sections, ModelConnection.TableKey, ModelConnection.RowSize);
        var remainingObjectsById = new Dictionary<int, ModelObject>();
        foreach (var o in objectRows)
        {
            if (hasSpecificObject(o.Id)) continue;
            int phase = phases.GetValueOrDefault(o.Id);
            var (strAttrs, numAttrs, numericOffsets) = attributes.ForObject(o.Id);
            if (o.Type == ModelReinforcement.TypeCode)
            {
                ReinforcementNumberingRow? numbering = objNumberIds.TryGetValue(o.Id, out int entry)
                    && reinforcementNumbering.TryGetValue(entry, out var stored) ? stored : null;
                remainingObjectsById[o.Id] = new ModelReinforcement(o, phase, numbering, strAttrs, numAttrs)
                {
                    NumericAttributeOffsets = numericOffsets,
                };
            }
            else if (o is { Type: ModelConnection.TypeCode, Subtype: 0 } &&
                TableRowIndex.FindUnique(connectionRows, o.Id) is { } connection &&
                Bytes.I32(connection.Body.Span, 4) == ModelConnection.TypeCode)
            {
                int number = Bytes.I32(connection.Body.Span, 8);
                remainingObjectsById[o.Id] = new ModelConnection(o, phase, number, strAttrs, numAttrs)
                {
                    NumericAttributeOffsets = numericOffsets,
                };
            }
            else if (o is { Type: ModelGeneratedReinforcementGroup.TypeCode, Subtype: 0 })
            {
                remainingObjectsById[o.Id] = new ModelGeneratedReinforcementGroup(o, phase, strAttrs, numAttrs)
                {
                    NumericAttributeOffsets = numericOffsets,
                };
            }
            else if (o is { Type: ModelReinforcementSplice.TypeCode, Subtype: 0 })
            {
                remainingObjectsById[o.Id] = new ModelReinforcementSplice(o, phase, strAttrs, numAttrs)
                {
                    NumericAttributeOffsets = numericOffsets,
                };
            }
            else if (o is { Type: ModelPourObject.TypeCode, Subtype: 0 })
            {
                remainingObjectsById[o.Id] = new ModelPourObject(o, phase, strAttrs, numAttrs)
                {
                    NumericAttributeOffsets = numericOffsets,
                };
            }
            else if (o is { Type: ModelPourUnit.TypeCode, Subtype: 0 })
            {
                remainingObjectsById[o.Id] = new ModelPourUnit(o, phase, strAttrs, numAttrs)
                {
                    NumericAttributeOffsets = numericOffsets,
                };
            }
            else if (o is { Type: ModelRebarLegSurface.TypeCode, Subtype: 1 })
            {
                remainingObjectsById[o.Id] = new ModelRebarLegSurface(o, phase, strAttrs, numAttrs)
                {
                    NumericAttributeOffsets = numericOffsets,
                };
            }
            else if (o is { Type: ModelRebarModifier.TypeCode, Subtype: ModelRebarModifier.EndDetailSubtype or ModelRebarModifier.SplitterSubtype })
            {
                remainingObjectsById[o.Id] = new ModelRebarModifier(o, phase, strAttrs, numAttrs)
                {
                    NumericAttributeOffsets = numericOffsets,
                };
            }
            else
            {
                remainingObjectsById[o.Id] = new ModelObject(
                    o.Id, o.Guid, o.Type, o.Subtype, phase,
                    o.ParentId > 0 ? o.ParentId : null, o.AssemblyId > 0 ? o.AssemblyId : null, strAttrs, numAttrs)
                {
                    NumericAttributeOffsets = numericOffsets,
                };
            }
        }

        return (remainingObjectsById, reinforcementNumbering);
    }
}
