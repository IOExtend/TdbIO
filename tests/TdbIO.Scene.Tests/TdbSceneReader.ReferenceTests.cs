using IOScene;
using TdbIO.Tests;
using Xunit;

namespace TdbIO.Scene.Tests;

public sealed class TdbSceneReferenceTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("tdbio-references-").FullName;

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Fact]
    public void IncludesTwoPlacementsOfTheCurrentRevisionWithOneSharedMesh()
    {
        string path = CreateInput();
        var host = TdbSceneReader.Read(path);
        Assert.Single(host.Document.Models);
        Assert.Empty(host.Document.Instances);

        var result = TdbSceneReader.Read(path, new() { IncludeReferenceModels = true });
        Assert.Empty(result.Diagnostics);
        var scene = result.Document;
        Assert.Equal(3, scene.Models.Count);
        Assert.Single(scene.Geometries);
        foreach (var model in scene.Models.Skip(1))
            Assert.Equal("ifc", model.SourceFormat);
        var first = scene.Models.Single(m => m.Key.EndsWith(Synthetic.FirstReferenceGuid.ToString("D"), StringComparison.Ordinal));
        var second = scene.Models.Single(m => m.Key.EndsWith(Synthetic.SecondReferenceGuid.ToString("D"), StringComparison.Ordinal));
        var firstObject = scene.Elements.Single(e => e.ModelId == first.Id && e.IfcGuid == "0000000000000000000001");
        var secondObject = scene.Elements.Single(e => e.ModelId == second.Id && e.IfcGuid == firstObject.IfcGuid);
        var a = Assert.Single(scene.Instances, i => i.ElementId == firstObject.Id);
        var b = Assert.Single(scene.Instances, i => i.ElementId == secondObject.Id);
        Assert.Equal(a.GeometryId, b.GeometryId);
        Assert.Equal(new Vector3d(1, 104, 0), a.Transform?.Apply(Vector3d.UnitX));
        Assert.Equal(new Vector3d(21.5, 5, 0), b.Transform?.Apply(Vector3d.UnitX));
        Assert.Equal(0, result.PartCount);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void SamplesSharedReferenceArcsForTheLargestPlacedScale(bool legacy, bool largerFirst)
    {
        double radius = legacy ? 2.34567890123 : 2;
        var center = legacy ? Vector3d.Zero : new Vector3d(5, 0, 0);
        string path = CreateInput(writeCurrent: !legacy, currentCache: Synthetic.TrimBimCurvePayload(),
            host: Synthetic.ReferenceScenePayload(firstScale: largerFirst ? 2 : 1, secondScale: largerFirst ? 1 : 2));
        if (legacy)
        {
            string cache = CreateLegacyCache(Synthetic.LegacyReferenceObjectRecord(25, null, 18));
            File.WriteAllBytes(Path.Combine(cache, "definitions.tsfodat"), Synthetic.Gzip(Synthetic.LegacyReferenceCurvesRecord(18)));
            File.WriteAllBytes(Path.Combine(cache, "instances.tsfodat"), Synthetic.Gzip(Synthetic.LegacyReferenceInstanceRecord(18, 5, 3, 25)));
        }

        var all = TdbSceneReader.Read(path, new() { IncludeReferenceModels = true }).Document;
        var lines = Assert.Single(all.Geometries, geometry => geometry.Topology == SceneTopology.Lines);
        var placed = all.Instances.Where(instance => instance.GeometryId == lines.Id).ToArray();
        Assert.Equal(2, placed.Length);
        Assert.Equal(2, all.Geometries.Count);
        int segments = (lines.Vertices.Count - 2) / 2;
        Assert.Equal(legacy ? 54 : 50, segments);
        foreach (var instance in placed)
        {
            var transform = instance.Transform ?? Transform3d.Identity;
            Vector3d placedCenter = transform.Apply(center);
            double placedRadius = Vector3d.Distance(placedCenter, transform.Apply(center + new Vector3d(radius, 0, 0)));
            for (int i = 2; i < lines.Vertices.Count; i += 2)
            {
                Vector3d a = transform.Apply(lines.Vertices[i]);
                Vector3d b = transform.Apply(lines.Vertices[i + 1]);
                Assert.InRange(Math.Abs(Vector3d.Distance(placedCenter, a) - placedRadius), 0, 1e-10);
                Assert.InRange(placedRadius - Vector3d.Distance(placedCenter, (a + b) * 0.5), 0, 0.0005);
            }
        }

        Guid small = largerFirst ? Synthetic.SecondReferenceGuid : Synthetic.FirstReferenceGuid;
        var visible = TdbSceneReader.Read(path, new()
        {
            IncludeReferenceModels = true,
            VisibleReferenceModelGuids = new HashSet<Guid> { small },
        }).Document;
        var smallLines = Assert.Single(visible.Geometries, geometry => geometry.Topology == SceneTopology.Lines);
        Assert.Equal(legacy ? 39 : 36, (smallLines.Vertices.Count - 2) / 2);
        var smallInstance = Assert.Single(visible.Instances, instance => instance.GeometryId == smallLines.Id);
        Assert.Equal(Assert.Single(placed, instance => instance.Transform ==
            smallInstance.Transform).Transform, smallInstance.Transform);
        Assert.Equal(lines.Vertices[2], smallLines.Vertices[2]);
        Assert.InRange(Vector3d.Distance(lines.Vertices[^1], smallLines.Vertices[^1]), 0, 1e-12);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(1_000_000)]
    public void IgnoresLegacyArcPlacementStretchPerpendicularToTheArcPlane(double zScale)
    {
        string path = CreateInput(writeCurrent: false,
            host: Synthetic.ReferenceScenePayload(firstScale: 1, secondScale: 1));
        string cache = CreateLegacyCache(Synthetic.LegacyReferenceObjectRecord(25, null, 18));
        File.WriteAllBytes(Path.Combine(cache, "definitions.tsfodat"), Synthetic.Gzip(Synthetic.LegacyReferenceCurvesRecord(18)));
        File.WriteAllBytes(Path.Combine(cache, "instances.tsfodat"),
            Synthetic.Gzip(Synthetic.LegacyReferenceInstanceRecord(18, 5, 3, 25, zScale: zScale)));

        var result = TdbSceneReader.Read(path, new() { IncludeReferenceModels = true });
        var lines = Assert.Single(result.Document.Geometries, geometry => geometry.Topology == SceneTopology.Lines);
        Assert.Equal(2 + 2 * 39, lines.Vertices.Count);
    }

    // The host's derived Z axis is as long as X times Y, and a planar arc never moves along it.
    [Theory]
    [InlineData(false, 0.002, 1000, 36)]
    [InlineData(false, 2, 10, 112)]
    [InlineData(true, 2.34567890123, 10, 121)]
    public void IgnoresHostStretchPerpendicularToTheArcPlane(bool legacy, double radius, double axisLength, int expected)
    {
        var center = legacy ? Vector3d.Zero : new Vector3d(5, 0, 0);
        string path = CreateInput(writeCurrent: !legacy, currentCache: Synthetic.TrimBimCurvePayload(radius: (float)radius),
            host: Synthetic.ReferenceScenePayload(firstScale: 1, secondScale: 1, axisLength: axisLength));
        if (legacy)
        {
            string cache = CreateLegacyCache(Synthetic.LegacyReferenceObjectRecord(25, null, 18));
            File.WriteAllBytes(Path.Combine(cache, "definitions.tsfodat"), Synthetic.Gzip(Synthetic.LegacyReferenceCurvesRecord(18)));
            File.WriteAllBytes(Path.Combine(cache, "instances.tsfodat"), Synthetic.Gzip(Synthetic.LegacyReferenceInstanceRecord(18, 5, 3, 25)));
        }

        var scene = TdbSceneReader.Read(path, new() { IncludeReferenceModels = true }).Document;
        var lines = Assert.Single(scene.Geometries, geometry => geometry.Topology == SceneTopology.Lines);
        Assert.Equal(expected, (lines.Vertices.Count - 2) / 2);
        var placed = scene.Instances.Where(instance => instance.GeometryId == lines.Id).ToArray();
        Assert.Equal(2, placed.Length);
        foreach (var instance in placed)
        {
            var transform = instance.Transform ?? Transform3d.Identity;
            Vector3d placedCenter = transform.Apply(center);
            double placedRadius = Vector3d.Distance(placedCenter, transform.Apply(center + new Vector3d(radius, 0, 0)));
            for (int i = 2; i < lines.Vertices.Count; i += 2)
            {
                Vector3d middle = (transform.Apply(lines.Vertices[i]) + transform.Apply(lines.Vertices[i + 1])) * 0.5;
                Assert.InRange(placedRadius - Vector3d.Distance(placedCenter, middle), 0, 0.0005);
            }
        }
    }

    [Fact]
    public void ExcludesSuppressedEnvelopeAxesFromSharedCurveSamplingScale()
    {
        string path = CreateInput(writeCurrent: false,
            host: Synthetic.ReferenceScenePayload(firstScale: 1, secondScale: 1));
        string cache = CreateLegacyCache(Synthetic.LegacyReferenceObjectRecord(25, null),
            Synthetic.LegacyReferenceObjectRecord(26, null));
        File.WriteAllBytes(Path.Combine(cache, "definitions.tsfodat"), Synthetic.Gzip(Synthetic.Concat(
            Synthetic.LegacyReferenceMeshRecord(17), Synthetic.LegacyReferenceCurvesRecord(18, envelope: 0.125))));
        File.WriteAllBytes(Path.Combine(cache, "instances.tsfodat"), Synthetic.Gzip(Synthetic.Concat(
            Synthetic.LegacyReferenceInstanceRecord(18, 5, 3, 25),
            Synthetic.LegacyReferenceInstanceRecord(18, 5, 3, 26, scale: 1000),
            Synthetic.LegacyReferenceInstanceRecord(17, 5, 3, 26))));

        var result = TdbSceneReader.Read(path, new() { IncludeReferenceModels = true });
        var scene = result.Document;
        var lines = Assert.Single(scene.Geometries, geometry => geometry.Topology == SceneTopology.Lines);
        Assert.Equal(2 + 2 * 39, lines.Vertices.Count);
        Assert.Equal(2, scene.Instances.Count(instance => instance.GeometryId == lines.Id));
    }

    [Fact]
    public void RestoresIncludedReferenceObjectsFromEachSavedView()
    {
        const ModelViewObjectTypes references = ModelViewObjectTypes.ReferenceObjects;
        string path = CreateInput();
        var view = new ModelViewRow(27, "References hidden", 2000, 500, new(1, 0, 0), new(0, 1, 0),
            new(1, 0, 0), new(0, 1, 0), new(0, 0, 0), new(10000, 6000, 8000))
        {
            Visibility = new(default, references),
        };
        var result = TdbSceneReader.Read(path, new()
        {
            IncludeReferenceModels = true,
            VisibleReferenceModelGuids = new HashSet<Guid> { Synthetic.FirstReferenceGuid },
            ModelViews =
            [
                view,
                view with { Id = 28, Name = "References shown", Visibility = new(references, default) },
                view with { Id = 29, Name = "Unknown switches", Visibility = null },
            ],
        });

        Assert.Empty(result.Diagnostics);
        var linkedModel = Assert.Single(result.Document.Models.Skip(1));
        long[] linkedIds = result.Document.Elements.Where(element => element.ModelId == linkedModel.Id)
            .Select(element => element.Id).ToArray();
        Assert.NotEmpty(linkedIds);
        Assert.Equal(2, result.Document.Instances.Count);
        Assert.All(result.Document.Instances, instance => Assert.Contains(instance.ElementId, linkedIds));
        Assert.Equal(linkedIds, result.ViewpointHiddenElements["27"]);
        Assert.Empty(result.ViewpointHiddenElements["28"]);
        Assert.False(result.ViewpointHiddenElements.ContainsKey("29"));
    }

    [Fact]
    public void ReportsAnInvalidPlacementAndKeepsTheOtherInsertion()
    {
        string path = CreateInput(host: Synthetic.ReferenceScenePayload(secondScale: 0));

        var result = TdbSceneReader.Read(path, new() { IncludeReferenceModels = true });

        Assert.Equal("reference-placement", Assert.Single(result.Diagnostics).Code);
        Assert.Equal(2, result.Document.Models.Count);
        Assert.EndsWith(Synthetic.FirstReferenceGuid.ToString("D"), result.Document.Models[1].Key);
        Assert.Single(result.Document.Geometries);
        Assert.Equal(2, result.Document.Instances.Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AttachesItsOwnTeklaGuidToEachPlacementOfTheSameIfcObject(bool legacy)
    {
        const string ifcId = "0000000000000000000001";
        Guid firstGuid = new("cf9bd9a6-e0ab-44a7-8d86-a37902e0bd00");
        Guid secondGuid = new("db84100b-7b65-4cf9-84b0-66a2570326d4");
        string path = CreateInput(writeCurrent: !legacy, host: Synthetic.ReferenceScenePayload(identities:
            [(11, firstGuid, ifcId), (12, secondGuid, ifcId)]));
        if (legacy) CreateLegacyCache(Synthetic.LegacyReferenceObjectRecord(25, ifcId, 18));
        var result = TdbSceneReader.Read(path, new() { IncludeReferenceModels = true });

        Assert.Empty(result.Diagnostics);
        Assert.Single(result.Document.Geometries);
        var copies = result.Document.Elements.Where(element => element.IfcGuid == ifcId).ToArray();
        Assert.Equal(2, copies.Length);
        Assert.All(copies, element => Assert.Equal(ifcId, element.SourceId));
        if (legacy)
        {
            var unmatched = result.Document.Elements.Where(element => element.SourceId == "26").ToArray();
            Assert.Equal(2, unmatched.Length);
            Assert.All(unmatched, element =>
            {
                Assert.Null(element.IfcGuid);
                Assert.Empty(TeklaIds(result.Document, element));
            });
        }

        var firstHost = result.Document.Models.Single(m => m.Key.EndsWith(Synthetic.FirstReferenceGuid.ToString("D"),
            StringComparison.Ordinal));
        var first = copies.Single(element => element.ModelId == firstHost.Id);
        var second = copies.Single(element => element.ModelId != firstHost.Id);
        Assert.Equal(SceneValue.FromText(firstGuid.ToString("D")), Assert.Single(TeklaIds(result.Document, first)).Value);
        Assert.Equal(SceneValue.FromText(secondGuid.ToString("D")), Assert.Single(TeklaIds(result.Document, second)).Value);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void UsesLegacyAttributeIdentityAndKeepsTheForeignObjectIdentityWhenPresent(bool keepForeignObjects)
    {
        const string attributeId = "0000000000000000000025";
        const string primaryId = "0000000000000000000027";
        const string parentId = "0000000000000000000099";
        const string metadataOnlyId = "0000000000000000000100";
        string chosenId = keepForeignObjects ? primaryId : attributeId;
        Guid firstGuid = new("cf9bd9a6-e0ab-44a7-8d86-a37902e0bd00");
        Guid secondGuid = new("db84100b-7b65-4cf9-84b0-66a2570326d4");
        string path = CreateInput(writeCurrent: false, host: Synthetic.ReferenceScenePayload(identities:
            [(11, firstGuid, chosenId), (12, secondGuid, chosenId)]));
        string cache = CreateLegacyCache(Synthetic.LegacyReferenceObjectRecord(25, primaryId));
        if (!keepForeignObjects) File.Delete(Path.Combine(cache, "foreignobjects.tsfodat"));

        WriteLegacyAttributes(cache, Synthetic.LegacyReferenceIdentityAttributeRecord(1, 25, attributeId),
            Synthetic.LegacyReferenceIdentityAttributeRecord(2, 99, parentId),
            Synthetic.LegacyReferenceNameRecord(3, 99, "Parent"),
            Synthetic.LegacyReferenceIdentityAttributeRecord(4, 100, metadataOnlyId));
        WriteLegacyHierarchy(cache, Synthetic.LegacyReferenceRelationRecord(1, 1, 99, 25));

        var result = TdbSceneReader.Read(path, new() { IncludeReferenceModels = true });
        Assert.Empty(result.Diagnostics);
        Assert.Equal(4, result.Document.Instances.Count);
        foreach (var model in result.Document.Models.Skip(1))
        {
            var parent = Assert.Single(result.Document.Elements, element => element.ModelId == model.Id && element.SourceId == parentId);
            var child = Assert.Single(result.Document.Elements, element => element.ModelId == model.Id && element.SourceId == chosenId);
            Assert.Equal(chosenId, child.IfcGuid);
            Assert.Equal(parent.Id, child.ParentId);
            Assert.Equal("Parent", parent.Name);
            var metadataOnly = Assert.Single(result.Document.Elements,
                element => element.ModelId == model.Id && element.SourceId == metadataOnlyId);
            Assert.Equal(metadataOnlyId, metadataOnly.IfcGuid);
            Assert.DoesNotContain(result.Document.Instances, instance => instance.ElementId == metadataOnly.Id);

            var expected = model.Key.EndsWith(Synthetic.FirstReferenceGuid.ToString("D"), StringComparison.Ordinal)
                ? firstGuid : secondGuid;
            Assert.Equal(SceneValue.FromText(expected.ToString("D")), Assert.Single(TeklaIds(result.Document, child)).Value);
        }
    }

    [Fact]
    public void SkipsAnAmbiguousIdentityWithinOnePlacement()
    {
        const string ifcId = "0000000000000000000001";
        string path = CreateInput(host: Synthetic.ReferenceScenePayload(identities:
            [(11, Guid.NewGuid(), ifcId), (11, Guid.NewGuid(), ifcId), (12, Guid.NewGuid(), ifcId)]));

        var result = TdbSceneReader.Read(path, new() { IncludeReferenceModels = true, GenerateGeometry = false });
        Assert.Empty(result.Diagnostics);
        var firstHost = result.Document.Models.Single(m => m.Key.EndsWith(Synthetic.FirstReferenceGuid.ToString("D"),
            StringComparison.Ordinal));
        var copies = result.Document.Elements.Where(element => element.IfcGuid == ifcId).ToArray();
        Assert.Equal(2, copies.Length);
        Assert.Empty(TeklaIds(result.Document, copies.Single(element => element.ModelId == firstHost.Id)));
        Assert.Single(TeklaIds(result.Document, copies.Single(element => element.ModelId != firstHost.Id)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SkipsIdentityWhenTheCacheContainsTwoObjectsWithTheSameIfcGuid(bool legacy)
    {
        const string ifcId = "0000000000000000000001";
        string path = CreateInput(writeCurrent: !legacy, currentCache: Synthetic.TrimBimScenePayload(duplicateIfcGuids: true),
            host: Synthetic.ReferenceScenePayload(identities: [(11, Guid.NewGuid(), ifcId)]));
        if (legacy) CreateLegacyCache(Synthetic.LegacyReferenceObjectRecord(25, ifcId), Synthetic.LegacyReferenceObjectRecord(26, ifcId));

        var result = TdbSceneReader.Read(path, new() { IncludeReferenceModels = true, GenerateGeometry = false });
        var firstHost = result.Document.Models[1];
        var copies = result.Document.Elements.Where(element => element.ModelId == firstHost.Id && element.IfcGuid == ifcId).ToArray();
        Assert.Equal(2, copies.Length);
        Assert.All(copies, element => Assert.Empty(TeklaIds(result.Document, element)));
    }

    [Fact]
    public void PreservesLinkedGeometryWhenSavedIdentitiesAreMalformed()
    {
        var options = new TdbSceneOptions { IncludeReferenceModels = true };
        var baseline = TdbSceneReader.Read(CreateInput(), options);
        string path = CreateInput(host: Synthetic.ReferenceScenePayload(identities:
            [(12, Guid.NewGuid(), "9000000000000000000001")]));

        var result = TdbSceneReader.Read(path, options);
        var warning = Assert.Single(result.Diagnostics, diagnostic => diagnostic.Code == "reference-identity");
        Assert.StartsWith("The saved reference object identities could not be read.", warning.Message);
        Assert.Equal(3, result.Document.Models.Count);
        Assert.Single(result.Document.Geometries);
        Assert.Equal(baseline.Document.Instances.Select(PlacedGeometry), result.Document.Instances.Select(PlacedGeometry));

        static (long ElementId, int GeometryId, Transform3d? Transform) PlacedGeometry(SceneInstance instance) =>
            (instance.ElementId, instance.GeometryId, instance.Transform);
    }

    [Fact]
    public void KeepsOlderReferenceGeometryWhenTheObjectTableIsMalformed()
    {
        string path = CreateInput(writeCurrent: false);
        CreateLegacyCache(Synthetic.LegacyReferenceObjectRecord(25, "4000000000000000000001"));

        var result = TdbSceneReader.Read(path, new() { IncludeReferenceModels = true });
        var warning = Assert.Single(result.Diagnostics);
        Assert.Contains("The older cache object identities could not be read.", warning.Message);
        Assert.Contains("IFC GlobalId", warning.Message);
        Assert.Single(result.Document.Geometries);
        Assert.Equal(4, result.Document.Instances.Count);
        Assert.DoesNotContain(result.Document.Elements, element => element.IfcGuid != null);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RestoresOlderReferenceParentsAndSharedGroupMemberships(bool generateGeometry)
    {
        const string groupGuid = "0000000000000000000028";
        const string systemGuid = "0000000000000000000029";
        string path = CreateInput(writeCurrent: false);
        string cache = CreateLegacyCache(Synthetic.LegacyReferenceObjectRecord(25, "0000000000000000000025"),
            Synthetic.LegacyReferenceObjectRecord(26, "0000000000000000000026"),
            Synthetic.LegacyReferenceObjectRecord(27, "0000000000000000000027"),
            Synthetic.LegacyReferenceObjectRecord(28, groupGuid),
            Synthetic.LegacyReferenceObjectRecord(29, systemGuid),
            Synthetic.LegacyReferenceObjectRecord(30, "0000000000000000000030"));
        WriteLegacyHierarchy(cache, Synthetic.LegacyReferenceRelationRecord(1, 2, 27, 25),
            Synthetic.LegacyReferenceRelationRecord(2, 4, 26, 25), Synthetic.LegacyReferenceRelationRecord(3, 1, 27, 26),
            Synthetic.LegacyReferenceRelationRecord(4, 5, 28, 25), Synthetic.LegacyReferenceRelationRecord(5, 6, 29, 25),
            Synthetic.LegacyReferenceRelationRecord(6, 5, 28, 25), Synthetic.LegacyReferenceRelationRecord(7, 0, 30, 25));

        var result = TdbSceneReader.Read(path, new() { IncludeReferenceModels = true, GenerateGeometry = generateGeometry });
        Assert.Empty(result.Diagnostics);
        Assert.Equal(generateGeometry ? 4 : 0, result.Document.Instances.Count);
        var scene = result.Document;
        Assert.Equal(2, scene.PropertySets.Count(set => set.Name == "Group membership"));
        foreach (var model in scene.Models.Skip(1))
        {
            var nodes = scene.Elements.Where(element => element.ModelId == model.Id).ToDictionary(element => element.Name);
            Assert.Equal(6, nodes.Count);
            Assert.Equal(nodes["Object 26"].Id, nodes["Object 25"].ParentId);
            Assert.Equal(nodes["Object 27"].Id, nodes["Object 26"].ParentId);
            Assert.Equal(SceneNodeKind.Group, nodes["Object 28"].Kind);
            Assert.Equal(SceneNodeKind.Group, nodes["Object 29"].Kind);
            Assert.DoesNotContain("Object 30", nodes.Keys);
            var memberSets = scene.PropertySets.Where(set => set.Name == "Group membership"
                && nodes["Object 25"].PropertySetIds.Contains(set.Id));
            Assert.Equal(new[] { groupGuid, systemGuid },
                memberSets.Select(set => set.Properties.Single(property => property.Name == "IFC GlobalId").Value.Text));
        }
    }

    [Fact]
    public void KeepsOlderReferenceGeometryAndValidLinksWhenOtherLinksAreInvalid()
    {
        string path = CreateInput(writeCurrent: false);
        string cache = CreateLegacyCache(Synthetic.LegacyReferenceObjectRecord(27, null),
            Synthetic.LegacyReferenceObjectRecord(28, null));
        WriteLegacyHierarchy(cache, Synthetic.LegacyReferenceRelationRecord(1, 1, 25, 26),
            Synthetic.LegacyReferenceRelationRecord(2, 4, 26, 25), Synthetic.LegacyReferenceRelationRecord(3, 2, 27, 28),
            Synthetic.LegacyReferenceRelationRecord(4, 6, 999, 25));
        var result = TdbSceneReader.Read(path, new() { IncludeReferenceModels = true });
        Assert.Equal(4, result.Document.Instances.Count);
        Assert.Contains(result.Diagnostics, diagnostic => diagnostic.Message.Contains("1 relationships with invalid endpoints", StringComparison.Ordinal));
        Assert.Contains(result.Diagnostics, diagnostic => diagnostic.Message.Contains("1 objects at the scene root", StringComparison.Ordinal));
        Assert.DoesNotContain(result.Diagnostics, diagnostic => diagnostic.Severity == SceneSeverity.Error);
        var first = result.Document.Elements.Where(element => element.ModelId == result.Document.Models[1].Id)
            .ToDictionary(element => element.Name);
        Assert.Equal(first["Object 27"].Id, first["Object 28"].ParentId);
        Assert.DoesNotContain("Object 999", first.Keys);
    }

    [Fact]
    public void KeepsOlderReferenceGeometryWhenTheHierarchyTableIsMalformed()
    {
        string path = CreateInput(writeCurrent: false);
        string cache = CreateLegacyCache(Synthetic.LegacyReferenceObjectRecord(25, "0000000000000000000025"));
        WriteLegacyHierarchy(cache, Synthetic.LegacyReferenceRecord(1, new byte[11]));
        var result = TdbSceneReader.Read(path, new() { IncludeReferenceModels = true });
        var warning = Assert.Single(result.Diagnostics);
        Assert.Contains("The older cache object relationships could not be read.", warning.Message);
        Assert.Equal(4, result.Document.Instances.Count);
        Assert.Equal(2, result.Document.Elements.Count(element => element.IfcGuid == "0000000000000000000025"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void UsesSavedObjectLabelsAndMaterialsInBothPlacementsOfAnOlderCache(bool generateGeometry)
    {
        const string ifcId = "0000000000000000000025";
        string path = CreateInput(writeCurrent: false);
        string cache = CreateLegacyCache(Synthetic.LegacyReferenceObjectRecord(25, ifcId),
            Synthetic.LegacyReferenceObjectRecord(29, "0000000000000000000029"));
        WriteLegacyHierarchy(cache, Synthetic.LegacyReferenceRelationRecord(1, 6, 29, 25));
        WriteLegacyAttributes(cache, Synthetic.LegacyReferenceLabelRecord(1, 25, "Стойка", "Входной узел", "Column type"),
            Synthetic.LegacyReferenceNameRecord(2, 29, "Контур 🟦"),
            Synthetic.LegacyReferenceObjectMaterialRecord(3, 25, "Сталь"),
            Synthetic.LegacyReferenceObjectMaterialRecord(4, 26, "Бетон"));

        var result = TdbSceneReader.Read(path, new() { IncludeReferenceModels = true, GenerateGeometry = generateGeometry });
        Assert.Empty(result.Diagnostics);
        var scene = result.Document;
        var parts = scene.Elements.Where(element => element.IfcGuid == ifcId).ToArray();
        Assert.Equal(2, parts.Length);
        Assert.All(parts, element =>
        {
            Assert.Equal("Стойка", element.Name);
            var properties = scene.PropertySets.Where(set => element.PropertySetIds.Contains(set.Id))
                .SelectMany(set => set.Properties);
            Assert.Equal("Входной узел", Assert.Single(properties, item => item.Name == "Description").Value.Text);
            Assert.Equal("Column type", Assert.Single(properties, item => item.Name == "Object type").Value.Text);
            Assert.Equal("Контур 🟦", Assert.Single(properties, item => item.Name == "Group").Value.Text);
            Assert.Equal("Сталь", Assert.Single(properties, item => item.Key == "trimbim:object:material").Value.Text);
        });
        Assert.Equal(2, scene.Elements.Count(element => element.Kind == SceneNodeKind.Group && element.Name == "Контур 🟦"));
        var fallbackObjects = scene.Elements.Where(element => element.Name == "Object 26").ToArray();
        Assert.Equal(2, fallbackObjects.Length);
        Assert.All(fallbackObjects, element => Assert.Contains(scene.PropertySets, set =>
            element.PropertySetIds.Contains(set.Id) && set.Properties.Any(property =>
                property.Key == "trimbim:object:material" && property.Value.Text == "Бетон")));
        Assert.Equal(generateGeometry ? 4 : 0, scene.Instances.Count);
        Assert.All(scene.Instances, instance => Assert.Equal(new RgbaColor(3, 17, 31, 190), instance.Color));
        Assert.Empty(scene.Materials);
    }

    [Fact]
    public void AppliesTheMechanicalFastenerClassInEachReferencePlacement()
    {
        const string fastener = "0000000000000000000025";
        string input = CreateInput(writeCurrent: false);
        string cache = CreateLegacyCache(Synthetic.LegacyReferenceObjectRecord(25, fastener));
        WriteLegacyAttributes(cache,
            Synthetic.LegacyReferenceIdentityAttributeRecord(1, 25, fastener),
            Synthetic.LegacyReferencePropertySetRecord(2, 25, "IfcMechanicalFastener",
                Synthetic.LegacyReferenceNumberProperty("NominalDiameter", 5, 20),
                Synthetic.LegacyReferenceNumberProperty("NominalLength", 5, 100)));

        var result = TdbSceneReader.Read(input, new() { IncludeReferenceModels = true });
        Assert.Equal(2, result.Document.Elements.Count(item => item.IfcGuid == fastener && item.Category == "IFCMECHANICALFASTENER"));
        Assert.Equal(4, result.Document.Instances.Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void UsesOnlyTheLegacyIfcProjectForMeasurementsInBothPlacements(bool hasProjectMarker)
    {
        const string projectGuid = "0000000000000000000099";
        string input = CreateInput(writeCurrent: false);
        byte[] project = hasProjectMarker ? Synthetic.LegacyReferenceProjectRecord(99, projectGuid)
            : Synthetic.LegacyReferenceObjectRecord(99, projectGuid);
        string cache = CreateLegacyCache(project, Synthetic.LegacyReferenceObjectRecord(25, "0000000000000000000025"));
        WriteLegacyAttributes(cache,
            Synthetic.LegacyReferencePropertySetRecord(1, 99, "UnitsInContext",
                Synthetic.LegacyReferenceTextProperty("LENGTHUNIT.Name", "METRE"),
                Synthetic.LegacyReferenceNumberProperty("LENGTHUNIT.ScaleFactor", 4, 0.001)),
            Synthetic.LegacyReferencePropertySetRecord(2, 25, "UnitsInContext",
                Synthetic.LegacyReferenceTextProperty("LENGTHUNIT.Name", "Other"),
                Synthetic.LegacyReferenceNumberProperty("LENGTHUNIT.ScaleFactor", 4, 50),
                Synthetic.LegacyReferenceTextProperty("MASSUNIT.Name", "Other"),
                Synthetic.LegacyReferenceNumberProperty("MASSUNIT.ScaleFactor", 4, 1)),
            Synthetic.LegacyReferencePropertySetRecord(3, 25, "Measurements",
                Synthetic.LegacyReferenceNumberProperty("Length", 5, 1250),
                Synthetic.LegacyReferenceNumberProperty("Mass", 7, 4),
                Synthetic.LegacyReferenceProperty("In use", 2, [0])),
            Synthetic.LegacyReferencePropertySetRecord(4, 25, "Measurements",
                Synthetic.LegacyReferenceTextProperty("Comment", "Second occurrence")));

        var result = TdbSceneReader.Read(input, new() { IncludeReferenceModels = true, GenerateGeometry = false });
        Assert.Empty(result.Diagnostics);
        var scene = result.Document;
        Assert.Equal(2, scene.Elements.Count(item => item.IfcGuid == projectGuid));
        Assert.All(scene.Elements.Where(item => item.IfcGuid == projectGuid),
            item => Assert.Contains(scene.PropertySets, set => set.Name == "UnitsInContext" && item.PropertySetIds.Contains(set.Id)));
        var objects = scene.Elements.Where(item => item.IfcGuid == "0000000000000000000025").ToArray();
        Assert.Equal(2, objects.Length);
        Assert.All(objects, item =>
        {
            var measurements = scene.PropertySets.Where(set => set.Name == "Measurements" && item.PropertySetIds.Contains(set.Id)).ToArray();
            Assert.Equal(2, measurements.Length);
            var values = measurements.SelectMany(set => set.Properties).ToDictionary(property => property.Name, property => property.Value);
            Assert.Equal(hasProjectMarker ? SceneValue.FromNumber(1.25, SceneUnits.Metre, "1.25 m")
                : SceneValue.FromText("1250"), values["Length"]);
            Assert.Equal(SceneValue.FromText("4"), values["Mass"]);
            Assert.Equal(SceneValue.FromBoolean(false, "False"), values["In use"]);
            Assert.Equal(SceneValue.FromText("Second occurrence"), values["Comment"]);
        });
    }

    [Fact]
    public void KeepsOlderReferenceGeometryWhenTheAttributeTableIsMalformed()
    {
        string path = CreateInput(writeCurrent: false);
        string cache = CreateLegacyCache(Synthetic.LegacyReferenceObjectRecord(25, "0000000000000000000025"));
        WriteLegacyAttributes(cache, Synthetic.LegacyReferenceRecord(1,
            Synthetic.Concat(Synthetic.Le32(25), Synthetic.Le32(31), Synthetic.Le32(1000))));
        var result = TdbSceneReader.Read(path, new() { IncludeReferenceModels = true });
        Assert.Contains("The older cache object attributes could not be read.", Assert.Single(result.Diagnostics).Message);
        Assert.Equal(4, result.Document.Instances.Count);
        Assert.Equal(2, result.Document.Elements.Count(element => element.Name == "Object 25"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ExposesLegacyCalculatedGeometryInSourceUnitsConvertedToSi(bool generateGeometry)
    {
        const string guid = "0000000000000000000027";
        string path = CreateInput(writeCurrent: false);
        string cache = CreateLegacyCache(Synthetic.LegacyReferenceObjectRecord(27, guid));
        WriteLegacyAttributes(cache,
            Synthetic.LegacyReferenceCalculatedGeometryRecord(1, 27, 0.125, 2.5, -1500, 250, 0, 0),
            Synthetic.LegacyReferenceCalculatedGeometryRecord(2, 35, 100, 100, 0, 0, 0, 1));

        var result = TdbSceneReader.Read(path, new() { IncludeReferenceModels = true, GenerateGeometry = generateGeometry });
        Assert.Empty(result.Diagnostics);
        var scene = result.Document;
        var set = Assert.Single(scene.PropertySets, item => item.Name == "CalculatedGeometryValues");
        var elements = scene.Elements.Where(element => element.IfcGuid == guid).ToArray();
        Assert.Equal(2, elements.Length);
        Assert.All(elements, element => Assert.Contains(set.Id, element.PropertySetIds));
        Assert.Equal(new[]
        {
            SceneValue.FromNumber(0.125, SceneUnits.CubicMetre, "0.125 m3"),
            SceneValue.FromNumber(2.5, SceneUnits.SquareMetre, "2.5 m2"),
            SceneValue.FromNumber(-1.5, SceneUnits.Metre, "-1.5 m"),
            SceneValue.FromNumber(0.25, SceneUnits.Metre, "0.25 m"),
            SceneValue.FromNumber(0, SceneUnits.Metre, "0 m"),
            SceneValue.FromBoolean(false, "False"),
        }, set.Properties.Select(property => property.Value));
        Assert.DoesNotContain(scene.Elements, element => element.SourceId == "35");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ExposesCircularHollowExtrusionPropertiesAndKeepsSavedMeshInstances(bool generateGeometry)
    {
        const string guid = "0000000000000000000025";
        string path = CreateInput(writeCurrent: false);
        string cache = CreateLegacyCache(Synthetic.LegacyReferenceObjectRecord(25, guid));
        WriteLegacyAttributes(cache, Synthetic.LegacyReferenceCircularHollowExtrusionRecord(1, 25, profileName: "Duct 250"),
            Synthetic.LegacyReferenceCircularHollowExtrusionRecord(2, 99));

        var result = TdbSceneReader.Read(path, new() { IncludeReferenceModels = true, GenerateGeometry = generateGeometry });
        Assert.Empty(result.Diagnostics);
        var scene = result.Document;
        Assert.Equal(generateGeometry ? 4 : 0, scene.Instances.Count);
        var placement = Assert.Single(scene.PropertySets, item => item.Name == "Extrusion");
        var profile = Assert.Single(scene.PropertySets, item => item.Name == "IfcCircleHollowProfile");
        var elements = scene.Elements.Where(element => element.IfcGuid == guid).ToArray();
        Assert.Equal(2, elements.Length);
        Assert.All(elements, element => Assert.Contains(placement.Id, element.PropertySetIds));
        Assert.All(elements, element => Assert.Contains(profile.Id, element.PropertySetIds));
        var placementValues = placement.Properties.ToDictionary(property => property.Name, property => property.Value);
        Assert.Equal(9, placementValues.Count);
        Assert.Equal(SceneValue.FromNumber(1.25, SceneUnits.Metre, "1.25 m"), placementValues["OriginX"]);
        Assert.Equal(SceneValue.FromNumber(-0.5, SceneUnits.Metre, "-0.5 m"), placementValues["OriginY"]);
        Assert.Equal(SceneValue.FromNumber(1, null, "1"), placementValues["XDirY"]);
        Assert.Equal(SceneValue.FromNumber(6, SceneUnits.Metre, "6 m"), placementValues["ExtrusionX"]);
        Assert.Equal(SceneValue.FromNumber(-8, SceneUnits.Metre, "-8 m"), placementValues["ExtrusionZ"]);
        var profileValues = profile.Properties.ToDictionary(property => property.Name, property => property.Value);
        Assert.Equal(3, profileValues.Count);
        Assert.Equal(SceneValue.FromText("Duct 250"), profileValues["ProfileName"]);
        Assert.Equal(SceneValue.FromNumber(0.125, SceneUnits.Metre, "0.125 m"), profileValues["Radius"]);
        Assert.Equal(SceneValue.FromNumber(0.002, SceneUnits.Metre, "0.002 m"), profileValues["WallThickness"]);
        Assert.DoesNotContain(scene.Elements, element => element.SourceId == "99");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ExposesSolidCircularExtrusionsForSavedObjects(bool generateGeometry)
    {
        const string modelObject = "0000000000000000000027";
        string path = CreateInput(writeCurrent: false);
        string cache = CreateLegacyCache(Synthetic.LegacyReferenceObjectRecord(27, modelObject));
        WriteLegacyAttributes(cache, Synthetic.LegacyReferenceCircularExtrusionRecord(1, 27, profileName: "Round 160"),
            Synthetic.LegacyReferenceCircularExtrusionRecord(2, 99));

        var result = TdbSceneReader.Read(path, new() { IncludeReferenceModels = true, GenerateGeometry = generateGeometry });
        Assert.Empty(result.Diagnostics);
        var scene = result.Document;
        Assert.Equal(generateGeometry ? 4 : 0, scene.Instances.Count);
        var placement = Assert.Single(scene.PropertySets, item => item.Name == "Extrusion");
        var profile = Assert.Single(scene.PropertySets, item => item.Name == "IfcCircleProfile");
        Assert.DoesNotContain(scene.PropertySets, item => item.Name == "IfcCircleHollowProfile");
        var elements = scene.Elements.Where(element => element.IfcGuid == modelObject).ToArray();
        Assert.Equal(2, elements.Length);
        Assert.All(elements, element =>
        {
            Assert.Contains(placement.Id, element.PropertySetIds);
            Assert.Contains(profile.Id, element.PropertySetIds);
        });
        var placementValues = placement.Properties.ToDictionary(property => property.Name, property => property.Value);
        Assert.Equal(SceneValue.FromNumber(1.25, SceneUnits.Metre, "1.25 m"), placementValues["OriginX"]);
        Assert.Equal(SceneValue.FromNumber(1, null, "1"), placementValues["XDirY"]);
        Assert.Equal(SceneValue.FromNumber(-8, SceneUnits.Metre, "-8 m"), placementValues["ExtrusionZ"]);
        Assert.Collection(profile.Properties,
            property =>
            {
                Assert.Equal("ProfileName", property.Name);
                Assert.Equal(SceneValue.FromText("Round 160"), property.Value);
            },
            property =>
            {
                Assert.Equal("Radius", property.Name);
                Assert.Equal(SceneValue.FromNumber(0.08, SceneUnits.Metre, "0.08 m"), property.Value);
            });
        Assert.DoesNotContain(scene.Elements, element => element.SourceId == "99");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ExposesNominalRectangularDimensionsAndKeepsSavedMesh(bool generateGeometry)
    {
        const string guid = "0000000000000000000025";
        string path = CreateInput(writeCurrent: false);
        string cache = CreateLegacyCache(Synthetic.LegacyReferenceObjectRecord(25, guid));
        var options = new TdbSceneOptions { IncludeReferenceModels = true, GenerateGeometry = generateGeometry };
        var baseline = TdbSceneReader.Read(path, options);
        WriteLegacyAttributes(cache, Synthetic.LegacyReferenceRectangularExtrusionRecord(1, 25, profileName: "Rectangular"),
            Synthetic.LegacyReferenceRectangularExtrusionRecord(2, 99));

        var result = TdbSceneReader.Read(path, options);
        Assert.Empty(result.Diagnostics);
        var scene = result.Document;
        Assert.Equal(baseline.Document.Geometries.Select(g => g.Vertices), scene.Geometries.Select(g => g.Vertices));
        Assert.Equal(baseline.Document.Geometries.Select(g => g.Indices), scene.Geometries.Select(g => g.Indices));
        Assert.Equal(baseline.Document.Instances.Select(i => i.Transform), scene.Instances.Select(i => i.Transform));
        var placement = Assert.Single(scene.PropertySets, item => item.Name == "Extrusion");
        var profile = Assert.Single(scene.PropertySets, item => item.Name == "IfcRectangleProfile");
        var elements = scene.Elements.Where(element => element.IfcGuid == guid).ToArray();
        Assert.Equal(2, elements.Length);
        Assert.All(elements, element =>
        {
            Assert.Contains(placement.Id, element.PropertySetIds);
            Assert.Contains(profile.Id, element.PropertySetIds);
        });
        var placementValues = placement.Properties.ToDictionary(property => property.Name, property => property.Value);
        Assert.Equal(SceneValue.FromNumber(1.25, SceneUnits.Metre, "1.25 m"), placementValues["OriginX"]);
        Assert.Equal(SceneValue.FromNumber(1, null, "1"), placementValues["XDirY"]);
        Assert.Equal(SceneValue.FromNumber(-8, SceneUnits.Metre, "-8 m"), placementValues["ExtrusionZ"]);
        Assert.Collection(profile.Properties,
            property =>
            {
                Assert.Equal("ProfileName", property.Name);
                Assert.Equal(SceneValue.FromText("Rectangular"), property.Value);
            },
            property =>
            {
                Assert.Equal("XDim", property.Name);
                Assert.Equal(SceneValue.FromNumber(0.24, SceneUnits.Metre, "0.24 m"), property.Value);
            },
            property =>
            {
                Assert.Equal("YDim", property.Name);
                Assert.Equal(SceneValue.FromNumber(0.08, SceneUnits.Metre, "0.08 m"), property.Value);
            });
        Assert.DoesNotContain(scene.Elements, element => element.SourceId == "99");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ExposesSteelExtrusionProfilesAndKeepsSavedMesh(bool generateGeometry)
    {
        const string iGuid = "0000000000000000000025";
        const string angleGuid = "0000000000000000000026";
        const string channelGuid = "0000000000000000000027";
        string path = CreateInput(writeCurrent: false);
        string cache = CreateLegacyCache(Synthetic.LegacyReferenceObjectRecord(25, iGuid),
            Synthetic.LegacyReferenceObjectRecord(26, angleGuid),
            Synthetic.LegacyReferenceObjectRecord(27, channelGuid));
        var options = new TdbSceneOptions { IncludeReferenceModels = true, GenerateGeometry = generateGeometry };
        var baseline = TdbSceneReader.Read(path, options);
        WriteLegacyAttributes(cache, Synthetic.LegacyReferenceISectionExtrusionRecord(1, 25, "I Section"),
            Synthetic.LegacyReferenceAngleExtrusionRecord(2, 26, "L Section"),
            Synthetic.LegacyReferenceChannelExtrusionRecord(3, 27, "U Section"));

        var result = TdbSceneReader.Read(path, options);
        Assert.Empty(result.Diagnostics);
        var scene = result.Document;
        Assert.Equal(baseline.Document.Geometries.Select(g => g.Vertices), scene.Geometries.Select(g => g.Vertices));
        Assert.Equal(baseline.Document.Instances.Select(i => i.Transform), scene.Instances.Select(i => i.Transform));
        var i = GetProfile(iGuid, "IfcIShapeProfile");
        var l = GetProfile(angleGuid, "IfcLShapeProfile");
        var u = GetProfile(channelGuid, "IfcUShapeProfile");

        Assert.Equal(SceneValue.FromText("I Section"), i["ProfileName"]);
        Assert.Equal(SceneValue.FromNumber(0.2, SceneUnits.Metre, "0.2 m"), i["OverallWidth"]);
        Assert.Equal(SceneValue.FromNumber(0.375, SceneUnits.Metre, "0.375 m"), i["OverallDepth"]);
        Assert.Equal(SceneValue.FromNumber(0.008, SceneUnits.Metre, "0.008 m"), i["WebThickness"]);
        Assert.Equal(SceneValue.FromNumber(0.012, SceneUnits.Metre, "0.012 m"), i["FlangeThickness"]);
        Assert.Equal(SceneValue.FromNumber(0.016, SceneUnits.Metre, "0.016 m"), i["FilletRadius"]);
        Assert.Equal(SceneValue.FromText("L Section"), l["ProfileName"]);
        Assert.Equal(SceneValue.FromNumber(0.1, SceneUnits.Metre, "0.1 m"), l["Depth"]);
        Assert.Equal(SceneValue.FromNumber(0.075, SceneUnits.Metre, "0.075 m"), l["Width"]);
        Assert.Equal(SceneValue.FromNumber(0.008, SceneUnits.Metre, "0.008 m"), l["Thickness"]);
        Assert.Equal(SceneValue.FromNumber(0.01, SceneUnits.Metre, "0.01 m"), l["FilletRadius"]);
        Assert.Equal(5, l.Count);
        Assert.Equal(SceneValue.FromText("U Section"), u["ProfileName"]);
        Assert.Equal(0.175, u["Depth"].Number!.Value, precision: 12);
        Assert.Equal(SceneUnits.Metre, u["Depth"].Unit);
        Assert.Equal(SceneValue.FromNumber(0.08, SceneUnits.Metre, "0.08 m"), u["FlangeWidth"]);
        Assert.Equal(SceneValue.FromNumber(0.007, SceneUnits.Metre, "0.007 m"), u["WebThickness"]);
        Assert.Equal(SceneValue.FromNumber(0.012, SceneUnits.Metre, "0.012 m"), u["FlangeThickness"]);
        Assert.Equal(0.009, u["FilletRadius"].Number!.Value, precision: 12);
        Assert.Equal(SceneUnits.Metre, u["FilletRadius"].Unit);
        Assert.Equal(6, u.Count);

        Dictionary<string, SceneValue> GetProfile(string guid, string profileName)
        {
            var profile = Assert.Single(scene.PropertySets, set => set.Name == profileName);
            var elements = scene.Elements.Where(element => element.IfcGuid == guid).ToArray();
            Assert.Equal(2, elements.Length);
            Assert.All(elements, element =>
            {
                Assert.Contains(profile.Id, element.PropertySetIds);
                Assert.Contains(scene.PropertySets, set => set.Name == "Extrusion" && element.PropertySetIds.Contains(set.Id));
            });
            return profile.Properties.ToDictionary(property => property.Name, property => property.Value);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ExposesCustomExtrusionMetadataAndPreservesCachedMeshWithHole(bool generateGeometry)
    {
        const string namedGuid = "0000000000000000000025";
        const string unnamedGuid = "0000000000000000000027";
        string path = CreateInput(writeCurrent: false);
        string cache = CreateLegacyCache(Synthetic.LegacyReferenceObjectRecord(25, namedGuid),
            Synthetic.LegacyReferenceObjectRecord(27, unnamedGuid));
        var options = new TdbSceneOptions { IncludeReferenceModels = true, GenerateGeometry = generateGeometry };
        var baseline = TdbSceneReader.Read(path, options).Document;
        WriteLegacyAttributes(cache, Synthetic.LegacyReferenceCustomExtrusionRecord(1, 25, "Custom plate"),
            Synthetic.LegacyReferenceCustomExtrusionRecord(2, 27), Synthetic.LegacyReferenceCustomExtrusionRecord(3, 99));

        var result = TdbSceneReader.Read(path, options);
        Assert.Empty(result.Diagnostics);
        var scene = result.Document;
        Assert.Equal(baseline.Geometries.Select(g => g.Vertices), scene.Geometries.Select(g => g.Vertices));
        Assert.Equal(baseline.Geometries.Select(g => g.Indices), scene.Geometries.Select(g => g.Indices));
        Assert.Equal(baseline.Instances.Select(i => i.Transform), scene.Instances.Select(i => i.Transform));
        Assert.DoesNotContain(scene.Elements, item => item.SourceId == "99");

        AssertCustomProfile(namedGuid, "Custom plate");
        AssertCustomProfile(unnamedGuid, "");

        void AssertCustomProfile(string guid, string expectedName)
        {
            var elements = scene.Elements.Where(item => item.IfcGuid == guid).ToArray();
            Assert.Equal(2, elements.Length);
            foreach (var element in elements)
            {
                var sets = scene.PropertySets.Where(set => element.PropertySetIds.Contains(set.Id)).ToArray();
                var profile = Assert.Single(sets, set => set.Name == "CustomProfile");
                var name = Assert.Single(profile.Properties);
                Assert.Equal("ProfileName", name.Name);
                Assert.Equal(SceneValue.FromText(expectedName), name.Value);
                var placement = Assert.Single(sets, set => set.Name == "Extrusion");
                Assert.Equal(9, placement.Properties.Count);
                Assert.Contains(placement.Properties, value => value.Name == "OriginX" &&
                    value.Value == SceneValue.FromNumber(1.25, SceneUnits.Metre, "1.25 m"));
                Assert.Contains(placement.Properties, value => value.Name == "XDirY" &&
                    value.Value == SceneValue.FromNumber(1, null, "1"));
                Assert.Contains(placement.Properties, value => value.Name == "ExtrusionZ" &&
                    value.Value == SceneValue.FromNumber(-8, SceneUnits.Metre, "-8 m"));
            }
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ShowsCoordinatesOnLinkedRootsWithoutChangingPlacedGeometry(bool generateGeometry)
    {
        string input = CreateInput(writeCurrent: false);
        string cache = CreateLegacyCache(Synthetic.LegacyReferenceProjectRecord(17, "0000000000000000000017"),
            Synthetic.LegacyReferenceObjectRecord(25, "0000000000000000000025"));
        var options = new TdbSceneOptions { IncludeReferenceModels = true, GenerateGeometry = generateGeometry };
        var before = TdbSceneReader.Read(input, options).Document;
        var map = new TrimBimCoordinateReference(new(9.125, -4.75, 3.625), new(125.5, -62.5, 18.25),
            0, 0, 0.125, "Local CRS", null, null, null, null, null, "foot", 0.3048);
        var local = new TrimBimCoordinateReference(new(9.125, -4.75, 13), default, 1, 0, 1,
            null, null, null, null, null, null, null, 1);
        WriteLegacyAttributes(cache, Synthetic.LegacyReferenceCoordinateReferenceRecord(1, 17, map),
            Synthetic.LegacyReferenceCoordinateReferenceRecord(2, 17, local));

        var result = TdbSceneReader.Read(input, options);
        Assert.Empty(result.Diagnostics);
        var scene = result.Document;
        Assert.Equal(before.Geometries.Select(g => g.Vertices), scene.Geometries.Select(g => g.Vertices));
        Assert.Equal(before.Instances.Select(i => i.Transform), scene.Instances.Select(i => i.Transform));
        var coordinates = scene.PropertySets.Where(set => set.Key == "trimbim:coordinate-reference").ToArray();
        Assert.Equal(2, coordinates.Length);
        var roots = scene.Elements.Where(item => item.Kind == SceneNodeKind.Model &&
            coordinates.Any(set => item.PropertySetIds.Contains(set.Id))).ToArray();
        Assert.Equal(2, roots.Length);
        Assert.All(roots, root => Assert.All(coordinates, set => Assert.Contains(set.Id, root.PropertySetIds)));
        Assert.DoesNotContain(scene.Elements, item => item.Kind != SceneNodeKind.Model &&
            coordinates.Any(set => item.PropertySetIds.Contains(set.Id)));

        var values = coordinates[0].Properties.ToDictionary(property => property.Name, property => property.Value);
        Assert.Equal(SceneValue.FromText("Local CRS"), values["CRS"]);
        Assert.Equal(SceneValue.FromNumber(125.5 * 0.3048, SceneUnits.Metre, "125.5 foot"), values["Eastings"]);
        Assert.Equal(SceneValue.FromNumber(-62.5 * 0.3048, SceneUnits.Metre, "-62.5 foot"), values["Northings"]);
        Assert.Equal(SceneValue.FromNumber(3.625, SceneUnits.Metre, "3.625 m"), values["World origin Z"]);
        Assert.Equal(SceneValue.FromNumber(1, null, "1"), values["X axis abscissa"]);
        Assert.Equal(SceneValue.FromNumber(0.125, null, "0.125"), values["Map scale"]);
        Assert.Equal(3, coordinates[1].Properties.Count);
        Assert.Contains(coordinates[1].Properties, property => property.Name == "World origin Z" &&
            property.Value == SceneValue.FromNumber(13, SceneUnits.Metre, "13 m"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PlacesLabeledLegacyGridAxesAndKeepsOtherCurveInstances(bool generateGeometry)
    {
        string path = CreateInput(writeCurrent: false, host: Synthetic.ReferenceScenePayload(firstZ: 1000, secondZ: 3000));
        string cache = CreateLegacyCache(Synthetic.LegacyReferenceObjectRecord(25, "0000000000000000000025"),
            Synthetic.LegacyReferenceObjectRecord(26, "0000000000000000000026"));
        File.WriteAllBytes(Path.Combine(cache, "definitions.tsfodat"), Synthetic.Gzip(Synthetic.LegacyReferenceGridDefinitionRecord(18,
            new(new(1, 2, 0), new(4, 2, 0)), new(new(2, 1, 0), new(2, 3, 0)))));
        WriteLegacyAttributes(cache, Synthetic.LegacyReferenceNameRecord(5, 25, "Named reference grid"),
            Synthetic.LegacyReferenceGridAxisRecord(1, 25, "A", new(4000, 2000, 0), new(1000, 2000, 0)),
            Synthetic.LegacyReferenceGridAxisRecord(2, 25, "1", new(2000, 1000, 0), new(2000, 3000, 0)),
            Synthetic.LegacyReferenceGridAxisRecord(3, 26, "Different", new(1000, 2000, 0), new(4000, 2100, 0)),
            Synthetic.LegacyReferenceGridAxisRecord(4, 26, "1", new(2000, 1000, 0), new(2000, 3000, 0)));
        var options = new TdbSceneOptions { IncludeReferenceModels = true, GenerateGeometry = generateGeometry };
        var before = TdbSceneReader.Read(path, options).Document;
        Assert.Empty(before.Grids);
        Assert.Equal(generateGeometry ? 4 : 0, before.Instances.Count);

        options.IncludeReferenceGridAxes = true;
        var result = TdbSceneReader.Read(path, options);
        Assert.Empty(result.Diagnostics);
        var scene = result.Document;
        Assert.Equal(generateGeometry ? 2 : 0, scene.Instances.Count);
        Assert.All(scene.Instances, instance => Assert.Contains(scene.Elements,
            item => item.Id == instance.ElementId && item.SourceId == "0000000000000000000026"));
        Assert.Collection(scene.Grids,
            first => Check(first, Synthetic.FirstReferenceGuid, new(8, 0.5, 27), new(14, 0.5, 27)),
            second => Check(second, Synthetic.SecondReferenceGuid, new(-4.375, 3.25, 9.5), new(-4.375, 1.75, 9.5)));

        options.VisibleReferenceModelGuids = new HashSet<Guid> { Synthetic.SecondReferenceGuid };
        var visible = TdbSceneReader.Read(path, options).Document;
        var remaining = Assert.Single(visible.Grids);
        Assert.EndsWith(Synthetic.SecondReferenceGuid.ToString("D"), visible.Models.Single(item => item.Id == remaining.ModelId).Key);

        void Check(SceneGridSystem grid, Guid referenceGuid, Vector3d start, Vector3d end)
        {
            Assert.Equal("Named reference grid", grid.Name);
            Assert.EndsWith(referenceGuid.ToString("D"), scene.Models.Single(item => item.Id == grid.ModelId).Key);
            Assert.Equal(new[] { "A", "1" }, grid.Lines.Select(line => line.Name));
            var line = grid.Lines[0];
            Assert.Equal(start, line.Start);
            Assert.Equal(end, line.End);
            Assert.Equal(start.Z, line.Elevation);
        }
    }

    [Theory]
    [InlineData(25u, false, false, true)]
    [InlineData(26u, false, false, false)]
    [InlineData(25u, true, false, false)]
    [InlineData(25u, false, true, false)]
    public void RepairsIncompleteLegacyMeshesOnlyFromMatchingZKitTriangles(
        uint drawableOwner, bool displaced, bool degenerate, bool expectedRepair)
    {
        string path = CreateInput(writeCurrent: false);
        string cache = CreateLegacyCache(Synthetic.LegacyReferenceObjectRecord(25, "0000000000000000000025"));
        WriteTable("definitions.tsfodat", Synthetic.LegacyReferenceCrossedContourMesh(18));
        WriteTable("instances.tsfodat", Synthetic.LegacyReferenceInstanceRecord(18, 5, 3, 25));
        var options = new TdbSceneOptions { IncludeReferenceModels = true };
        var original = TdbSceneReader.Read(path, options);
        Assert.Equal(new[] { 4, 5, 6 }, Assert.Single(original.Document.Geometries).Indices);
        Assert.Contains(original.Diagnostics, item => item.Message.Contains("1 faces", StringComparison.Ordinal));

        WriteTable("objects.tsfodat", Synthetic.LegacyReferenceDrawableRecord(1, 5, 3, drawableOwner));
        WriteTable("zkit.tsfodat", Synthetic.LegacyReferenceZKitCrossedContourRecord(1, displaced, degenerate));
        var result = TdbSceneReader.Read(path, options);
        var before = Assert.Single(original.Document.Geometries);
        var after = Assert.Single(result.Document.Geometries);
        Assert.Equal(before.Vertices, after.Vertices);
        Assert.Equal(original.Document.Instances.Select(instance => (instance.ElementId, instance.Transform, instance.Color)),
            result.Document.Instances.Select(instance => (instance.ElementId, instance.Transform, instance.Color)));
        if (expectedRepair)
        {
            Assert.Equal(new[] { 4, 5, 6, 0, 3, 2, 3, 1, 2 }, after.Indices);
            Assert.Empty(result.Diagnostics);
        }
        else
        {
            Assert.Equal(before.Indices, after.Indices);
            Assert.Equal(original.Diagnostics.Select(item => item.Message), result.Diagnostics.Select(item => item.Message));
        }

        void WriteTable(string file, byte[] record) => File.WriteAllBytes(Path.Combine(cache, file), Synthetic.Gzip(record));
    }

    [Theory]
    [InlineData(true, true, false)]
    [InlineData(false, true, false)]
    [InlineData(true, false, false)]
    [InlineData(true, false, true)]
    [InlineData(false, false, true)]
    public void PlacesVerifiedZKitGridLabelsWhenTheDefinitionTableIsMissing(bool generateGeometry, bool keepFrame, bool hasBounds)
    {
        const string gridId = "0000000000000000000025";
        string path = CreateInput(writeCurrent: false, host: Synthetic.ReferenceScenePayload(firstZ: 1000, secondZ: 3000));
        var bounds = new LegacyReferenceOrientedBounds(new(91, -39, 13), new(0, 1, 0), new(0, 0, 1), default, new(4, 3, 0));
        string cache = CreateLegacyCache(hasBounds ? Synthetic.LegacyReferenceOrientedBoundsRecord(25, gridId, bounds)
            : Synthetic.LegacyReferenceObjectRecord(25, gridId));
        string definitions = Path.Combine(cache, "definitions.tsfodat");
        string instances = Path.Combine(cache, "instances.tsfodat");
        File.WriteAllBytes(definitions, Synthetic.Gzip(Synthetic.LegacyReferenceGridDefinitionRecord(18,
            new(new(1, 2, 0), new(4, 2, 0)), new(new(2, 1, 0), new(2, 3, 0)))));
        File.WriteAllBytes(instances, Synthetic.Gzip(Synthetic.LegacyReferenceInstanceRecord(18, 5, 3, 25)));
        File.WriteAllBytes(Path.Combine(cache, "objects.tsfodat"), Synthetic.Gzip(Synthetic.LegacyReferenceDrawableRecord(1, 5, 3, 25)));
        File.WriteAllBytes(Path.Combine(cache, "zkit.tsfodat"), Synthetic.Gzip(Synthetic.LegacyReferenceZKitGridRecord(1)));
        WriteLegacyAttributes(cache, Synthetic.LegacyReferenceNameRecord(5, 25, "Named grid"),
            Synthetic.LegacyReferenceGridAxisRecord(1, 25, "A", new(1000, 2000, 0), new(4000, 2000, 0)),
            Synthetic.LegacyReferenceGridAxisRecord(2, 25, "1", new(2000, 1000, 0), new(2000, 3000, 0)));

        var options = new TdbSceneOptions { IncludeReferenceModels = true, IncludeReferenceGridAxes = true, GenerateGeometry = generateGeometry };
        var ordinary = TdbSceneReader.Read(path, options).Document;
        Assert.Equal(2, ordinary.Grids.Count);
        File.Delete(definitions);
        if (!keepFrame) File.Delete(instances);
        var fallback = TdbSceneReader.Read(path, options);
        Assert.Empty(fallback.Diagnostics);
        if (keepFrame || hasBounds)
        {
            Assert.Equal(ordinary.Grids.Select(ReadLines), fallback.Document.Grids.Select(ReadLines));
            Assert.Empty(fallback.Document.Instances);
        }
        else
        {
            Assert.Empty(fallback.Document.Grids);
            Assert.Equal(2, fallback.Document.Instances.Count);
        }

        static (string Name, Vector3d Start, Vector3d End)[] ReadLines(SceneGridSystem grid) =>
            grid.Lines.Select(line => (line.Name, line.Start, line.End)).ToArray();
    }

    [Theory]
    [InlineData("definitions.tsfodat")]
    [InlineData("instances.tsfodat")]
    public void UsesPlacedZKitMeshesAndCurvesWhenTheLegacyGeometryPairIsIncomplete(string missingTable)
    {
        const string meshGuid = "0000000000000000000025";
        const string axisGuid = "0000000000000000000026";
        string path = CreateInput(writeCurrent: false);
        string cache = CreateLegacyCache(Synthetic.LegacyReferenceObjectRecord(25, meshGuid),
            Synthetic.LegacyReferenceObjectRecord(26, axisGuid));
        WriteTable("objects.tsfodat", Synthetic.LegacyReferenceDrawableRecord(11, 6, 3, 25),
            Synthetic.LegacyReferenceDrawableRecord(12, 5, 3, 26));
        WriteTable("zkit.tsfodat", Synthetic.LegacyReferenceZKitMeshRecord(11), Synthetic.LegacyReferenceZKitPathRecord(12));
        WriteTable("materials.tsfodat", Synthetic.LegacyReferenceMaterialRecord(5, [3, 17, 31, 190]),
            Synthetic.LegacyReferenceMaterialRecord(6, [50, 60, 70, 200], texture: 2));
        var options = new TdbSceneOptions { IncludeReferenceModels = true };
        var normal = TdbSceneReader.Read(path, options);
        Assert.Equal(4, normal.Document.Instances.Count);
        Assert.Empty(normal.Diagnostics);

        File.Delete(Path.Combine(cache, missingTable));
        var result = TdbSceneReader.Read(path, options);
        var scene = result.Document;
        Assert.Empty(scene.Validate());
        var triangles = Assert.Single(scene.Geometries, geometry => geometry.Topology == SceneTopology.Triangles);
        Assert.Equal(new[] { new Vector3d(10, 20, 30), new Vector3d(12, 20, 30), new Vector3d(10, 23, 30) },
            triangles.Vertices);
        Assert.Equal(new[] { Vector3d.UnitZ, Vector3d.UnitZ, Vector3d.UnitY }, triangles.Normals);
        Assert.Equal(new[] { 0, 1, 2 }, triangles.Indices);
        Assert.Null(triangles.UVs);
        var meshInstances = scene.Instances.Where(instance => instance.GeometryId == triangles.Id).ToArray();
        Assert.Equal(2, meshInstances.Length);
        Assert.All(meshInstances, instance =>
        {
            Assert.Equal(new RgbaColor(50, 60, 70, 200), instance.Color);
            Assert.Null(instance.MaterialId);
            Assert.Equal(meshGuid, Assert.Single(scene.Elements, element => element.Id == instance.ElementId).SourceId);
        });
        Assert.Equal(8, scene.Instances.Count);
        Assert.Equal(2, scene.Geometries.Count(geometry => geometry.Topology == SceneTopology.Lines));
        Assert.Contains(result.Diagnostics, item => item.Message.Contains("texture coordinates were unavailable", StringComparison.Ordinal));
        Assert.Contains(result.Diagnostics, item => item.Message.Contains("saved axes where surfaces are unavailable", StringComparison.Ordinal));

        options.GenerateGeometry = false;
        var metadataOnly = TdbSceneReader.Read(path, options);
        Assert.Empty(metadataOnly.Diagnostics);
        Assert.Empty(metadataOnly.Document.Instances);
        Assert.Equal(2, metadataOnly.Document.Elements.Count(element => element.SourceId == meshGuid));
        Assert.Equal(2, metadataOnly.Document.Elements.Count(element => element.SourceId == axisGuid));

        void WriteTable(string name, params byte[][] records) => File.WriteAllBytes(Path.Combine(cache, name),
            Synthetic.Gzip(Synthetic.Concat(records)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ShowsSavedAxesOnlyForLegacyObjectsWithoutOtherGeometry(bool generateGeometry)
    {
        const string axisGuid = "0000000000000000000025";
        const string meshGuid = "0000000000000000000026";
        string path = CreateInput(writeCurrent: false, host: Synthetic.ReferenceScenePayload(firstZ: 1000, secondZ: 3000));
        string cache = CreateLegacyCache(Synthetic.LegacyTypedReferenceObjectRecord(25, axisGuid, 9),
            Synthetic.LegacyTypedReferenceObjectRecord(26, meshGuid, 10));
        File.WriteAllBytes(Path.Combine(cache, "definitions.tsfodat"), Synthetic.Gzip(Synthetic.Concat(
            Synthetic.LegacyReferenceMeshRecord(18), Synthetic.LegacyReferenceCurvesRecord(19, envelope: 0.125))));
        File.WriteAllBytes(Path.Combine(cache, "instances.tsfodat"), Synthetic.Gzip(Synthetic.Concat(
            Synthetic.LegacyReferenceInstanceRecord(19, 5, 3, 25), Synthetic.LegacyReferenceInstanceRecord(19, 5, 3, 26),
            Synthetic.LegacyReferenceInstanceRecord(18, 5, 3, 26))));

        var result = TdbSceneReader.Read(path, new() { IncludeReferenceModels = true, GenerateGeometry = generateGeometry });
        var scene = result.Document;
        Assert.Equal(2, scene.Elements.Count(item => item.SourceId == axisGuid && item.Category == "IFCREINFORCINGBAR"));
        Assert.Equal(2, scene.Elements.Count(item => item.SourceId == meshGuid && item.Category == "IFCREINFORCINGMESH"));
        Assert.Empty(scene.Validate());
        if (!generateGeometry)
        {
            Assert.Empty(result.Diagnostics);
            Assert.Empty(scene.Instances);
            Assert.Empty(scene.Geometries);
            return;
        }

        var warning = Assert.Single(result.Diagnostics);
        Assert.Equal("reference-geometry", warning.Code);
        Assert.Contains("saved axes where surfaces are unavailable (instance count 1)", warning.Message, StringComparison.Ordinal);
        var lines = Assert.Single(scene.Geometries, geometry => geometry.Topology == SceneTopology.Lines);
        var points = Assert.Single(scene.Geometries, geometry => geometry.Topology == SceneTopology.Points);
        var mesh = Assert.Single(scene.Geometries, geometry => geometry.Topology == SceneTopology.Triangles);
        Assert.Equal(Vector3d.Zero, lines.Vertices[0]);
        Assert.Equal(new Vector3d(1.234567890123, 0, 0), lines.Vertices[1]);
        Assert.Equal(-2.34567890123, lines.Vertices[^1].Y, 10);
        Assert.Equal(new Vector3d(3, 4, 5), Assert.Single(points.Vertices));

        var diameterSet = Assert.Single(scene.PropertySets, set => set.Name == "Saved axis geometry");
        var diameter = Assert.Single(diameterSet.Properties);
        Assert.Equal("Envelope diameter", diameter.Name);
        Assert.Equal(SceneValue.FromNumber(0.25, SceneUnits.Metre, "0.25 m"), diameter.Value);
        var placements = scene.Elements.Where(item => item.SourceId == axisGuid).OrderBy(item => item.ModelId).ToArray();
        foreach (var placement in placements)
        {
            Assert.Contains(diameterSet.Id, placement.PropertySetIds);
            var axis = Assert.Single(scene.Instances, item => item.ElementId == placement.Id && item.GeometryId == lines.Id);
            Assert.Equal(axis.Transform, Assert.Single(scene.Instances,
                item => item.ElementId == placement.Id && item.GeometryId == points.Id).Transform);
            Assert.Equal(new RgbaColor(3, 17, 31, 190), axis.Color);
            var meshed = Assert.Single(scene.Elements, item => item.ModelId == placement.ModelId && item.SourceId == meshGuid);
            Assert.DoesNotContain(diameterSet.Id, meshed.PropertySetIds);
            var meshInstance = Assert.Single(scene.Instances, item => item.ElementId == meshed.Id);
            Assert.Equal(mesh.Id, meshInstance.GeometryId);
            Assert.Equal(meshInstance.Transform, axis.Transform);
        }
        Assert.Equal(6, scene.Instances.Count);
    }

    [Theory]
    [InlineData(0.25)]
    [InlineData(0)]
    [InlineData(double.MaxValue)]
    public void OmitsSingleEnvelopeDiameterWhenSavedAxesDisagree(double radius)
    {
        string path = CreateInput(writeCurrent: false);
        string cache = CreateLegacyCache(Synthetic.LegacyTypedReferenceObjectRecord(25, "0000000000000000000025", 9));
        File.WriteAllBytes(Path.Combine(cache, "definitions.tsfodat"), Synthetic.Gzip(Synthetic.Concat(
            Synthetic.LegacyReferenceCurvesRecord(18, envelope: 0.125), Synthetic.LegacyReferenceCurvesRecord(19, envelope: radius))));
        File.WriteAllBytes(Path.Combine(cache, "instances.tsfodat"), Synthetic.Gzip(Synthetic.Concat(
            Synthetic.LegacyReferenceInstanceRecord(18, 5, 3, 25), Synthetic.LegacyReferenceInstanceRecord(19, 5, 3, 25))));

        var result = TdbSceneReader.Read(path, new() { IncludeReferenceModels = true });
        Assert.Equal(8, result.Document.Instances.Count);
        Assert.DoesNotContain(result.Document.PropertySets, set => set.Name == "Saved axis geometry");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ExposesOrientedBoundsDimensionsAtBothPlacementsWithoutChangingGeometry(bool generateGeometry)
    {
        const string boundedGuid = "0000000000000000000025";
        const string otherGuid = "0000000000000000000026";
        string path = CreateInput(writeCurrent: false);
        CreateLegacyCache(Synthetic.LegacyReferenceObjectRecord(25, boundedGuid),
            Synthetic.LegacyReferenceObjectRecord(26, otherGuid));
        var options = new TdbSceneOptions { IncludeReferenceModels = true, GenerateGeometry = generateGeometry };
        var before = TdbSceneReader.Read(path, options).Document;

        var bounds = new LegacyReferenceOrientedBounds(new(51.5, -2.25, 8.75), new(0, 1, 0), new(0, 0, 1),
            new(-1, 2.5, -4), new(4, 8, -4));
        CreateLegacyCache(Synthetic.LegacyReferenceOrientedBoundsRecord(25, boundedGuid, bounds),
            Synthetic.LegacyReferenceObjectRecord(26, otherGuid));
        var result = TdbSceneReader.Read(path, options);
        Assert.Empty(result.Diagnostics);
        var scene = result.Document;
        Assert.Equal(before.Geometries.Select(g => g.Vertices), scene.Geometries.Select(g => g.Vertices));
        Assert.Equal(before.Instances.Select(i => i.Transform), scene.Instances.Select(i => i.Transform));
        var set = Assert.Single(scene.PropertySets, set => set.Name == "Saved oriented bounds");
        var bounded = scene.Elements.Where(element => element.SourceId == boundedGuid).ToArray();
        Assert.Equal(2, bounded.Length);
        Assert.All(bounded, element => Assert.Contains(set.Id, element.PropertySetIds));
        Assert.DoesNotContain(scene.Elements, element => element.SourceId == otherGuid && element.PropertySetIds.Contains(set.Id));
        Assert.Equal(new[] { "Size X", "Size Y", "Size Z" }, set.Properties.Select(property => property.Name));
        Assert.Equal(new[] { SceneValue.FromNumber(5, SceneUnits.Metre, "5 m"),
            SceneValue.FromNumber(5.5, SceneUnits.Metre, "5.5 m"), SceneValue.FromNumber(0, SceneUnits.Metre, "0 m") },
            set.Properties.Select(property => property.Value));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void UsesSavedVolumeOnlyWhenCalculatedGeometryIsMissing(bool generateGeometry)
    {
        const string calculatedGuid = "0000000000000000000025";
        const string savedGuid = "0000000000000000000026";
        string path = CreateInput(writeCurrent: false);
        string cache = CreateLegacyCache(Synthetic.LegacyReferenceObjectRecord(25, calculatedGuid),
            Synthetic.LegacyReferenceObjectRecord(26, savedGuid));
        var calculatedRecord = Synthetic.LegacyReferenceCalculatedGeometryRecord(1, 25, 8.5, 20, 1000, 2000, 3000, 1);
        WriteLegacyAttributes(cache, calculatedRecord);
        var options = new TdbSceneOptions { IncludeReferenceModels = true, GenerateGeometry = generateGeometry };
        var before = TdbSceneReader.Read(path, options).Document;

        var bounds = new LegacyReferenceOrientedBounds(default, new(1, 0, 0), new(0, 0, 1), default, new(1, 2, 3));
        var measured = new LegacyReferenceObjectMeasurements(2.25, new(3.5, 4.125, -5.25), new(-7, 9, 10));
        CreateLegacyCache(
            Synthetic.LegacyReferenceOrientedBoundsRecord(25, calculatedGuid, bounds, extended: true, measurements: measured),
            Synthetic.LegacyReferenceOrientedBoundsRecord(26, savedGuid, bounds, extended: true,
                measurements: measured with { AxisAlignedBoundsCenter = new(6.5, -8.125, 9.25) }));
        var result = TdbSceneReader.Read(path, options);
        Assert.Empty(result.Diagnostics);
        var scene = result.Document;
        Assert.Equal(before.Geometries.Select(g => g.Vertices), scene.Geometries.Select(g => g.Vertices));
        Assert.Equal(before.Instances.Select(i => i.Transform), scene.Instances.Select(i => i.Transform));
        var storedCalculation = Assert.Single(before.PropertySets, set => set.Name == "CalculatedGeometryValues");
        var resultCalculation = Assert.Single(scene.PropertySets, set => set.Name == "CalculatedGeometryValues");
        Assert.Equal(storedCalculation.Properties.Select(p => (p.Name, p.Value)),
            resultCalculation.Properties.Select(p => (p.Name, p.Value)));

        var calculated = FindMeasurements(calculatedGuid);
        Assert.Equal(new[] { "Bounds center X", "Bounds center Y", "Bounds center Z" }, calculated.Properties.Select(p => p.Name));
        Assert.Equal(SceneValue.FromNumber(-7, SceneUnits.Metre, "-7 m"), calculated.Properties[0].Value);

        var fallback = FindMeasurements(savedGuid);
        Assert.Equal(new[] { "Volume", "Volume centroid X", "Volume centroid Y", "Volume centroid Z",
            "Bounds center X", "Bounds center Y", "Bounds center Z" }, fallback.Properties.Select(p => p.Name));
        Assert.Equal(SceneValue.FromNumber(2.25, SceneUnits.CubicMetre, "2.25 m3"), fallback.Properties[0].Value);
        Assert.Equal(SceneValue.FromNumber(-5.25, SceneUnits.Metre, "-5.25 m"), fallback.Properties[3].Value);
        Assert.Equal(SceneValue.FromNumber(6.5, SceneUnits.Metre, "6.5 m"), fallback.Properties[4].Value);

        ScenePropertySet FindMeasurements(string guid)
        {
            var placements = scene.Elements.Where(element => element.SourceId == guid).ToArray();
            Assert.Equal(2, placements.Length);
            return Assert.Single(scene.PropertySets, set => set.Name == "Saved mesh measurements" &&
                placements.All(element => element.PropertySetIds.Contains(set.Id)));
        }
    }

    private static IEnumerable<SceneProperty> TeklaIds(SceneDocument scene, SceneElement element) =>
        scene.PropertySets.Where(set => element.PropertySetIds.Contains(set.Id))
            .SelectMany(set => set.Properties)
            .Where(property => property.Key == "tekla:reference-object:guid");

    [Fact]
    public void AppliesVisibilityAndKeepsObjectsWhenGeometryIsDisabled()
    {
        string path = CreateInput();
        var options = new TdbSceneOptions
        {
            IncludeReferenceModels = true, GenerateGeometry = false,
            VisibleReferenceModelGuids = new HashSet<Guid> { Synthetic.SecondReferenceGuid },
        };
        var result = TdbSceneReader.Read(path, options);
        Assert.Empty(result.Diagnostics);
        Assert.Equal(2, result.Document.Models.Count);
        Assert.EndsWith(Synthetic.SecondReferenceGuid.ToString("D"), result.Document.Models[1].Key);
        Assert.Contains(result.Document.Elements, e => e.ModelId == result.Document.Models[1].Id && e.IfcGuid != null);
        Assert.Empty(result.Document.Geometries);
        Assert.Empty(result.Document.Instances);
    }

    [Fact]
    public void SharesStoredPropertiesAcrossPlacementsOfTheSameCache()
    {
        string path = CreateInput(currentCache: Synthetic.TrimBimLabelPayload(withProperties: true));
        var result = TdbSceneReader.Read(path, new() { IncludeReferenceModels = true, GenerateGeometry = false });
        Assert.Empty(result.Diagnostics);
        var walls = result.Document.Elements.Where(e => e.IfcGuid == "0000000000000000000001").ToArray();
        Assert.Equal(2, walls.Length);
        var wallSets = walls[0].PropertySetIds;
        Assert.Equal(2, wallSets.Count);
        Assert.All(walls, wall =>
        {
            Assert.Equal("Узел 样板", wall.Name);
            Assert.Equal("IFCWALL", wall.Category);
            Assert.Equal(wallSets, wall.PropertySetIds);
        });
        var description = Assert.Single(result.Document.PropertySets, s => s.Id == wallSets[0]);
        Assert.Equal(SceneValue.FromText("Exterior wall"), Assert.Single(description.Properties).Value);
        var properties = Assert.Single(result.Document.PropertySets, s => s.Id == wallSets[1]);
        Assert.Equal("Sample properties", properties.Name);
        Assert.Contains(properties.Properties, property => property.Value == SceneValue.FromInteger(-17, "-17"));

        string enrichedPath = CreateInput(currentCache: Synthetic.TrimBimLabelPayload(withProperties: true),
            host: Synthetic.ReferenceScenePayload(identities: [(11, Guid.NewGuid(), walls[0].IfcGuid!)]));
        var enriched = TdbSceneReader.Read(enrichedPath, new() { IncludeReferenceModels = true, GenerateGeometry = false });
        Assert.Empty(enriched.Diagnostics);
        var enrichedWalls = enriched.Document.Elements.Where(e => e.IfcGuid == walls[0].IfcGuid).ToArray();
        Assert.Equal(wallSets, enrichedWalls[0].PropertySetIds.Take(wallSets.Count));
        Assert.Equal(wallSets, enrichedWalls[1].PropertySetIds);
        Assert.Equal(enriched.Document.PropertySets.Max(set => set.Id), enrichedWalls[0].PropertySetIds.Last());
    }

    [Fact]
    public void RemapsStoreyIdsAndElevationsForEachLinkedPlacement()
    {
        string path = CreateInput(currentCache: Synthetic.TrimBimStoreyPayload(),
            host: Synthetic.ReferenceScenePayload(firstZ: 5000, secondZ: -3000));
        var result = TdbSceneReader.Read(path, new() { IncludeReferenceModels = true, GenerateGeometry = false });
        Assert.Empty(result.Diagnostics);
        var scene = result.Document;
        var first = scene.Models[1].Id;
        var second = scene.Models[2].Id;
        Assert.Equal(6, scene.Levels.Select(level => level.Id).Distinct().Count());
        Assert.Equal(new double?[] { 25, null, 5 }, scene.Levels.Where(level => level.ModelId == first).Select(level => level.Elevation));
        Assert.Equal(new double?[] { 2, null, -3 }, scene.Levels.Where(level => level.ModelId == second).Select(level => level.Elevation));
        var byId = scene.Levels.ToDictionary(level => level.Id);
        Assert.All(scene.Elements.Where(element => element.LevelId != null),
            element => Assert.Equal(element.ModelId, byId[element.LevelId!.Value].ModelId));
    }

    [Fact]
    public void KeepsStoreyAssignmentsWhenALinkIsTilted()
    {
        string path = CreateInput(currentCache: Synthetic.TrimBimStoreyPayload(),
            host: Synthetic.ReferenceScenePayload(tiltSecond: true));
        var result = TdbSceneReader.Read(path, new() { IncludeReferenceModels = true, GenerateGeometry = false });
        Assert.Empty(result.Diagnostics);
        var model = result.Document.Models[2].Id;
        var levels = result.Document.Levels.Where(level => level.ModelId == model).ToArray();
        Assert.Equal(3, levels.Length);
        Assert.All(levels, level => Assert.Null(level.Elevation));
        Assert.All(result.Document.Elements.Where(e => e.ModelId == model && e.Category == "IFCWALL"),
            e => Assert.Contains(levels, level => level.Id == e.LevelId));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RestoresStoreysAndCategoriesFromOlderCachesInEachPlacement(bool tiltSecond)
    {
        string path = CreateInput(writeCurrent: false,
            host: Synthetic.ReferenceScenePayload(tiltSecond: tiltSecond, firstZ: 5000, secondZ: -3000));
        string cache = CreateLegacyCache(
            Synthetic.LegacyTypedReferenceObjectRecord(25, "0000000000000000000025", 29),
            Synthetic.LegacyTypedReferenceObjectRecord(29, "0000000000000000000029", 46),
            Synthetic.LegacyTypedReferenceObjectRecord(31, "0000000000000000000031", 69, 10),
            Synthetic.LegacyTypedReferenceObjectRecord(32, "0000000000000000000032", 69, 0),
            Synthetic.LegacyTypedReferenceObjectRecord(33, "0000000000000000000033", 92));
        WriteLegacyHierarchy(cache, Synthetic.LegacyReferenceRelationRecord(1, 4, 29, 25),
            Synthetic.LegacyReferenceRelationRecord(2, 2, 31, 25), Synthetic.LegacyReferenceRelationRecord(3, 2, 32, 29));
        WriteLegacyAttributes(cache, Synthetic.LegacyReferenceNameRecord(1, 31, "Upper"),
            Synthetic.LegacyReferenceNameRecord(2, 32, "Unknown elevation"));

        var result = TdbSceneReader.Read(path, new() { IncludeReferenceModels = true, GenerateGeometry = false });
        Assert.Empty(result.Diagnostics);
        var scene = result.Document;
        Assert.Equal(4, scene.Levels.Count);
        foreach (var model in scene.Models.Skip(1))
        {
            var elements = scene.Elements.Where(element => element.ModelId == model.Id).ToArray();
            var wall = Assert.Single(elements, element => element.Category == "IFCWALL");
            var assembly = Assert.Single(elements, element => element.Category == "IFCELEMENTASSEMBLY");
            var group = Assert.Single(elements, element => element.Category == "IFCGROUP");
            Assert.Equal(SceneNodeKind.Group, group.Kind);
            var upper = Assert.Single(scene.Levels, level => level.ModelId == model.Id && level.Name == "Upper");
            var other = Assert.Single(scene.Levels, level => level.ModelId == model.Id && level.Name == "Unknown elevation");
            double? expected = model.Id == scene.Models[1].Id ? 25 : tiltSecond ? null : 2;
            Assert.Equal(expected, upper.Elevation);
            Assert.Null(other.Elevation);
            Assert.Equal(assembly.Id, wall.ParentId);
            Assert.Equal(upper.Id, wall.LevelId);
            Assert.Equal(other.Id, assembly.LevelId);
            Assert.All(elements.Where(element => element.Kind == SceneNodeKind.Level),
                element => Assert.Equal(model.Id, scene.Levels.Single(level => level.Id == element.LevelId).ModelId));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ShowsPortConnectionsOnBothPortsAndKeepsTheirSpatialParents(bool geometry)
    {
        const string elementGuid = "0000000000000000000025";
        const string relatedGuid = "0000000000000000000028";
        const string relatingGuid = "0000000000000000000029";
        const string storeyGuid = "0000000000000000000031";
        string path = CreateInput(writeCurrent: false);
        string cache = CreateLegacyCache(
            Synthetic.LegacyTypedReferenceObjectRecord(25, elementGuid, 41),
            Synthetic.LegacyTypedReferenceObjectRecord(28, relatedGuid, 65),
            Synthetic.LegacyTypedReferenceObjectRecord(29, relatingGuid, 65),
            Synthetic.LegacyTypedReferenceObjectRecord(31, storeyGuid, 69, 7));
        WriteLegacyHierarchy(cache,
            Synthetic.LegacyReferenceRelationRecord(4, 0, 25, 28),
            Synthetic.LegacyReferenceRelationRecord(8, 0, 28, 29),
            Synthetic.LegacyReferenceRelationRecord(9, 0, 28, 28),
            Synthetic.LegacyReferenceRelationRecord(10, 2, 31, 28),
            Synthetic.LegacyReferenceRelationRecord(11, 2, 31, 29));

        var result = TdbSceneReader.Read(path, new() { IncludeReferenceModels = true, GenerateGeometry = geometry });
        Assert.Empty(result.Diagnostics);
        var scene = result.Document;
        const string setKey = "tekla:reference-port";
        foreach (var model in scene.Models.Skip(1))
        {
            var nodes = scene.Elements.Where(item => item.ModelId == model.Id && item.IfcGuid != null)
                .ToDictionary(item => item.IfcGuid!);
            var related = nodes[relatedGuid];
            var relating = nodes[relatingGuid];
            var storey = nodes[storeyGuid];
            Assert.Equal(storey.Id, related.ParentId);
            Assert.Equal(storey.LevelId, related.LevelId);
            Assert.Equal(storey.Id, relating.ParentId);
            Assert.Equal(storey.LevelId, relating.LevelId);
            Assert.DoesNotContain(scene.PropertySets, set => nodes[elementGuid].PropertySetIds.Contains(set.Id) && set.Key == setKey);
            var relatedSet = Assert.Single(scene.PropertySets, set => related.PropertySetIds.Contains(set.Id) && set.Key == setKey);
            var relatingSet = Assert.Single(scene.PropertySets, set => relating.PropertySetIds.Contains(set.Id) && set.Key == setKey);
            Assert.Collection(relatedSet.Properties,
                property =>
                {
                    Assert.Equal($"{setKey}:element:4", property.Key);
                    Assert.Equal(SceneValue.FromText(elementGuid), property.Value);
                },
                property =>
                {
                    Assert.Equal($"{setKey}:relating-port:8", property.Key);
                    Assert.Equal(SceneValue.FromText(relatingGuid), property.Value);
                });
            var relatedProperty = Assert.Single(relatingSet.Properties);
            Assert.Equal($"{setKey}:related-port:8", relatedProperty.Key);
            Assert.Equal(SceneValue.FromText(relatedGuid), relatedProperty.Value);
        }
    }

    [Fact]
    public void ReportsMissingCurrentCachesWithoutReadingAnEarlierRevision()
    {
        string path = CreateInput(writeCurrent: false);
        var result = TdbSceneReader.Read(path, new() { IncludeReferenceModels = true });
        Assert.Single(result.Document.Models);
        Assert.Equal(2, result.Diagnostics.Count);
        Assert.All(result.Diagnostics, d => Assert.Equal("reference-cache", d.Code));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AssignsAReferenceObjectOnlyToItsSavedInsertion(bool legacy)
    {
        const string ifcId = "0000000000000000000001";
        string path = CreateInput(writeCurrent: !legacy, currentCache: Synthetic.TrimBimLabelPayload(),
            host: Synthetic.ReferenceScenePayload(identities: [(11, Guid.NewGuid(), ifcId), (12, Guid.Empty, ifcId)],
                additionalSections: TdbSceneReaderTests.ScheduleSections([(201, 301, [102])])));
        if (legacy) CreateLegacyCache(Synthetic.LegacyReferenceObjectRecord(25, ifcId));
        var result = TdbSceneReader.Read(path, new() { IncludeReferenceModels = true, IncludeTaskSchedule = true });
        var scene = result.Document;
        var task = Assert.Single(Assert.Single(scene.Schedules).Tasks);
        Assert.Equal(2, scene.Elements.Count(element => element.IfcGuid == ifcId));
        var selected = Assert.Single(scene.Elements, element => element.Id == Assert.Single(task.ElementIds));
        Assert.Equal(ifcId, selected.IfcGuid);
        Assert.Equal(scene.Models[2].Id, selected.ModelId);
        Assert.DoesNotContain(scene.PropertySets,
            set => selected.PropertySetIds.Contains(set.Id) && set.Key == "tekla:reference-object");
        Assert.DoesNotContain(result.Diagnostics, diagnostic => diagnostic.Code.StartsWith("task-schedule-", StringComparison.Ordinal));

        var nativeOnly = TdbSceneReader.Read(path, new() { IncludeTaskSchedule = true });
        Assert.Empty(Assert.Single(Assert.Single(nativeOnly.Document.Schedules).Tasks).ElementIds);
        Assert.Equal("task-schedule-member", Assert.Single(nativeOnly.Diagnostics).Code);
    }

    private static void WriteLegacyHierarchy(string cache, params byte[][] relations) =>
        File.WriteAllBytes(Path.Combine(cache, "hierarchy.tsfodat"), Synthetic.Gzip(Synthetic.Concat(relations)));

    private static void WriteLegacyAttributes(string cache, params byte[][] attributes) =>
        File.WriteAllBytes(Path.Combine(cache, "attributes.tsfodat"), Synthetic.Gzip(Synthetic.Concat(attributes)));

    private string CreateLegacyCache(params byte[][] objects)
    {
        string cache = Path.Combine(_directory, "RefCacheFolders", $"7_{Synthetic.ReferenceSceneHash}");
        Directory.CreateDirectory(cache);
        WriteTable("definitions.tsfodat", Synthetic.LegacyReferenceMeshRecord(18));
        WriteTable("layers.tsfodat", Synthetic.LegacyReferenceLayerRecord(3, "Outline", 1));
        WriteTable("materials.tsfodat", Synthetic.LegacyReferenceMaterialRecord(5, [3, 17, 31, 190]));
        WriteTable("instances.tsfodat", Synthetic.LegacyReferenceInstanceRecord(18, 5, 3, 25),
            Synthetic.LegacyReferenceInstanceRecord(18, 5, 3, 26));
        WriteTable("foreignobjects.tsfodat", objects);
        return cache;

        void WriteTable(string filename, params byte[][] records) =>
            File.WriteAllBytes(Path.Combine(cache, filename), Synthetic.Gzip(Synthetic.Concat(records)));
    }

    private string CreateInput(bool writeCurrent = true, byte[]? currentCache = null, byte[]? host = null)
    {
        string path = Path.Combine(_directory, "host.db1");
        File.WriteAllBytes(path, host ?? Synthetic.ReferenceScenePayload());
        string cache = Path.Combine(_directory, "datastorage", "ref");
        Directory.CreateDirectory(cache);
        if (writeCurrent)
            File.WriteAllBytes(Path.Combine(cache, $"{Synthetic.ReferenceSceneHash}.trb"), currentCache ?? Synthetic.TrimBimScenePayload());
        else
            File.WriteAllBytes(Path.Combine(cache, new string('c', 40) + ".trb"), Synthetic.TrimBimScenePayload());
        return path;
    }
}
