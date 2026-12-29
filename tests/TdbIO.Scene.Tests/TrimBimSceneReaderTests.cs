using IOScene;
using TdbIO.Tests;
using Xunit;

namespace TdbIO.Scene.Tests;

public sealed class TrimBimSceneReaderTests
{
    [Fact]
    public void ShowsSavedImportMetadataAndNamesTheSceneProducer()
    {
        using var stream = new MemoryStream(Synthetic.TrimBimImportPayload());
        var source = Assert.IsType<TrimBimDocument>(TdbFile.Open(stream));
        var result = TrimBimSceneReader.Read(source, "import.trb");
        Assert.Empty(result.Diagnostics);
        var root = Assert.Single(result.Document.Elements);
        Assert.StartsWith("TdbIO.Scene ", Assert.Single(result.Document.Models).Producer);
        var set = Assert.Single(result.Document.PropertySets);
        Assert.Equal(set.Id, Assert.Single(root.PropertySetIds));
        Assert.Equal("Import metadata", set.Name);
        Assert.Equal(4, set.Properties.Select(property => property.Key).Distinct().Count());
        var names = set.Properties.Where(property => property.Name == "PluginName").ToArray();
        Assert.Equal(new[] { SceneValue.FromText("Probe.dll"), SceneValue.FromText("") }, names.Select(p => p.Value));
    }

    [Fact]
    public void KeepsExactImportAttributeIdentityAcrossSceneJson()
    {
        using var stream = new MemoryStream(Synthetic.TrimBimImportPayload(identityNames: true));
        var source = Assert.IsType<TrimBimDocument>(TdbFile.Open(stream));
        var result = TrimBimSceneReader.Read(source, "import.trb");
        Assert.Empty(result.Diagnostics);
        string[] expected =
        [
            "trimbim:import:Plugin%20Name",
            "trimbim:import:Plugin%20Name%3A2",
            "trimbim:import:Plugin%2520Name",
            "trimbim:import:Plugin%20Name:2",
        ];
        foreach (var scene in new[] { result.Document, SceneJson.Read(SceneJson.Write(result.Document)) })
        {
            var set = Assert.Single(scene.PropertySets);
            Assert.Equal("trimbim:import", set.Key);
            Assert.Equal(set.Id, Assert.Single(Assert.Single(scene.Elements).PropertySetIds));
            Assert.Equal(expected, set.Properties.Select(property => property.Key));
            Assert.Equal(new[] { "Probe.dll", "2.7 样\t", "2026.9", "" },
                set.Properties.Select(property => property.Value.Text));
        }
    }

    [Fact]
    public void KeepsSavedSetAndPropertyIdentityAcrossSceneJson()
    {
        using var stream = new MemoryStream(Synthetic.TrimBimLabelPayload(withProperties: true, identityNames: true));
        var source = Assert.IsType<TrimBimDocument>(TdbFile.Open(stream));
        var result = TrimBimSceneReader.Read(source, "properties.trb");
        Assert.Empty(result.Diagnostics);
        const string key = "trimbim:property-set:Room%20%E6%A0%B7%2F01";
        string[] expected = [key + ":Zone%3A2", key + ":Zone", key + ":Zone:2", key + ":zone", key + ":Zone%253A2"];
        foreach (var scene in new[] { result.Document, SceneJson.Read(SceneJson.Write(result.Document)) })
        {
            var sets = scene.PropertySets.Where(set => set.Key == key).ToArray();
            Assert.Equal(2, sets.Length);
            Assert.Equal(expected, sets[0].Properties.Select(property => property.Key));
            Assert.Equal(new[]
            {
                SceneValue.FromText("Тест 样"), SceneValue.FromInteger(-17, "-17"), SceneValue.FromBoolean(true, "True"),
                SceneValue.FromNumber(-0.25, null, "-0.25"), SceneValue.FromText("1234.5"),
            }, sets[0].Properties.Select(property => property.Value));
            Assert.Equal(key + ":Zone%3A2", Assert.Single(sets[1].Properties).Key);
            Assert.All(scene.Elements.Skip(1), element => Assert.Contains(sets[0].Id, element.PropertySetIds));
            Assert.Single(scene.Elements, element => element.PropertySetIds.Contains(sets[1].Id));
        }
    }

    [Fact]
    public void WarnsWhenOptionalImportMetadataIsMalformed()
    {
        using var stream = new MemoryStream(Synthetic.TrimBimImportPayload(malformedName: true));
        var source = Assert.IsType<TrimBimDocument>(TdbFile.Open(stream));
        var result = TrimBimSceneReader.Read(source, "import.trb");
        var warning = Assert.Single(result.Diagnostics);
        Assert.Equal(SceneSeverity.Warning, warning.Severity);
        Assert.Equal("trimbim-import-metadata", warning.Code);
        Assert.Single(result.Document.Models);
        Assert.Empty(result.Document.PropertySets);
    }

    [Fact]
    public void UsesSpatialStoreysAndKeepsSeparateAssemblyParents()
    {
        using var stream = new MemoryStream(Synthetic.TrimBimStoreyPayload());
        var source = Assert.IsType<TrimBimDocument>(TdbFile.Open(stream));
        var result = TrimBimSceneReader.Read(source, "storeys.trb", metresPerUnit: 0.5);
        Assert.Empty(result.Diagnostics);
        var scene = result.Document;
        Assert.Collection(scene.Levels,
            level => Assert.Equal(5, level.Elevation),
            level => Assert.Null(level.Elevation),
            level => Assert.Equal(0, level.Elevation));
        Assert.Equal(scene.Levels.Select(level => level.Id), scene.Elements.Where(e => e.Kind == SceneNodeKind.Level)
            .Select(e => Assert.IsType<int>(e.LevelId)));
        var assembly = Assert.Single(scene.Elements, e => e.Category == "IFCELEMENTASSEMBLY");
        var walls = scene.Elements.Where(e => e.Category == "IFCWALL").ToArray();
        Assert.All(walls, wall => Assert.Equal(assembly.Id, wall.ParentId));
        Assert.Equal(scene.Levels[0].Id, walls[0].LevelId);
        Assert.Equal(scene.Levels[1].Id, walls[1].LevelId);
    }

    [Fact]
    public void ExposesCoordinateReferencesOnTheModelRootInSi()
    {
        using var stream = new MemoryStream(Synthetic.TrimBimCoordinatePayload());
        var source = Assert.IsType<TrimBimDocument>(TdbFile.Open(stream));
        var result = TrimBimSceneReader.Read(source, "map.trb");
        Assert.Empty(result.Diagnostics);
        var root = Assert.Single(result.Document.Elements);
        var set = Assert.Single(result.Document.PropertySets, properties => properties.Id == Assert.Single(root.PropertySetIds));
        var easting = Assert.Single(set.Properties, property => property.Name == "Eastings");
        Assert.Equal(SceneValue.FromNumber(125.5 * 0.3048, SceneUnits.Metre, "125.5 foot"), easting.Value);
        Assert.Contains(set.Properties, p => p.Name == "World origin Z" &&
            p.Value.Equals(SceneValue.FromNumber(3.625, SceneUnits.Metre, "3.625 m")));
        Assert.Contains(set.Properties, p => p.Name == "CRS" && p.Value.Equals(SceneValue.FromText("LOCAL")));
    }

    [Fact]
    public void KeepsAssemblyHierarchyAndBothMembershipsOfAGroupedPart()
    {
        using var stream = new MemoryStream(Synthetic.TrimBimScenePayload(withGroups: true));
        var source = Assert.IsType<TrimBimDocument>(TdbFile.Open(stream));
        var result = TrimBimSceneReader.Read(source, "groups.trb");
        Assert.Empty(result.Diagnostics);
        var scene = result.Document;
        var assembly = Assert.Single(scene.Elements, e => e.IfcGuid == "0000000000000000000001");
        var part = Assert.Single(scene.Elements, e => e.IfcGuid == "0000000000000000000002");
        var groups = scene.Elements.Where(e => e.Kind == SceneNodeKind.Group).ToArray();
        Assert.Equal(2, groups.Length);
        Assert.Equal(assembly.Id, part.ParentId);
        Assert.Equal(2, part.PropertySetIds.Count);
        for (int i = 0; i < groups.Length; i++)
        {
            var set = Assert.Single(scene.PropertySets, set => set.Id == part.PropertySetIds[i]);
            var guid = Assert.Single(set.Properties, prop => prop.Name == "IFC GlobalId");
            Assert.Equal(SceneValue.FromText(groups[i].IfcGuid!), guid.Value);
        }
        Assert.Contains(part.PropertySetIds[0], groups[1].PropertySetIds);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void WritesMeasurementsInSiWhenTheProjectUnitIsUnambiguous(int competingOwner)
    {
        using var stream = new MemoryStream(Synthetic.TrimBimLabelPayload(competingUnitsOwner: competingOwner));
        var source = Assert.IsType<TrimBimDocument>(TdbFile.Open(stream));
        var result = TrimBimSceneReader.Read(source, "units.trb");
        Assert.Empty(result.Diagnostics);
        var length = Assert.Single(result.Document.PropertySets
            .SelectMany(set => set.Properties), property => property.Name == "Length");
        var expected = competingOwner == 0
            ? SceneValue.FromNumber(1.2345, SceneUnits.Metre, "1.2345 m")
            : SceneValue.FromText("1234.5");
        Assert.Equal(expected, length.Value);
    }

    [Fact]
    public void KeepsSharedSetsAndConvertsOnlyKnownValuesToSceneProperties()
    {
        using var stream = new MemoryStream(Synthetic.TrimBimLabelPayload(withProperties: true));
        var source = Assert.IsType<TrimBimDocument>(TdbFile.Open(stream));
        var result = TrimBimSceneReader.Read(source, "properties.trb");
        Assert.Empty(result.Diagnostics);
        var sets = result.Document.PropertySets.Where(s => s.Name == "Sample properties").ToArray();
        Assert.Equal(2, sets.Length);
        Assert.All(result.Document.Elements.Skip(1), e => Assert.Contains(sets[0].Id, e.PropertySetIds));
        Assert.Single(result.Document.Elements, e => e.PropertySetIds.Contains(sets[1].Id));
        Assert.Equal(new[]
        {
            SceneValue.FromText("Тест 样"), SceneValue.FromInteger(-17, "-17"), SceneValue.FromBoolean(true, "True"),
            SceneValue.FromNumber(-0.25, null, "-0.25"), SceneValue.FromText("1234.5"),
        }, sets[0].Properties.Select(p => p.Value).ToArray());
        Assert.Equal(SceneValue.FromText(string.Empty), Assert.Single(sets[1].Properties).Value);
    }

    [Fact]
    public void UsesStoredNamesAndClassesAndKeepsIfcGlobalIds()
    {
        using var stream = new MemoryStream(Synthetic.TrimBimLabelPayload());
        var source = Assert.IsType<TrimBimDocument>(TdbFile.Open(stream));
        var result = TrimBimSceneReader.Read(source, "labels.trb");
        Assert.Empty(result.Diagnostics);
        var wall = result.Document.Elements.Single(e => e.IfcGuid == "0000000000000000000001");
        var beam = result.Document.Elements.Single(e => e.IfcGuid == "0000000000000000000002");
        Assert.Equal("Узел 样板", wall.Name);
        Assert.Equal("IFCWALL", wall.Category);
        Assert.Equal(wall.IfcGuid, wall.SourceId);
        Assert.Equal(beam.IfcGuid, beam.Name);
        Assert.Equal("IFCBEAM", beam.Category);
        Assert.Empty(beam.PropertySetIds);
        var description = Assert.Single(result.Document.PropertySets, s => s.Id == Assert.Single(wall.PropertySetIds));
        Assert.Equal("trimbim:object", description.Key);
        Assert.Equal("trimbim:object:description", Assert.Single(description.Properties).Key);
        Assert.Equal(SceneValue.FromText("Exterior wall"), Assert.Single(description.Properties).Value);
    }

    [Fact]
    public void KeepsUvAndNormalsAndBindsTheEmbeddedImage()
    {
        using var stream = new MemoryStream(Synthetic.TrimBimSurfacePayload());
        var document = Assert.IsType<TrimBimDocument>(TdbFile.Open(stream));
        var result = TrimBimSceneReader.Read(document, "surfaces.trb");
        Assert.Empty(result.Diagnostics);
        var scene = result.Document;
        var texture = Assert.Single(scene.Textures);
        Assert.Equal("image/png", texture.MimeType);
        Assert.Equal(Assert.Single(document.ReadTextures()).ImageBytes.ToArray(), texture.Data);
        var material = Assert.Single(scene.Materials);
        Assert.Equal(texture.Id, material.TextureId);
        var textured = Assert.Single(scene.Instances, instance => instance.MaterialId == material.Id);
        var uvMesh = scene.Geometries.Single(geometry => geometry.Id == textured.GeometryId);
        Assert.Equal(new Vector2d(0.25, 0.75), uvMesh.UVs![0]);
        var normalMesh = Assert.Single(scene.Geometries, geometry => geometry.Normals != null);
        Assert.Equal(new Vector3d(0, 0, -1), normalMesh.Normals![0]);
        Assert.Equal(new[] { 0, 2, 1 }, normalMesh.Indices);
    }

    [Fact]
    public void PlacesStraightLinesSampledArcsAndPointsInTheScene()
    {
        using var stream = new MemoryStream(Synthetic.TrimBimCurvePayload());
        var source = Assert.IsType<TrimBimDocument>(TdbFile.Open(stream));
        var result = TrimBimSceneReader.Read(source, "curves.trb");
        Assert.Empty(result.Diagnostics);
        var scene = result.Document;
        var lines = Assert.Single(scene.Geometries, g => g.Topology == SceneTopology.Lines);
        var points = Assert.Single(scene.Geometries, g => g.Topology == SceneTopology.Points);
        Assert.Equal(new Vector3d(4, 5, 6), Assert.Single(points.Vertices));
        Assert.Equal(new Vector3d(0, 0, 0), lines.Vertices[0]);
        Assert.Equal(new Vector3d(1, 2, 3), lines.Vertices[1]);
        Assert.Equal(new Vector3d(7, 0, 0), lines.Vertices[2]);
        Assert.InRange(Vector3d.Distance(new Vector3d(5, 2, 0), lines.Vertices[^1]), 0, 1e-6);
        Assert.Equal(2, scene.Instances.Count);
        Assert.All(scene.Instances, instance =>
        {
            Assert.Equal(new Vector3d(8, 0, 0), instance.Transform?.Translation);
            Assert.Equal(new RgbaColor(9, 50, 200, 180), instance.Color);
        });
    }

    [Theory]
    [InlineData(2, MathF.PI / 2, 1d)]
    [InlineData(25, -MathF.PI / 2, 1d)]
    [InlineData(25, MathF.Tau, 1d)]
    [InlineData(25000, MathF.Tau, 0.001)]
    public void KeepsReferenceArcChordErrorBelowHalfAMillimetre(float radius, float sweep, double metresPerUnit)
    {
        using var stream = new MemoryStream(Synthetic.TrimBimCurvePayload(radius: radius, sweep: sweep));
        var source = Assert.IsType<TrimBimDocument>(TdbFile.Open(stream));
        var scene = TrimBimSceneReader.Read(source, "arc.trb", metresPerUnit).Document;
        var lines = Assert.Single(scene.Geometries, g => g.Topology == SceneTopology.Lines);
        var center = new Vector3d(5 * metresPerUnit, 0, 0);
        double radiusMetres = radius * metresPerUnit;
        Vector3d start = center + new Vector3d(radiusMetres, 0, 0);
        Assert.Equal(start, lines.Vertices[2]);
        int count = (lines.Vertices.Count - 2) / 2;
        Assert.InRange(count, 1, 720);
        for (int i = 2; i < lines.Vertices.Count; i += 2)
        {
            if (i > 2) Assert.Equal(lines.Vertices[i - 1], lines.Vertices[i]);
            Vector3d a = lines.Vertices[i], b = lines.Vertices[i + 1];
            Assert.InRange(Math.Abs(Vector3d.Distance(center, a) - radiusMetres), 0, 1e-10);
            Assert.InRange(Math.Abs(Vector3d.Distance(center, b) - radiusMetres), 0, 1e-10);
            double chordError = radiusMetres - Vector3d.Distance(center, (a + b) * 0.5);
            Assert.InRange(chordError, 0, 0.0005);
        }
        if (Math.Abs(sweep) == MathF.Tau)
            Assert.Equal(start, lines.Vertices[^1]);
        else
        {
            var expected = center + new Vector3d(radiusMetres * Math.Cos(sweep), radiusMetres * Math.Sin(sweep), 0);
            Assert.InRange(Vector3d.Distance(expected, lines.Vertices[^1]), 0, 1e-10);
        }
    }

    [Fact]
    public void BoundsPlacedArcDeviationUnderCacheInstanceShear()
    {
        const double radius = 2;
        using var stream = new MemoryStream(Synthetic.TrimBimCurvePayload(instanceShear: 1));
        var source = Assert.IsType<TrimBimDocument>(TdbFile.Open(stream));
        var scene = TrimBimSceneReader.Read(source, "shear.trb").Document;
        var lines = Assert.Single(scene.Geometries, g => g.Topology == SceneTopology.Lines);
        var instance = Assert.Single(scene.Instances, i => i.GeometryId == lines.Id);
        var transform = instance.Transform ?? Transform3d.Identity;
        var center = new Vector3d(5, 0, 0);
        int segments = (lines.Vertices.Count - 2) / 2;
        Assert.InRange(segments, 46, 720);
        for (int i = 0; i < segments; i++)
        {
            double angle = MathF.PI / 2 * (i + 0.5) / segments;
            Vector3d analytic = center + new Vector3d(radius * Math.Cos(angle), radius * Math.Sin(angle), 0);
            Vector3d a = transform.Apply(lines.Vertices[2 + 2 * i]);
            Vector3d b = transform.Apply(lines.Vertices[3 + 2 * i]);
            Assert.InRange(Vector3d.Distance(transform.Apply(analytic), (a + b) * 0.5), 0, 0.0005);
        }
    }

    [Fact]
    public void BoundsPlacedArcDeviationUnderPlanarInstanceScale()
    {
        const double radius = 0.002;
        const int arcCount = 100;
        using var stream = new MemoryStream(Synthetic.TrimBimCurvePayload(radius: (float)radius,
            instanceScale: 1000, secondInstanceScale: 1, arcCount: arcCount));
        var source = Assert.IsType<TrimBimDocument>(TdbFile.Open(stream));
        var scene = TrimBimSceneReader.Read(source, "planar-scale.trb").Document;
        var lines = Assert.Single(scene.Geometries, g => g.Topology == SceneTopology.Lines);
        Assert.Equal(2 + arcCount * 2 * 36, lines.Vertices.Count);
        var instances = scene.Instances.Where(i => i.GeometryId == lines.Id).ToArray();
        Assert.Equal(2, instances.Length);
        foreach (var instance in instances)
        {
            var transform = instance.Transform ?? Transform3d.Identity;
            var center = new Vector3d(5, 0, 0);
            Vector3d placedCenter = transform.Apply(center);
            double placedRadius = Vector3d.Distance(placedCenter, transform.Apply(center + new Vector3d(radius, 0, 0)));
            for (int arc = 0; arc < arcCount; arc++)
            {
                int start = 2 + arc * 2 * 36;
                for (int i = 0; i < 36; i++)
                {
                    double angle = MathF.PI / 2 * (i + 0.5) / 36;
                    Vector3d analytic = center + new Vector3d(radius * Math.Cos(angle), radius * Math.Sin(angle), 0);
                    Vector3d a = transform.Apply(lines.Vertices[start + 2 * i]);
                    Vector3d b = transform.Apply(lines.Vertices[start + 2 * i + 1]);
                    Assert.InRange(Vector3d.Distance(transform.Apply(analytic), (a + b) * 0.5), 0, 0.0005);
                    Assert.InRange(Math.Abs(Vector3d.Distance(placedCenter, a) - placedRadius), 0, 1e-6);
                }
            }
        }
    }

    [Theory]
    [InlineData(0f, 0)]
    [InlineData(MathF.PI / 2, 72)]
    public void BoundsEachArcInAMixedPlaneCurveSetIndependently(float extraSweep, int extraVertices)
    {
        const double radius = 0.002;
        using var stream = new MemoryStream(Synthetic.TrimBimCurvePayload(radius: (float)radius,
            instanceScale: 1000,
            extraArcs: [Synthetic.TrimBimArc(0.000002f, extraSweep, normalY: -1, normalZ: 0)]));
        var source = Assert.IsType<TrimBimDocument>(TdbFile.Open(stream));
        var scene = TrimBimSceneReader.Read(source, "mixed-planes.trb").Document;
        var lines = Assert.Single(scene.Geometries, g => g.Topology == SceneTopology.Lines);
        Assert.Equal(2 + 2 * 36 + extraVertices, lines.Vertices.Count);
    }

    [Fact]
    public void RetainsBoundedSamplingForVeryLargeReferenceArcs()
    {
        using var stream = new MemoryStream(Synthetic.TrimBimCurvePayload(radius: 1000, sweep: MathF.Tau));
        var source = Assert.IsType<TrimBimDocument>(TdbFile.Open(stream));
        var scene = TrimBimSceneReader.Read(source, "arc.trb").Document;
        var lines = Assert.Single(scene.Geometries, g => g.Topology == SceneTopology.Lines);
        Assert.Equal(2 + 2 * 720, lines.Vertices.Count);
        Assert.Equal(lines.Vertices[2], lines.Vertices[^1]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PreservesDistinctGeometryLayersOnObjectsSharingMesh(bool generateGeometry)
    {
        using var stream = new MemoryStream(Synthetic.TrimBimScenePayload(
            layers: ["Structure", "Слой 样板", "Unused"], secondLayer: 1, repeatFirstOnSecondLayer: true));
        var source = Assert.IsType<TrimBimDocument>(TdbFile.Open(stream));
        var result = TrimBimSceneReader.ReadReference(source, "layers.trb", generateGeometry);
        Assert.Empty(result.Diagnostics);
        var scene = result.Document;
        var sets = scene.PropertySets.Where(set => set.Name == "Geometry layer").ToArray();
        Assert.Equal(2, sets.Length);
        Assert.Equal(new[] { "trimbim:geometry-layer:Structure", "trimbim:geometry-layer:%D0%A1%D0%BB%D0%BE%D0%B9%20%E6%A0%B7%E6%9D%BF" },
            sets.Select(set => set.Key));
        Assert.Equal(new[] { "trimbim:geometry-layer:Structure:name", "trimbim:geometry-layer:%D0%A1%D0%BB%D0%BE%D0%B9%20%E6%A0%B7%E6%9D%BF:name" },
            sets.Select(set => Assert.Single(set.Properties).Key));
        var structure = Assert.Single(sets, set => Assert.Single(set.Properties).Value == SceneValue.FromText("Structure"));
        var second = Assert.Single(sets, set => Assert.Single(set.Properties).Value == SceneValue.FromText("Слой 样板"));
        Assert.Equal(new[] { structure.Id, second.Id }, scene.Elements[1].PropertySetIds);
        Assert.Equal(new[] { second.Id }, scene.Elements[2].PropertySetIds);
        Assert.Equal(generateGeometry ? 1 : 0, scene.Geometries.Count);
        Assert.Equal(generateGeometry ? 4 : 0, scene.Instances.Count);
    }

    [Fact]
    public void WarnsAndKeepsMetadataWhenGeometryLayerInstancesAreCorrupted()
    {
        using var stream = new MemoryStream(Synthetic.TrimBimScenePayload(
            layers: ["Structure"], corruptFirstInstance: true));
        var source = Assert.IsType<TrimBimDocument>(TdbFile.Open(stream));
        var result = TrimBimSceneReader.ReadReference(source, "layers.trb", generateGeometry: false);
        var warning = Assert.Single(result.Diagnostics);
        Assert.Equal(SceneSeverity.Warning, warning.Severity);
        Assert.Equal("trimbim-geometry-layers", warning.Code);
        Assert.Equal(3, result.Document.Elements.Count);
        Assert.Empty(result.Document.PropertySets);
        Assert.Empty(result.Document.Geometries);
        Assert.Empty(result.Document.Instances);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PreservesOneLayerForACurveSetWithLinesAndPoints(bool generateGeometry)
    {
        using var stream = new MemoryStream(Synthetic.TrimBimCurvePayload(layers: ["Outline"]));
        var source = Assert.IsType<TrimBimDocument>(TdbFile.Open(stream));
        var result = TrimBimSceneReader.ReadReference(source, "curves.trb", generateGeometry);
        Assert.Empty(result.Diagnostics);
        var set = Assert.Single(result.Document.PropertySets);
        Assert.Equal("Geometry layer", set.Name);
        Assert.Equal("trimbim:geometry-layer:Outline", set.Key);
        Assert.Equal("trimbim:geometry-layer:Outline:name", Assert.Single(set.Properties).Key);
        Assert.Equal(SceneValue.FromText("Outline"), Assert.Single(set.Properties).Value);
        Assert.Equal(set.Id, Assert.Single(result.Document.Elements[1].PropertySetIds));
        Assert.Equal(generateGeometry ? 2 : 0, result.Document.Instances.Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RetainsTheHoleAndSharesTheMeshBetweenColoredInstances(bool extraBoundaryPoints)
    {
        using var stream = new MemoryStream(Synthetic.TrimBimScenePayload(extraBoundaryPoints: extraBoundaryPoints));
        var source = Assert.IsType<TrimBimDocument>(TdbFile.Open(stream));
        var result = TrimBimSceneReader.Read(source, "test.trb");
        var scene = result.Document;
        Assert.Empty(result.Diagnostics);
        var mesh = Assert.Single(scene.Geometries);
        Assert.Equal(24, mesh.Indices.Count);
        double area = 0;
        foreach (int[] tri in mesh.Indices.Chunk(3))
        {
            Vector3d a = mesh.Vertices[tri[0]], b = mesh.Vertices[tri[1]], c = mesh.Vertices[tri[2]];
            double twiceArea = Vector3d.Cross(b - a, c - a).Z;
            Assert.True(twiceArea > 0);
            area += twiceArea / 2;
            Vector3d center = (a + b + c) / 3;
            Assert.False(center.X > 2 && center.X < 4 && center.Y > 1 && center.Y < 3);
        }
        Assert.Equal(76, area, 10);
        var first = scene.Elements.Single(e => e.IfcGuid == "0000000000000000000001");
        var second = scene.Elements.Single(e => e.IfcGuid == "0000000000000000000002");
        Assert.Equal(first.Id, second.ParentId);
        Assert.Equal(second.IfcGuid, second.SourceId);
        Assert.Collection(scene.Instances,
            instance =>
            {
                Assert.Equal(mesh.Id, instance.GeometryId);
                Assert.Equal(first.Id, instance.ElementId);
                Assert.Equal(new RgbaColor(255, 0, 0, 255), instance.Color);
            },
            instance =>
            {
                Assert.Equal(mesh.Id, instance.GeometryId);
                Assert.Equal(second.Id, instance.ElementId);
                Assert.Equal(new RgbaColor(0, 0, 255, 64), instance.Color);
                var transform = instance.Transform.GetValueOrDefault();
                Assert.Equal(new Vector3d(-4, 23, 0), transform.Apply(Vector3d.Zero));
                Assert.Equal(new Vector3d(-5, 23, 0), transform.Apply(Vector3d.UnitX));
            });
    }

    [Fact]
    public void ScalesCoordinatesAndReportsCyclicParentRecords()
    {
        using var stream = new MemoryStream(Synthetic.TrimBimScenePayload(reverseRelation: true));
        var source = Assert.IsType<TrimBimDocument>(TdbFile.Open(stream));
        var result = TrimBimSceneReader.Read(source, "test.trb", metresPerUnit: 0.5);
        Assert.Equal("trimbim-parent", Assert.Single(result.Diagnostics).Code);
        Assert.Equal(new Vector3d(5, 4, 0), Assert.Single(result.Document.Geometries).Vertices[2]);
        Assert.Equal(new Vector3d(-2, 11.5, 0), result.Document.Instances[1].Transform?.Translation);
    }
}
