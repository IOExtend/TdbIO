namespace TdbIO.Internal;

internal sealed class ObjectAttributeReader
{
    private readonly Dictionary<int, Dictionary<string, double>> numbers = new();
    private readonly Dictionary<int, Dictionary<string, long>> numberOffsets = new();
    private readonly Dictionary<int, Dictionary<string, string>> text = new();

    internal ObjectAttributeReader(IReadOnlyList<TableSection> sections, IReadOnlyDictionary<int, string> stringPool)
    {
        var numAttrRows = TableRowIndex.ReadFirstNonDeletedRows(sections, NumAttrRow.TableKey, NumAttrRow.ExpectedRowSize,
            r => r.AsNumAttr());
        var strAttrRows = TableRowIndex.ReadFirstNonDeletedRows(sections, StrAttrRow.TableKey, StrAttrRow.ExpectedRowSize,
            r => r.AsStrAttr());
        var numDefRows = TableRowIndex.ReadFirstNonDeletedRows(sections, NumAttrAttrRow.TableKey, NumAttrAttrRow.ExpectedRowSize,
            r => (Row: r.AsNumAttrAttr(), Offset: r.Offset + 1));
        var strDefRows = TableRowIndex.ReadFirstNonDeletedRows(sections, StrAttrAttrRow.TableKey, StrAttrAttrRow.ExpectedRowSize,
            r => r.AsStrAttrAttr());

        var numDefs = new Dictionary<int, (string Name, double Value, long Offset)>(numDefRows.Count);
        foreach (var (nd, offset) in numDefRows)
            if (!string.IsNullOrEmpty(nd.Name))
                numDefs[nd.Id] = (nd.Name, nd.Value, offset + 8);

        var strDefs = new Dictionary<int, (string Name, string Value)>(strDefRows.Count);
        foreach (var sd in strDefRows)
        {
            if (string.IsNullOrEmpty(sd.Name)) continue;
            string val = !string.IsNullOrEmpty(sd.Value)
                ? sd.Value
                : (sd.ValueId > 0 && stringPool.TryGetValue(sd.ValueId, out var spVal) ? spVal : string.Empty);
            strDefs[sd.Id] = (sd.Name, val);
        }

        foreach (var na in numAttrRows)
        {
            if (numDefs.TryGetValue(na.AttrId, out var def))
            {
                if (!numbers.TryGetValue(na.FatherId, out var dict))
                    numbers[na.FatherId] = dict = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
                dict[def.Name] = def.Value;

                if (!numberOffsets.TryGetValue(na.FatherId, out var offDict))
                    numberOffsets[na.FatherId] = offDict = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
                offDict[def.Name] = def.Offset;
            }
        }

        foreach (var sa in strAttrRows)
        {
            if (strDefs.TryGetValue(sa.AttrId, out var def))
            {
                if (!text.TryGetValue(sa.FatherId, out var dict))
                    text[sa.FatherId] = dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                dict[def.Name] = def.Value;
            }
        }
    }

    internal (Dictionary<string, string>? Text, Dictionary<string, double>? Numbers, Dictionary<string, long>? NumberOffsets)
        ForObject(int id) =>
        (text.GetValueOrDefault(id), numbers.GetValueOrDefault(id), numberOffsets.GetValueOrDefault(id));
}
