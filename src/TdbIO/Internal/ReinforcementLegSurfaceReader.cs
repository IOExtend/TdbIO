namespace TdbIO.Internal;

internal static class ReinforcementLegSurfaceReader
{
    internal static void Link(IReadOnlyList<TableSection> sections,
        IReadOnlyList<ModelReinforcement> reinforcements, IReadOnlyList<ModelRebarLegSurface> surfaces,
        Func<int, ModelObject?> findObject)
    {
        if (surfaces.Count > 0)
        {
            var surfaceRows = TableRowIndex.Create(sections, 124, 226);
            var pickRows = TableRowIndex.Create(sections, 126, 60);
            foreach (var surface in surfaces)
            {
                if (TableRowIndex.FindUnique(surfaceRows, surface.Id) is not { } row) continue;

                var body = row.Body.Span;
                int parentId = Bytes.I32(body, 104);
                int pickId = Bytes.I32(body, 112);
                surface.ParentPartId = parentId > 0 ? parentId : null;
                surface.ParentPart = parentId > 0 ? findObject(parentId) as ModelPart : null;
                surface.LayerNumber = Bytes.I32(body, 144);
                surface.PickId = pickId > 0 ? pickId : null;
                if (TableRowIndex.FindUnique(pickRows, pickId) is { } pick)
                    surface.StoredPick = new(ReadVector(pick, 8), ReadVector(pick, 32));
            }
        }

        if (!reinforcements.Any(reinforcement => reinforcement.Subtype == 9)) return;
        var links = sections
            .Where(section => section.Key == RelationRow.TableKey && section.RowSize == RelationRow.ExpectedRowSize)
            .SelectMany(section => section.Rows)
            .Where(row => row.IsActive && Bytes.I32(row.Body.Span, 4) is 96 or 97)
            .ToLookup(row => Bytes.I32(row.Body.Span, 8));
        foreach (var reinforcement in reinforcements)
        {
            if (reinforcement.Subtype != 9) continue;

            var surfaceIds = new List<int>();
            var modifierIds = new List<int>();
            foreach (var link in links[reinforcement.Id])
            {
                var body = link.Body.Span;
                int target = Bytes.I32(body, 12);
                if (Bytes.I32(body, 4) == ModelRebarLegSurface.TypeCode)
                    surfaceIds.Add(target);
                else
                    modifierIds.Add(target);
            }
            if (surfaceIds.Count > 0)
            {
                reinforcement.LegSurfaceIds = surfaceIds.AsReadOnly();
                reinforcement.LegSurfaces = surfaceIds.Select(findObject).OfType<ModelRebarLegSurface>().ToList().AsReadOnly();
            }
            if (modifierIds.Count > 0)
            {
                reinforcement.ModifierIds = modifierIds.AsReadOnly();
                reinforcement.RebarModifiers = modifierIds.Select(findObject).OfType<ModelRebarModifier>().ToList().AsReadOnly();
            }
        }
    }

    private static ModelVector3D ReadVector(TableRow row, int offset) =>
        new(ReadCoordinate(row, offset), ReadCoordinate(row, offset + 8), ReadCoordinate(row, offset + 16));

    private static double ReadCoordinate(TableRow row, int offset)
    {
        double value = Bytes.F64(row.Body.Span, offset);
        if (!double.IsFinite(value))
            throw FormatError.At("reinforcement leg surface pick coordinate must be finite", row.Offset + 1 + offset);
        return value;
    }
}
