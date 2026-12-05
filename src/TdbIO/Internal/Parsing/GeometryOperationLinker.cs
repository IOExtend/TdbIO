namespace TdbIO.Internal;

internal static class GeometryOperationLinker
{
    internal static IReadOnlyList<ModelPlaneOperation> LinkPlanes(IReadOnlyList<TableSection> sections,
        ILookup<int, TableRow> directions, Func<int, ModelObject?> findObject)
    {
        var rows = ActiveRelations(sections)
            .Where(row => Bytes.I32(row.Body.Span, 4) is 9 or 12)
            .ToArray();
        if (rows.Length == 0) return [];

        var origins = TableRowIndex.Create(sections, CoordsysRow.TableKey, CoordsysRow.ExpectedRowSize);
        var operations = new List<ModelPlaneOperation>();
        var byTarget = new Dictionary<ModelObject, List<ModelPlaneOperation>>();
        foreach (var row in rows)
        {
            RelationRow relation = row.AsRelation();
            if (findObject(relation.Id1) is not { } target) continue;
            target.StoredPlaneOperationCount++;
            if (findObject(relation.Id2) is not { } operand ||
                operand.Type != relation.Type || TableRowIndex.FindUnique(origins, operand.Id) is not { } origin)
                continue;

            CoordsysRow coordinates = origin.AsCoordsys();
            if (TableRowIndex.FindUnique(directions, coordinates.AttrId) is not { } basis)
                continue;

            long bodyOffset = origin.Offset + 1;
            ValidatePlaneCoordinate(coordinates.X, bodyOffset + 8);
            ValidatePlaneCoordinate(coordinates.Y, bodyOffset + 16);
            ValidatePlaneCoordinate(coordinates.Z, bodyOffset + 24);
            ValidatePlaneCoordinate(coordinates.Length, bodyOffset + 32);
            CoordsysAxesRow axes = basis.AsCoordsysAxes();
            ModelVector3D a = axes.FirstDirection, b = axes.SecondDirection;
            var cross = new ModelVector3D(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
            double length = double.Hypot(double.Hypot(cross.X, cross.Y), cross.Z);
            if (!double.IsFinite(length) || length == 0)
                throw FormatError.At("plane operation directions must define a plane", basis.Offset + 1);

            var normal = new ModelVector3D(cross.X / length, cross.Y / length, cross.Z / length);
            var operation = new ModelPlaneOperation(relation, target, operand, coordinates, axes, normal)
            {
                RelationCreationTimeId = row.CreationTimeId,
            };
            operations.Add(operation);
            if (!byTarget.TryGetValue(target, out var list))
                byTarget.Add(target, list = []);
            list.Add(operation);
        }
        foreach (var (target, list) in byTarget) target.PlaneOperations = list.AsReadOnly();
        return operations.AsReadOnly();

        static void ValidatePlaneCoordinate(double value, long offset)
        {
            if (!double.IsFinite(value))
                throw FormatError.At("plane operation coordinate system values must be finite", offset);
        }
    }

    internal static void LinkSolids(IReadOnlyList<TableSection> sections, IReadOnlyDictionary<int, ModelPart> parts)
    {
        var operationsByTarget = new Dictionary<int, List<ModelPartGeometryOperation>>();
        foreach (TableRow row in ActiveRelations(sections))
        {
            if (Bytes.I32(row.Body.Span, 4) is not (11 or 38 or 39))
                continue;

            RelationRow relation = row.AsRelation();
            if (!parts.TryGetValue(relation.Id1, out var target) || target.Type != 2 ||
                !parts.TryGetValue(relation.Id2, out var operand) || operand.Type != relation.Type ||
                (operand.Type, operand.Subtype) is not ((11, 0 or 1 or 2) or (38, 0) or (39, 1)))
                continue;

            if (!operationsByTarget.TryGetValue(target.Id, out var operations))
                operationsByTarget.Add(target.Id, operations = []);

            var operation = new ModelPartGeometryOperation(relation, operand);
            operations.Add(operation);
            if (operation.IsCut)
                operand.IsCuttingOperand = true;
        }

        foreach (var (target, operations) in operationsByTarget)
            parts[target].GeometryOperations = operations.AsReadOnly();
    }

    private static IEnumerable<TableRow> ActiveRelations(IReadOnlyList<TableSection> sections) =>
        sections.Where(section => section.Key == RelationRow.TableKey && section.RowSize == RelationRow.ExpectedRowSize)
            .SelectMany(section => section.Rows)
            .Where(row => row.IsActive);
}
