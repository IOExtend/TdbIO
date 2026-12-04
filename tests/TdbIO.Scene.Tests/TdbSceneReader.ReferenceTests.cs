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

    [Fact]
    public void ReportsMissingCurrentCachesWithoutReadingAnEarlierRevision()
    {
        string path = CreateInput(writeCurrent: false);
        var result = TdbSceneReader.Read(path, new() { IncludeReferenceModels = true });
        Assert.Single(result.Document.Models);
        Assert.Equal(2, result.Diagnostics.Count);
        Assert.All(result.Diagnostics, d => Assert.Equal("reference-cache", d.Code));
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
