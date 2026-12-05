namespace TdbIO.Internal;

internal static class ReinforcementModifierReader
{
    internal static void Link(IReadOnlyList<TableSection> sections, IReadOnlyList<ModelRebarModifier> modifiers,
        ILookup<int, TableRow> geometryPoints, ILookup<int, TableRow> directions, ILookup<int, TableRow> valueBlocks)
    {
        if (modifiers.Count == 0) return;
        var endDetails = TableRowIndex.Create(sections, 120, 72);
        var splitters = TableRowIndex.Create(sections, 122, 16);
        var splitterSettings = TableRowIndex.Create(sections, 121, 76);
        var origins = TableRowIndex.Create(sections, CoordsysRow.TableKey, CoordsysRow.ExpectedRowSize);
        const int listOffset = 4;
        foreach (var modifier in modifiers)
        {
            var rows = modifier.Subtype == ModelRebarModifier.EndDetailSubtype ? endDetails : splitters;
            if (TableRowIndex.FindUnique(rows, modifier.Id) is not { } row) continue;

            if (modifier.Subtype == ModelRebarModifier.SplitterSubtype)
            {
                int settingsId = Bytes.I32(row.Body.Span, 8);
                modifier.SplitterSettingsId = settingsId > 0 ? settingsId : null;
                if (TableRowIndex.FindUnique(splitterSettings, settingsId) is { } settings)
                    modifier.StoredSplitterSettings = new(ReadDistance(settings, 8),
                        Bytes.I32(settings.Body.Span, 40), Bytes.I32(settings.Body.Span, 28), ReadDistance(settings, 32));
            }
            else
            {
                var body = row.Body.Span;
                int settingsId = Bytes.I32(body, 16);
                modifier.EndDetailHookSettingsId = settingsId > 0 ? settingsId : null;
                if (TableRowIndex.FindUnique(valueBlocks, settingsId) is { } block)
                    modifier.StoredEndDetailHookSettings = ReadEndDetailHookSettings(block);

                // Limit reconstruction to the confirmed selector and option pattern.
                modifier.HasSupportedHookLayout = Bytes.I32(body, 8) == 0 && Bytes.I32(body, 12) == 2 &&
                    Bytes.I32(body, 28) == 2 && Bytes.I32(body, 52) == 0 && Bytes.I32(body, 56) == 0 &&
                    Bytes.I32(body, 60) == 1 && Bytes.I32(body, 64) == 0 && Bytes.I32(body, 68) == 0x3FC0F;
            }

            int pointListId = Bytes.I32(row.Body.Span, listOffset);
            if (pointListId > 0)
            {
                modifier.PointListId = pointListId;
                modifier.StoredPoints = GeometryPointListReader.Read(geometryPoints[pointListId],
                    row.Offset + 1 + listOffset) ?? [];
            }
            if (TableRowIndex.FindUnique(origins, modifier.Id) is not { } origin) continue;
            var coordinates = origin.AsCoordsys();
            if (TableRowIndex.FindUnique(directions, coordinates.AttrId) is not { } basis) continue;

            var frame = ReinforcementPathReader.ReadFrame(coordinates, origin.Offset + 1, basis);
            modifier.StoredFrame = frame;
            if (modifier.StoredPoints is not [var first, var second] ||
                !ReinforcementContourSectionReader.IsStraightVertex(first) ||
                !ReinforcementContourSectionReader.IsStraightVertex(second))
                continue;
            var start = frame.ToModelPoint(first.Position);
            var end = frame.ToModelPoint(second.Position);
            if (new ModelVector3D(end.X - start.X, end.Y - start.Y, end.Z - start.Z).Unit() is not null)
                modifier.ModelLine = Array.AsReadOnly(new[] { start, end });
        }
    }

    private static RebarEndDetailHookSettings? ReadEndDetailHookSettings(TableRow block)
    {
        var body = block.Body.Span;
        if (Bytes.I32(body, ReinforcementPathReader.NextBlockIdOffset) != 0 ||
            Bytes.I32(body, ReinforcementPathReader.ComponentCountOffset) != 4)
            return null;

        int first = ReinforcementPathReader.CoordinatesOffset;
        return new(Read(first), Read(first + 8), Read(first + 16), Read(first + 24));

        double? Read(int offset)
        {
            double value = Bytes.F64(block.Body.Span, offset);
            if (!double.IsFinite(value))
                throw FormatError.At("end detail hook value must be finite", block.Offset + 1 + offset);
            return value == int.MinValue ? null : value;
        }
    }

    private static double ReadDistance(TableRow row, int offset)
    {
        double value = Bytes.F64(row.Body.Span, offset);
        if (!double.IsFinite(value))
            throw FormatError.At("splitter settings distance must be finite", row.Offset + 1 + offset);
        return value;
    }
}
