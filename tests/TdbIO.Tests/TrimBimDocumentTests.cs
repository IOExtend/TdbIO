using System.Buffers.Binary;
using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public sealed class TrimBimDocumentTests
{
    private static readonly Guid First = new("6af47f8e-d874-4538-80de-f584ef897136");
    private static readonly Guid Second = new("971e66a2-a01f-4f06-9a94-593b176261ce");

    [Fact]
    public void DetectsTrimBimAndReadsMixedEndianGuidsInOrder()
    {
        var payload = TrimBimPayload(First, Second);
        using var stream = new MemoryStream(payload);
        Assert.Equal(TdbFileKind.TrimBim, TdbFile.DetectKind(stream));
        Assert.Equal(0, stream.Position);

        var document = Assert.IsType<TrimBimDocument>(TdbFile.Open(stream, "cache.data"));
        Assert.Equal(2, document.ObjectGuidCount);
        Assert.Equal(new[] { First, Second }, document.ReadObjectGuids().ToArray());
        Assert.Equal(payload, document.Payload.ToArray());
    }

    [Fact]
    public void ReadsAnEmptyGuidVector()
    {
        using var stream = new MemoryStream(TrimBimPayload());
        var document = Assert.IsType<TrimBimDocument>(TdbFile.Open(stream));
        Assert.Equal(0, document.ObjectGuidCount);
        Assert.Empty(document.ReadObjectGuids());
        Assert.Empty(document.ReadObjectPlacements());
        Assert.Empty(document.ReadObjectBoundingSpheres());
        Assert.Empty(document.ReadCoordinateReferences());
        Assert.Empty(document.ReadObjectLabels());
        Assert.Empty(document.ReadPropertySets());
        Assert.Empty(document.ReadObjectRelations());
        Assert.Equal(0, document.ReadObjectHierarchy().ObjectCount);
        Assert.Empty(document.ReadImportMetadata());
        Assert.Empty(document.ReadPolygonMeshes());
        Assert.Empty(document.ReadPolygonMeshInstances());
    }

    [Fact]
    public void ReadsSavedBoundingSpheresByPlacementIndex()
    {
        byte[][] placements = [Placement(2, 1, 0), Placement(0, 0, 0), Placement(2, 0, 0)];
        using var stream = new MemoryStream(TrimBimSpherePayload(placements,
            Sphere(-1, 2, 3, 0, 0, 0, 0, 0, 0, 0, 0),
            Sphere(4, -5, 6, 1, 2, 7, 4, 2, 3, 6, 1)));
        var document = Assert.IsType<TrimBimDocument>(TdbFile.Open(stream));

        Assert.Equal(new[]
        {
            new TrimBimObjectBoundingSphere(0, new(4, -5, 6), 7),
            new TrimBimObjectBoundingSphere(2, new(-1, 2, 3), 0),
        }, document.ReadObjectBoundingSpheres().ToArray());
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(0, -1)]
    [InlineData(0, double.NaN)]
    public void RejectsMalformedSavedBoundingSpheres(int index, double radius)
    {
        using var stream = new MemoryStream(TrimBimSpherePayload([Placement(2, index, 0)],
            Sphere(1, 2, 3, 1, radius, 1, 1, 1, 1, 1, 1)));
        var document = Assert.IsType<TrimBimDocument>(TdbFile.Open(stream));

        var error = Assert.Throws<InvalidDataException>(() => document.ReadObjectBoundingSpheres().ToArray());
        Assert.IsType<long>(error.Data["Offset"]);
    }

    [Fact]
    public void PreservesImportAttributeOrderDuplicateNamesAndEmptyValues()
    {
        using var stream = new MemoryStream(TrimBimImportPayload());
        var document = Assert.IsType<TrimBimDocument>(TdbFile.Open(stream));
        Assert.Equal(new[]
        {
            new TrimBimImportAttribute("PluginName", "Probe.dll"),
            new TrimBimImportAttribute("PluginVersion", "2.7 样\t"),
            new TrimBimImportAttribute("TrimBimConverter", "2026.9"),
            new TrimBimImportAttribute("PluginName", ""),
        }, document.ReadImportMetadata().ToArray());
    }

    [Fact]
    public void RejectsAnImportAttributeNameOutsideTheCache()
    {
        using var stream = new MemoryStream(TrimBimImportPayload(malformedName: true));
        var document = Assert.IsType<TrimBimDocument>(TdbFile.Open(stream));
        var error = Assert.Throws<InvalidDataException>(() => document.ReadImportMetadata().ToArray());
        Assert.IsType<long>(error.Data["Offset"]);
    }

    [Theory]
    [InlineData(true, 0, -1)]
    [InlineData(false, 1, 0)]
    public void ReadsCoordinateReferenceWithStoredAndDefaultDirections(bool quarterTurn, double x, double y)
    {
        using var stream = new MemoryStream(TrimBimCoordinatePayload(quarterTurn));
        var document = Assert.IsType<TrimBimDocument>(TdbFile.Open(stream));
        var reference = Assert.Single(document.ReadCoordinateReferences());
        Assert.Equal(new ModelVector3D(17.375, -23.5, 3.625), reference.WorldOrigin);
        Assert.Equal(new ModelVector3D(125.5, 0, -2.25), reference.MapOrigin);
        Assert.Equal(x, reference.XAxisAbscissa);
        Assert.Equal(y, reference.XAxisOrdinate);
        Assert.Equal(1, reference.Scale);
        Assert.Equal("LOCAL", reference.CrsName);
        Assert.Null(reference.Description);
        Assert.Equal("foot", reference.MapUnit);
        Assert.Equal(0.3048, reference.MetresPerMapUnit);
    }

    [Fact]
    public void RejectsACrsNameOffsetOutsideTheCache()
    {
        using var stream = new MemoryStream(TrimBimCoordinatePayload(badCrsOffset: true));
        var document = Assert.IsType<TrimBimDocument>(TdbFile.Open(stream));
        var error = Assert.Throws<InvalidDataException>(() => document.ReadCoordinateReferences().ToArray());
        Assert.IsType<long>(error.Data["Offset"]);
    }

    [Fact]
    public void ResolvesObjectLabelsByTheirStoredLinks()
    {
        using var stream = new MemoryStream(TrimBimLabelPayload());
        var document = Assert.IsType<TrimBimDocument>(TdbFile.Open(stream));
        Assert.Collection(document.ReadObjectLabels(),
            label => Assert.Equal(new TrimBimObjectLabel(0, "Узел 样板", "IFCWALL", "Exterior wall"), label),
            label => Assert.Equal(new TrimBimObjectLabel(1, null, "IFCBEAM", null), label));
    }

    [Fact]
    public void RejectsAnObjectLabelOutsideItsStringTable()
    {
        using var stream = new MemoryStream(TrimBimLabelPayload(nameIndex: 2));
        var document = Assert.IsType<TrimBimDocument>(TdbFile.Open(stream));
        var error = Assert.Throws<InvalidDataException>(() => document.ReadObjectLabels().ToArray());
        Assert.Contains("TrimBIM string index is outside the string vector", error.Message);
        Assert.IsType<long>(error.Data["Offset"]);
    }

    [Fact]
    public void ReadsTypedSharedPropertySetsWhenDefinitionsHaveTheSameName()
    {
        using var stream = new MemoryStream(TrimBimLabelPayload(withProperties: true));
        var document = Assert.IsType<TrimBimDocument>(TdbFile.Open(stream));
        var sets = document.ReadPropertySets().ToArray();
        Assert.Equal(2, sets.Length);
        Assert.All(sets, set => Assert.Equal("Sample properties", set.Name));
        Assert.Equal(new[] { 0, 1 }, sets[0].ObjectIndices);
        Assert.Equal(new[] { 1 }, sets[1].ObjectIndices);
        Assert.Equal(new[]
        {
            new TrimBimProperty("Label", TrimBimPropertyKind.Text, "Тест 样"),
            new TrimBimProperty("Count", TrimBimPropertyKind.Integer, -17),
            new TrimBimProperty("Active", TrimBimPropertyKind.Boolean, true),
            new TrimBimProperty("Ratio", TrimBimPropertyKind.Number, -0.25),
            new TrimBimProperty("Length", TrimBimPropertyKind.Length, 1234.5),
            new TrimBimProperty("Unknown", (TrimBimPropertyKind)99, 171u),
        }, sets[0].Properties);
        Assert.Equal(new TrimBimProperty("Label", TrimBimPropertyKind.Text, string.Empty), Assert.Single(sets[1].Properties));
    }

    [Fact]
    public void RejectsAPropertySetAssignedOutsideThePlacementVector()
    {
        using var stream = new MemoryStream(TrimBimLabelPayload(withProperties: true, propertyObjectIndex: 2));
        var document = Assert.IsType<TrimBimDocument>(TdbFile.Open(stream));
        var error = Assert.Throws<InvalidDataException>(() => document.ReadPropertySets().ToArray());
        Assert.Contains("TrimBIM property set object index is outside the placement vector", error.Message);
        Assert.IsType<long>(error.Data["Offset"]);
    }

    [Fact]
    public void ReadsUnitDeclarationsOnlyFromTheIfcProject()
    {
        using var stream = new MemoryStream(TrimBimLabelPayload(competingUnitsOwner: 0));
        var document = Assert.IsType<TrimBimDocument>(TdbFile.Open(stream));
        Assert.Equal(new TrimBimPropertyUnit(TrimBimPropertyKind.Length, "METRE", 0.001, 0.001),
            Assert.Single(document.ReadPropertyUnits()));
    }

    [Fact]
    public void LeavesUnitsUnknownWhenTheProjectHasTwoDeclarations()
    {
        using var stream = new MemoryStream(TrimBimLabelPayload(competingUnitsOwner: 1));
        var document = Assert.IsType<TrimBimDocument>(TdbFile.Open(stream));
        Assert.Empty(document.ReadPropertyUnits());
    }

    [Fact]
    public void IdentifiesAssemblyAndGroupRolesWhilePreservingTheirStoredCodes()
    {
        using var stream = new MemoryStream(TrimBimScenePayload(withGroups: true));
        var document = Assert.IsType<TrimBimDocument>(TdbFile.Open(stream));
        var relations = document.ReadObjectRelations().ToArray();
        Assert.Equal(new[] { 4, 5, 6, 5, 5, 2 }, relations.Select(relation => relation.KindCode).ToArray());
        Assert.Equal(new[] { new TrimBimObjectRelation(0, 1, 4), new TrimBimObjectRelation(4, 1, 2) },
            relations.Where(relation => relation.IsHierarchy).ToArray());
        Assert.Equal(4, relations.Count(relation => relation.IsGroupMembership));
        Assert.Equal(new TrimBimObjectRelation(4, 1, 2), Assert.Single(relations, relation => relation.IsSpatialContainment));

        var hierarchy = document.ReadObjectHierarchy();
        Assert.Equal(5, hierarchy.ObjectCount);
        Assert.Equal(0, hierarchy.DiscardedParentCount);
        Assert.Equal(0, hierarchy.GetParentIndex(1));
        Assert.Equal(4, hierarchy.GetSpatialParentIndex(1));
        Assert.Equal(4, hierarchy.GetContainmentParentIndex(1));
        Assert.False(new TrimBimObjectRelation(0, 1, 72).IsHierarchy);
        Assert.False(new TrimBimObjectRelation(0, 1, 72).IsGroupMembership);
    }

    [Fact]
    public void ResolvesReferenceHierarchyWithConflictsCyclesAndDuplicateLinks()
    {
        var hierarchy = TrimBimObjectHierarchy.Resolve(
        [
            new(1, 0, 1), new(0, 1, 3),
            new(0, 2, 1), new(1, 2, 3), new(4, 2, 2),
            new(1, 3, 4), new(1, 3, 4), new(4, 3, 2), new(5, 3, 2),
            new(4, 5, 2), new(0, 5, 5),
        ], objectCount: 6);

        Assert.Equal(2, hierarchy.DiscardedParentCount);
        Assert.Equal(new int?[] { 1, null, null, 1, null, 4 },
            Enumerable.Range(0, hierarchy.ObjectCount).Select(hierarchy.GetParentIndex));
        Assert.Equal(new int?[] { null, null, 4, null, null, 4 },
            Enumerable.Range(0, hierarchy.ObjectCount).Select(hierarchy.GetSpatialParentIndex));
        Assert.Equal(new int?[] { 1, null, 4, null, null, 4 },
            Enumerable.Range(0, hierarchy.ObjectCount).Select(hierarchy.GetContainmentParentIndex));
    }

    [Fact]
    public void RejectsARelationshipWithAnEndpointOutsideTheHierarchy()
    {
        Assert.Throws<ArgumentException>("relations", () => TrimBimObjectHierarchy.Resolve([new(2, 1, 2)], objectCount: 2));
    }

    [Fact]
    public void ReadsMeshVerticesAndContoursFromBothPolygonLists()
    {
        using var stream = new MemoryStream(MeshPayload());
        var document = Assert.IsType<TrimBimDocument>(TdbFile.Open(stream));
        var mesh = Assert.Single(document.ReadPolygonMeshes());
        Assert.Equal(0, mesh.MeshIndex);
        Assert.Equal(4, mesh.VertexCount);
        Assert.Equal(new ModelVector3D(-2.5, 0, 0), mesh.Vertices.ElementAt(1));
        Assert.Equal(new ModelVector3D(0, 0, 3.25), mesh.Vertices.ElementAt(3));
        var faces = mesh.Polygons.ToArray();
        Assert.Equal(2, faces.Length);
        Assert.All(faces, face => Assert.Equal(3, face.VertexCount));
        Assert.Equal(new ushort[] { 0, 2, 1 }, faces[0].VertexIndices);
        Assert.Equal(new ushort[] { 0, 1, 3 }, faces[1].VertexIndices);
        Assert.Null(faces[0].OuterContourIndex);
        Assert.Equal(0, faces[1].OuterContourIndex);
        Assert.Empty(document.ReadPolygonMeshInstances());
    }

    [Fact]
    public void LinksAHoleToItsExplicitOuterContour()
    {
        using var stream = new MemoryStream(MeshWithIndexedHole(1));
        var document = Assert.IsType<TrimBimDocument>(TdbFile.Open(stream));
        var contours = Assert.Single(document.ReadPolygonMeshes()).Polygons.ToArray();
        Assert.Equal(3, contours.Length);
        Assert.Null(contours[0].OuterContourIndex);
        Assert.Null(contours[1].OuterContourIndex);
        Assert.Equal(1, contours[2].OuterContourIndex);
        Assert.Equal(new ushort[] { 0, 1, 3 }, contours[2].VertexIndices);
    }

    [Fact]
    public void RejectsAHoleWhoseOuterContourDoesNotExist()
    {
        using var stream = new MemoryStream(MeshWithIndexedHole(2));
        var document = Assert.IsType<TrimBimDocument>(TdbFile.Open(stream));
        var mesh = Assert.Single(document.ReadPolygonMeshes());
        var error = Assert.Throws<InvalidDataException>(() => mesh.Polygons.ToArray());
        Assert.Equal(272L, error.Data["Offset"]);
    }

    [Fact]
    public void ReadsSharedPolygonMeshInstancesInObjectCoordinates()
    {
        using var stream = new MemoryStream(MeshInstancePayload());
        var document = Assert.IsType<TrimBimDocument>(TdbFile.Open(stream));
        Assert.Collection(document.ReadPolygonMeshInstances(),
            instance => Assert.Equal(new TrimBimPolygonMeshInstance(1, 0,
                new ModelVector3D(7.25, -2, 3), new ModelVector3D(0, 1, 0), new ModelVector3D(-1, 0, 0)), instance),
            instance => Assert.Equal(new TrimBimPolygonMeshInstance(0, 0,
                new ModelVector3D(0, 0, 0), new ModelVector3D(1, 0, 0), new ModelVector3D(0, 1, 0)), instance));
    }

    [Fact]
    public void ResolvesLayersOnInstancesSharingAMesh()
    {
        string[] layers = ["Structure", "Слой 样板", "Unused"];
        using var stream = new MemoryStream(TrimBimScenePayload(layers: layers, secondLayer: 1));
        var document = Assert.IsType<TrimBimDocument>(TdbFile.Open(stream));

        Assert.Equal(layers, document.ReadGeometryLayerNames());
        var instances = document.ReadPolygonMeshInstances().ToArray();
        Assert.Equal(new[] { 0, 0 }, instances.Select(instance => instance.MeshIndex));
        Assert.Equal(layers[..2], instances.Select(instance => instance.LayerName));
    }

    [Fact]
    public void RejectsAnOutOfRangeGeometryLayerIndexAtItsByteOffset()
    {
        byte[] payload = TrimBimScenePayload(layers: ["Structure"], secondLayer: 1);
        using var stream = new MemoryStream(payload);
        var document = Assert.IsType<TrimBimDocument>(TdbFile.Open(stream));

        Assert.Equal("Structure", Assert.Single(document.ReadGeometryLayerNames()));
        var error = Assert.Throws<InvalidDataException>(() => document.ReadPolygonMeshInstances().ToArray());
        Assert.Contains("geometry layer index", error.Message);
        Assert.Equal(payload.LongLength - 4, error.Data["Offset"]);
    }

    [Fact]
    public void ResolvesTheLayerOfAnAnalyticCurveSetInstance()
    {
        using var stream = new MemoryStream(TrimBimCurvePayload(layers: ["Outline"]));
        var document = Assert.IsType<TrimBimDocument>(TdbFile.Open(stream));

        Assert.Equal("Outline", Assert.Single(document.ReadCurveSetInstances()).LayerName);
    }

    [Fact]
    public void ResolvesMeshInCacheCoordinatesFromBothStoredPlacements()
    {
        using var stream = new MemoryStream(TrimBimScenePayload());
        var document = Assert.IsType<TrimBimDocument>(TdbFile.Open(stream));
        var placements = document.ReadObjectPlacements().ToArray();
        var instance = document.ReadPolygonMeshInstances().Last();
        var placement = placements[instance.ObjectIndex];

        Assert.Empty(document.ReadGeometryLayerNames());
        Assert.Null(instance.LayerName);
        Assert.Equal(new TrimBimGeometryPlacement(new(-4, 23, 0), new(-1, 0, 0), new(0, -1, 0), new(0, 0, 1)),
            placement.ResolveGeometryPlacement(instance.Origin, instance.AxisX, instance.AxisY));
    }

    [Fact]
    public void ResolvesAllThreeDirectionsAndScalesOnlyTheTranslations()
    {
        var placement = new TrimBimObjectPlacement(0, null, new(1.5, -2, 5), new(0, 2, 0), new(0, 0, 3));

        var resolved = placement.ResolveGeometryPlacement(new(4, 5, 6), new(0, 0, 2), new(1, 1, 0), 0.125);

        Assert.Equal(new TrimBimGeometryPlacement(new(4.6875, 0.75, 2.5),
            new(12, 0, 0), new(0, 2, 3), new(0, -4, 6)), resolved);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void RejectsInvalidGeometryCoordinateScales(double scale)
    {
        Assert.Throws<ArgumentOutOfRangeException>("coordinateScale", () =>
            default(TrimBimObjectPlacement).ResolveGeometryPlacement(default, default, default, scale));
    }

    [Fact]
    public void ReadsAnalyticCurvesAndTheirInstance()
    {
        using var stream = new MemoryStream(TrimBimCurvePayload());
        var document = Assert.IsType<TrimBimDocument>(TdbFile.Open(stream));
        var curves = Assert.Single(document.ReadCurveSets());
        Assert.Equal(new TrimBimLineSegment(new(0, 0, 0), new(1, 2, 3)), curves.Segments.First());
        Assert.Equal(new TrimBimCircularArc(new(5, 0, 0), new(0, 0, 1), new(1, 0, 0), 2, MathF.PI / 2),
            Assert.Single(curves.Arcs));
        var instance = Assert.Single(document.ReadCurveSetInstances());
        Assert.Equal(curves.CurveSetIndex, instance.CurveSetIndex);
        Assert.Equal(new ModelVector3D(8, 0, 0), instance.Origin);
        Assert.Equal(new TrimBimColor(9, 50, 200, 180), instance.Color);
        var placement = Assert.Single(document.ReadObjectPlacements());
        Assert.Equal(new TrimBimGeometryPlacement(new(8, 0, 0), new(1, 0, 0), new(0, 1, 0), new(0, 0, 1)),
            placement.ResolveGeometryPlacement(instance.Origin, instance.AxisX, instance.AxisY));
        Assert.Empty(document.ReadPolygonMeshInstances());
    }

    [Fact]
    public void ReadsTheExtendedVertexLayoutsAndPreservesStoredInstanceOrder()
    {
        using var stream = new MemoryStream(TrimBimSurfacePayload());
        var source = Assert.IsType<TrimBimDocument>(TdbFile.Open(stream));
        var meshes = source.ReadPolygonMeshes().ToArray();
        Assert.Equal(new[] { 0, 1, 2 }, meshes.Select(mesh => mesh.MeshIndex));
        Assert.All(meshes, mesh => Assert.Equal(new ModelVector3D(0, 1, 0), mesh.Vertices.Last()));
        Assert.Null(meshes[0].TextureCoordinates);
        Assert.Null(meshes[0].Normals);
        Assert.Equal(new TrimBimTextureCoordinate(0.25f, 0.75f), meshes[1].TextureCoordinates!.First());
        Assert.All(meshes[2].Normals!, normal => Assert.Equal(new ModelVector3D(0, 0, -1), normal));
        var instances = source.ReadPolygonMeshInstances().ToArray();
        Assert.Equal(new[] { 2, 0, 1 }, instances.Select(instance => instance.MeshIndex));
        Assert.Null(instances[0].TextureIndex);
        Assert.Equal(0, instances[2].TextureIndex);
        var texture = Assert.Single(source.ReadTextures());
        Assert.Equal(0, texture.TextureIndex);
        Assert.Equal(0x89, texture.ImageBytes.Span[0]);
    }

    [Fact]
    public void RejectsAnOutOfRangeSurfaceTextureIndex()
    {
        using var stream = new MemoryStream(TrimBimSurfacePayload(textureIndex: 1));
        var source = Assert.IsType<TrimBimDocument>(TdbFile.Open(stream));
        var error = Assert.Throws<InvalidDataException>(() => source.ReadPolygonMeshInstances().ToArray());
        Assert.Contains("texture index", error.Message);
    }

    [Fact]
    public void ReportsNonFiniteArcSweepAtItsByteOffset()
    {
        byte[] payload = TrimBimCurvePayload();
        BinaryPrimitives.WriteSingleLittleEndian(payload.AsSpan(payload.Length - 4), float.PositiveInfinity);
        using var stream = new MemoryStream(payload);
        var document = Assert.IsType<TrimBimDocument>(TdbFile.Open(stream));
        var arcs = Assert.Single(document.ReadCurveSets()).Arcs;
        var error = Assert.Throws<InvalidDataException>(() => arcs.ToArray());
        Assert.Equal(payload.LongLength - 4, error.Data["Offset"]);
    }

    [Fact]
    public void ReadsDistinctColorsForInstancesSharingAMesh()
    {
        using var stream = new MemoryStream(ColoredMeshInstancePayload());
        var document = Assert.IsType<TrimBimDocument>(TdbFile.Open(stream));
        var instances = document.ReadPolygonMeshInstances().ToArray();
        Assert.Equal(new[] { 0, 0 }, instances.Select(instance => instance.MeshIndex));
        Assert.Equal(new TrimBimColor(28, 94, 201, 64), instances[0].Color);
        Assert.Equal(new TrimBimColor(0, 255, 0, 255), instances[1].Color);
    }

    [Fact]
    public void RejectsAnInvalidPolygonMeshAppearanceIndex()
    {
        byte[] payload = ColoredMeshInstancePayload();
        Le32(2).CopyTo(payload, 564);
        using var stream = new MemoryStream(payload);
        var document = Assert.IsType<TrimBimDocument>(TdbFile.Open(stream));
        var error = Assert.Throws<InvalidDataException>(() => document.ReadPolygonMeshInstances().ToArray());
        Assert.Equal(564L, error.Data["Offset"]);
    }

    [Theory]
    [InlineData(552)] // Transform index.
    [InlineData(556)] // Object placement index.
    [InlineData(560)] // Geometry descriptor index.
    [InlineData(520)] // Polygon mesh index.
    public void RejectsAnInvalidPolygonMeshInstanceIndex(int invalidField)
    {
        byte[] payload = MeshInstancePayload();
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(invalidField), uint.MaxValue);
        using var stream = new MemoryStream(payload);
        var document = Assert.IsType<TrimBimDocument>(TdbFile.Open(stream));
        var error = Assert.Throws<InvalidDataException>(() => document.ReadPolygonMeshInstances().ToArray());
        Assert.Equal((long)invalidField, error.Data["Offset"]);
    }

    [Fact]
    public void RejectsAnOutOfRangePolygonIndexAtItsByteOffset()
    {
        byte[] payload = MeshPayload();
        BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(176), 4);
        using var stream = new MemoryStream(payload);
        var document = Assert.IsType<TrimBimDocument>(TdbFile.Open(stream));
        var polygon = Assert.Single(document.ReadPolygonMeshes()).Polygons.First();
        var error = Assert.Throws<InvalidDataException>(() => polygon.VertexIndices.ToArray());
        Assert.Equal(176L, error.Data["Offset"]);
    }

    [Fact]
    public void RejectsAnInvalidMeshVectorWithoutAffectingTheObjectReader()
    {
        byte[] payload = MeshPayload();
        Le32(int.MaxValue).CopyTo(payload, 88);
        using var stream = new MemoryStream(payload);
        var document = Assert.IsType<TrimBimDocument>(TdbFile.Open(stream));
        Assert.Empty(document.ReadObjectGuids());
        var error = Assert.Throws<InvalidDataException>(() => document.ReadPolygonMeshes().ToArray());
        Assert.Equal(92L, error.Data["Offset"]);
    }

    [Fact]
    public void ReadsPlacementsAndResolvesRelationshipIndicesInObjectOrder()
    {
        var parent = Placement(kind: 0, guidIndex: 1, x: 4.25);
        var child = Placement(kind: 0, guidIndex: 0, x: -7.125);
        var withoutGuid = Placement(kind: 4, guidIndex: 0, x: 2);
        var payload = TrimBimPayload([parent, child, withoutGuid],
            [Concat(Le32(0), Le32(1), Le32(6)), Concat(Le32(2), Le32(1), Le32(41))], [First, Second]);
        using var stream = new MemoryStream(payload);
        var document = Assert.IsType<TrimBimDocument>(TdbFile.Open(stream));

        var placements = document.ReadObjectPlacements().ToList();
        Assert.Equal([0, 1, 2], placements.Select(item => item.ObjectIndex));
        Assert.Equal([Second, (Guid?)First, null], placements.Select(item => item.ObjectGuid));
        Assert.Equal(new ModelVector3D(-7.125, 0, 3.5), placements[1].Origin);
        Assert.Equal(new ModelVector3D(0, 1, 0), placements[1].AxisX);
        Assert.Equal(new ModelVector3D(-1, 0, 0), placements[1].AxisY);
        Assert.Equal([new TrimBimObjectRelation(0, 1, 6), new TrimBimObjectRelation(2, 1, 41)],
            document.ReadObjectRelations().ToArray());
    }

    [Fact]
    public void RejectsAnInvalidGuidIndexOnlyWhenReadingPlacements()
    {
        using var stream = new MemoryStream(TrimBimPayload([Placement(0, 1, 0)], [], [First]));
        var document = Assert.IsType<TrimBimDocument>(TdbFile.Open(stream));
        Assert.Equal(First, Assert.Single(document.ReadObjectGuids()));

        var error = Assert.Throws<InvalidDataException>(() => document.ReadObjectPlacements().ToArray());
        Assert.Equal(48L, error.Data["Offset"]);
    }

    [Fact]
    public void RejectsAnOutOfRangeRelationshipEndpoint()
    {
        var relation = Concat(Le32(0), Le32(1), Le32(2));
        using var stream = new MemoryStream(TrimBimPayload([Placement(0, 0, 2)], [relation], [First]));
        var document = Assert.IsType<TrimBimDocument>(TdbFile.Open(stream));
        var error = Assert.Throws<InvalidDataException>(() => document.ReadObjectRelations().ToArray());
        Assert.Equal(116L, error.Data["Offset"]);
        var hierarchyError = Assert.Throws<InvalidDataException>(() => document.ReadObjectHierarchy());
        Assert.Equal(error.Data["Offset"], hierarchyError.Data["Offset"]);
    }

    [Fact]
    public void RejectsNonFinitePlacementCoordinates()
    {
        using var stream = new MemoryStream(TrimBimPayload([Placement(0, 0, double.PositiveInfinity)], [], [First]));
        var document = Assert.IsType<TrimBimDocument>(TdbFile.Open(stream));

        var error = Assert.Throws<InvalidDataException>(() => document.ReadObjectPlacements().ToArray());
        Assert.Equal(60L, error.Data["Offset"]);
    }

    [Fact]
    public void AcceptsAnObjectWhoseVtableFollowsIt()
    {
        var payload = Concat(TrimBimPayload(First), [6, 0, 8, 0, 4, 0]);
        Le32(-52).CopyTo(payload, 16);
        using var stream = new MemoryStream(payload);
        var document = Assert.IsType<TrimBimDocument>(TdbFile.Open(stream));
        Assert.Equal(First, Assert.Single(document.ReadObjectGuids()));
    }

    [Theory]
    [InlineData(0, int.MaxValue)]
    [InlineData(16, int.MinValue)]
    [InlineData(20, 0)]
    [InlineData(24, 2)]
    [InlineData(36, -1)]
    [InlineData(48, int.MaxValue)]
    public void RejectsInvalidOffsetsAndVectorLengths(int offset, int value)
    {
        var payload = TrimBimPayload(First);
        Le32(value).CopyTo(payload, offset);
        using var stream = new MemoryStream(payload);
        var error = Assert.Throws<InvalidDataException>(() => TdbFile.Open(stream));
        Assert.True(error.Data.Contains("Offset"));
    }

    [Fact]
    public void RejectsAnInputAboveTheReadLimit()
    {
        var payload = TrimBimPayload(First);
        using var stream = new MemoryStream(payload);
        var error = Assert.Throws<InvalidDataException>(
            () => TdbFile.Open(stream, options: new TdbReadOptions { MaxUnpackedLength = payload.Length - 1 }));
        Assert.Contains("MaxUnpackedLength", error.Message);
    }

    private static byte[] TrimBimSpherePayload(byte[][] placements, params byte[][] spheres)
    {
        byte[] placementRows = Concat(placements);
        int placementLength = placementRows.Length;
        return Concat(Le32(16), Ascii("TRB8"), [6, 0, 8, 0, 4, 0, 0, 0],
            Le32(8), Le32(4), Le32(5), Le32(20),
            Le32(20 + placementLength), Le32(20 + placementLength), Le32(20 + placementLength + 16),
            Le32(20 + placementLength + 16),
            Le32(placements.Length), placementRows, Le32(0), Le32(1), First.ToByteArray(), Le32(0),
            Le32(spheres.Length), Concat(spheres));
    }

    private static byte[] Sphere(params double[] fields)
    {
        var row = new byte[fields.Length * sizeof(double)];
        for (int field = 0; field < fields.Length; field++)
            BinaryPrimitives.WriteDoubleLittleEndian(row.AsSpan(field * sizeof(double)), fields[field]);
        return row;
    }

    private static byte[] Placement(int kind, int guidIndex, double x)
    {
        var body = new byte[64];
        Le32(kind).CopyTo(body, 0);
        Le32(guidIndex).CopyTo(body, 4);
        BinaryPrimitives.WriteDoubleLittleEndian(body.AsSpan(16), x);
        BinaryPrimitives.WriteDoubleLittleEndian(body.AsSpan(32), 3.5);
        BinaryPrimitives.WriteSingleLittleEndian(body.AsSpan(44), 1);
        BinaryPrimitives.WriteSingleLittleEndian(body.AsSpan(52), -1);
        return body;
    }

    private static byte[] MeshPayload()
    {
        byte[] data = Concat(
            // Header, root, and shared empty object vectors.
            Le32(20), Ascii("TRB8"), [10, 0, 12, 0, 4, 0, 0, 0, 8, 0, 0, 0],
            Le32(12), Le32(8), Le32(24), Le32(3), Le32(12), Le32(8), Le32(4), Le32(0),
            // The geometry offset vector, followed by the vector containing one mesh table.
            Le32(7), Le32(28), Le32(24), Le32(20), Le32(16), Le32(12), Le32(8), Le32(8),
            Le32(0), Le32(1), Le32(16),
            // The mesh table and one offset in each of its two polygon lists.
            [10, 0, 16, 0, 4, 0, 8, 0, 12, 0, 0, 0], Le32(12), Le32(12), Le32(16), Le32(76),
            Le32(1), Le32(20), Le32(1), Le32(28),
            // Polygon index fields 0 and 1 respectively, then the two index vectors.
            [6, 0, 8, 0, 4, 0, 0, 0], Le32(8), Le32(20),
            [8, 0, 8, 0, 0, 0, 4, 0], Le32(8), Le32(16),
            Le32(3), [0, 0, 2, 0, 1, 0, 0, 0], Le32(3), [0, 0, 1, 0, 3, 0, 0, 0],
            Le32(4), new byte[4 * 12]);
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(212), -2.5f);
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(228), 1.75f);
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(244), 3.25f);
        return data;
    }

    private static byte[] MeshWithIndexedHole(int outerContourIndex)
    {
        byte[] mesh = MeshPayload();
        Le32(2).CopyTo(mesh, 124);
        Le32(16).CopyTo(mesh, 132);
        Le32(mesh.Length - 116).CopyTo(mesh, 116);
        return Concat(mesh,
            // Vector, vtable with a two-byte scalar after the contour offset, and table.
            Le32(1), Le32(12), [8, 0, 10, 0, 8, 0, 4, 0],
            Le32(8), Le32(8), Le32(outerContourIndex),
            Le32(3), [0, 0, 1, 0, 3, 0, 0, 0]);
    }

    private static byte[] MeshInstancePayload()
    {
        byte[] objectPlacements = Concat(Le32(2), Placement(1, 0, 40), Placement(1, 0, 80));
        byte[] transforms = Concat(Le32(2), new byte[2 * 48]);
        BinaryPrimitives.WriteSingleLittleEndian(transforms.AsSpan(28), 1);
        BinaryPrimitives.WriteSingleLittleEndian(transforms.AsSpan(44), 1);
        BinaryPrimitives.WriteDoubleLittleEndian(transforms.AsSpan(52), 7.25);
        BinaryPrimitives.WriteDoubleLittleEndian(transforms.AsSpan(60), -2);
        BinaryPrimitives.WriteDoubleLittleEndian(transforms.AsSpan(68), 3);
        BinaryPrimitives.WriteSingleLittleEndian(transforms.AsSpan(80), 1);
        BinaryPrimitives.WriteSingleLittleEndian(transforms.AsSpan(88), -1);
        byte[] descriptors = Concat(Le32(2), Le32(5), Le32(99), new byte[24], Le32(1), Le32(0), new byte[24]);
        byte[] instances = Concat(Le32(3),
            Le32(1), Le32(1), Le32(1), Le32(0), Le32(0),
            Le32(0), Le32(0), Le32(0), Le32(0), Le32(0),
            Le32(0), Le32(0), Le32(1), Le32(0), Le32(0));

        byte[] mesh = MeshPayload();
        int placementOffset = mesh.Length;
        int transformOffset = placementOffset + objectPlacements.Length;
        int descriptorOffset = transformOffset + transforms.Length;
        int instanceOffset = descriptorOffset + descriptors.Length;
        Le32(placementOffset - 36).CopyTo(mesh, 36);
        Le32(transformOffset - 56).CopyTo(mesh, 56);
        Le32(descriptorOffset - 68).CopyTo(mesh, 68);
        Le32(instanceOffset - 72).CopyTo(mesh, 72);
        return Concat(mesh, objectPlacements, transforms, descriptors, instances);
    }

    private static byte[] ColoredMeshInstancePayload()
    {
        byte[] payload = MeshInstancePayload();
        byte[] appearances = Concat(Le32(2),
            [0, 255, 0, 255], new byte[16],
            [28, 94, 201, 64], new byte[16]);
        Le32(payload.Length - 60).CopyTo(payload, 60);
        Le32(1).CopyTo(payload, 564);
        return Concat(payload, appearances);
    }
}
