namespace TdbIO.Internal;

internal sealed class ComponentModelReader(IReadOnlyList<TableSection> sections, IReadOnlyDictionary<int, string> stringPool)
{
    private readonly ILookup<int, TableRow> connections =
        TableRowIndex.Create(sections, ModelConnection.TableKey, ModelConnection.RowSize);
    private readonly ILookup<int, TableRow> macroComponents =
        TableRowIndex.Create(sections, ModelMacroComponent.TableKey, ModelMacroComponent.RowSize);

    internal ModelObject? Read(ObjectRow item, int phase, IReadOnlyDictionary<string, string>? text,
        IReadOnlyDictionary<string, double>? numbers, IReadOnlyDictionary<string, long>? numberOffsets)
    {
        if (item.Subtype != 0) return null;
        if (item.Type == ModelConnection.TypeCode && TableRowIndex.FindUnique(connections, item.Id) is { } connection &&
            Bytes.I32(connection.Body.Span, 4) == ModelConnection.TypeCode)
        {
            ReadOnlySpan<byte> joint = connection.Body.Span;
            int nameId = Bytes.I32(joint, 12);
            int primaryId = Bytes.I32(joint, 16);
            int secondaryId = Bytes.I32(joint, 20);
            return new ModelConnection(item, phase, Bytes.I32(joint, 8), text, numbers)
            {
                NumericAttributeOffsets = numberOffsets,
                NameStringId = nameId > 0 ? nameId : null,
                Name = nameId > 0 ? stringPool.GetValueOrDefault(nameId) : null,
                PrimaryObjectId = primaryId > 0 ? primaryId : null,
                FirstSecondaryObjectId = secondaryId > 0 ? secondaryId : null,
                StoredSecondaryObjectCount = Bytes.I32(joint, 24),
            };
        }

        if (item.Type != ModelMacroComponent.TypeCode || TableRowIndex.FindUnique(macroComponents, item.Id) is not { } macro)
            return null;

        ReadOnlySpan<byte> body = macro.Body.Span;
        int code = Bytes.I32(body, 16);
        int field20 = Bytes.I32(body, 20);
        if (Bytes.I32(body, 4) != ModelMacroComponent.TypeCode || code <= 0 || field20 is not (896 or 897))
            return null;

        return new ModelMacroComponent(item, phase, code, field20, text, numbers)
        {
            NumericAttributeOffsets = numberOffsets,
        };
    }

    internal static void LinkCoordinateSystems(ModelCoordinateRows coordinateRows,
        IReadOnlyList<ModelConnection> connections, IReadOnlyList<ModelMacroComponent> macros)
    {
        foreach (var connection in connections)
            (connection.StoredCoordinateSystem, connection.StoredCoordinateAxes) = Read(connection.Id);
        foreach (var macro in macros)
            (macro.StoredCoordinateSystem, macro.StoredCoordinateAxes) = Read(macro.Id);

        (CoordsysRow?, CoordsysAxesRow?) Read(int id)
        {
            if (TableRowIndex.FindUnique(coordinateRows.Origins, id) is not { } origin)
                return (null, null);
            CoordsysRow system = origin.AsCoordsys();
            ReadOnlySpan<double> values = [system.X, system.Y, system.Z, system.Length];
            for (int i = 0; i < values.Length; i++)
                if (!double.IsFinite(values[i]))
                    throw FormatError.At("component coordinate system values must be finite", origin.Offset + 9 + i * sizeof(double));

            return (system, TableRowIndex.FindUnique(coordinateRows.Directions, system.AttrId)?.AsCoordsysAxes());
        }
    }

    internal static void LinkInputs(IReadOnlyList<TableSection> sections, IReadOnlyList<ModelConnection> connections,
        IReadOnlyList<ModelMacroComponent> macros, IReadOnlyDictionary<int, ModelPoint> points,
        Func<int, ModelObject?> findObject)
    {
        ConnectionInputReader.Link(sections, connections, points, findObject);

        if (macros.Count == 0) return;
        var macrosById = macros.ToDictionary(macro => macro.Id);
        var inputIds = new Dictionary<ModelMacroComponent, List<int>>();
        var seen = new HashSet<(int MacroId, int InputId)>();
        foreach (var section in sections)
        {
            if (section.Key != RelationRow.ObjectLinkTableKey || section.RowSize != RelationRow.ExpectedRowSize) continue;
            foreach (var row in section.Rows)
            {
                if (!row.IsActive) continue;
                ReadOnlySpan<byte> body = row.Body.Span;
                if (Bytes.I32(body, 4) != ModelMacroComponent.TypeCode) continue;
                int macroId = Bytes.I32(body, 8);
                int inputId = Bytes.I32(body, 12);
                if (inputId <= 0 || inputId == macroId || !macrosById.TryGetValue(macroId, out var macro) ||
                    !seen.Add((macroId, inputId))) continue;
                if (!inputIds.TryGetValue(macro, out var members))
                    inputIds.Add(macro, members = []);
                members.Add(inputId);
            }
        }

        foreach (var (macro, members) in inputIds)
        {
            macro.InputObjectIds = members.AsReadOnly();
            macro.InputObjects = members.Select(findObject).OfType<ModelObject>().ToList().AsReadOnly();
        }
    }
}
