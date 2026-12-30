using System.Buffers.Binary;
using System.Text;
using IOScene;
using TdbIO.Tests;
using Xunit;

namespace TdbIO.Scene.Tests;

public sealed partial class TdbSceneReaderTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Read_UsesCanonicalAssemblyAndPartRows(bool generateGeometry)
    {
        var model = ReadDuplicateRows(duplicate: true);
        var control = ReadDuplicateRows(duplicate: false);
        Assert.Equal(4, model.Assemblies.Count);
        Assert.Equal(3, model.Parts.Count);
        Assert.Equal("Canonical child", model.FindAssembly(200)!.Name);
        Assert.Equal(5000, model.FindPart(201)!.StartPoint!.Value.X);
        Assert.Same(model.FindAssembly(200), model.FindAssembly(300)!.ParentAssembly);

        var options = new TdbSceneOptions { ModelKey = "canonical.db1", GenerateGeometry = generateGeometry };
        var result = TdbSceneReader.Read(model, options);
        var expected = TdbSceneReader.Read(control, options);
        Assert.Equal(5, result.ElementCount);
        Assert.Equal(2, result.PartCount);
        Assert.Equal(generateGeometry ? 2 : 0, result.ElementsWithGeometry);
        Assert.Equal(generateGeometry ? 2 : 0, result.ProxyBoxCount);
        Assert.Empty(result.Document.Validate());

        var assemblies = result.Document.Elements.Where(e => e.Category == "Assembly").ToArray();
        Assert.Equal(3, assemblies.Length);
        var child = Assert.Single(assemblies, e => e.SourceId == "asm:200");
        var root = Assert.Single(assemblies, e => e.SourceId == "asm:100");
        var grandchild = Assert.Single(assemblies, e => e.SourceId == "asm:300");
        Assert.Contains("Canonical child", child.Name, StringComparison.Ordinal);
        Assert.Equal(root.Id, child.ParentId);
        Assert.Equal(child.Id, grandchild.ParentId);

        var rootProperties = Assert.Single(result.Document.PropertySets, p => root.PropertySetIds.Contains(p.Id));
        var childCount = Assert.Single(rootProperties.Properties, p => p.Name == "Subassembly Count");
        Assert.Equal(1, childCount.Value.Integer);

        var part = Assert.Single(result.Document.Elements, e => e.SourceId == "part:201");
        var standalone = Assert.Single(result.Document.Elements, e => e.SourceId == "part:901");
        Assert.Equal(child.Id, part.ParentId);
        Assert.Equal(Assert.Single(result.Document.Elements, e => e.Kind == SceneNodeKind.Model).Id, standalone.ParentId);
        if (generateGeometry)
        {
            var instance = Assert.Single(result.Document.Instances, i => i.ElementId == part.Id);
            var geometry = Assert.Single(result.Document.Geometries, g => g.Id == instance.GeometryId);
            var vertices = geometry.Vertices.Select((instance.Transform ?? Transform3d.Identity).Apply).ToArray();
            Assert.Equal(5, vertices.Min(v => v.X), precision: 9);
            Assert.Equal(7, vertices.Max(v => v.X), precision: 9);
        }

        using var actualJson = new MemoryStream();
        using var expectedJson = new MemoryStream();
        SceneJson.Write(result.Document, actualJson);
        SceneJson.Write(expected.Document, expectedJson);
        Assert.Equal(expectedJson.ToArray(), actualJson.ToArray());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Read_DoesNotResurrectEarlierPartWhenCanonicalRowIsCuttingOperand(bool generateGeometry)
    {
        var model = ReadDuplicateRows(duplicate: true);
        var canonical = model.FindPart(201)!;
        canonical.IsCuttingOperand = true;
        Assert.Contains(model.Parts, part => part.Id == 201 && !part.IsCuttingOperand);

        var result = TdbSceneReader.Read(model, new TdbSceneOptions { ModelKey = "cutting.db1", GenerateGeometry = generateGeometry });

        Assert.DoesNotContain(result.Document.Elements, e => e.SourceId == "part:201");
        Assert.Single(result.Document.Elements, e => e.SourceId == "part:901");
        Assert.Equal(1, result.PartCount);
        Assert.Equal(generateGeometry ? 1 : 0, result.ElementsWithGeometry);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Read_UsesCanonicalBoltAndWeldRows(bool generateGeometry)
    {
        using var stream = new MemoryStream(DuplicateFastenerBytes(duplicate: true));
        using var controlStream = new MemoryStream(DuplicateFastenerBytes(duplicate: false));
        var model = Assert.IsType<Db1Document>(TdbFile.Open(stream)).ReadModel();
        var control = Assert.IsType<Db1Document>(TdbFile.Open(controlStream)).ReadModel();
        Assert.Equal(3, model.Bolts.Count);
        Assert.Equal(3, model.Welds.Count);
        Assert.Equal(5000, model.FindBolt(201)!.FirstPoint!.Value.X);
        Assert.Equal(72, model.FindWeld(301)!.CommonAttrId);
        var options = new TdbSceneOptions { ModelKey = "fasteners.db1", GenerateGeometry = generateGeometry };
        var result = TdbSceneReader.Read(model, options);
        Assert.Equal(4, result.ElementCount);
        Assert.Equal(["bolt:202", "bolt:201", "weld:302", "weld:301"],
            result.Document.Elements.Where(e => e.SourceId is not null).Select(e => e.SourceId));
        var weld = Assert.Single(result.Document.Elements, e => e.SourceId == "weld:301");
        var properties = Assert.Single(result.Document.PropertySets, p => weld.PropertySetIds.Contains(p.Id));
        Assert.Equal(72, Assert.Single(properties.Properties, p => p.Name == "Common Attr Id").Value.Integer);
        Assert.Empty(result.Document.Validate());
        using var actual = new MemoryStream();
        using var expected = new MemoryStream();
        SceneJson.Write(result.Document, actual);
        SceneJson.Write(TdbSceneReader.Read(control, options).Document, expected);
        Assert.Equal(expected.ToArray(), actual.ToArray());
    }

    [Fact]
    public void Read_DuplicateBoltCannotReplaceCanonicalPassageGeometry()
    {
        var control = CreateModelWithBoltPassages(includeRoundDiameter: true);
        var earlier = new ModelBolt(control.Bolts[0].Id, Guid.Empty, 9, 0, 1, null, null, null, null, [], []);
        var model = new TeklaModel(control.Document, control.ModelGuid, control.Assemblies, control.Parts,
            [earlier, .. control.Bolts], control.Welds, [earlier, .. control.Objects]);
        Assert.Same(control.Bolts[0], model.FindBolt(earlier.Id));
        var options = new TdbSceneOptions { ModelKey = "passages.db1" };
        var expected = TdbSceneReader.Read(control, options);
        var actual = TdbSceneReader.Read(model, options);
        Assert.True(expected.BoltPassageGroupCount > 0);
        using var a = new MemoryStream();
        using var b = new MemoryStream();
        SceneJson.Write(actual.Document, a);
        SceneJson.Write(expected.Document, b);
        Assert.Equal(b.ToArray(), a.ToArray());
    }

    private static byte[] DuplicateFastenerBytes(bool duplicate)
    {
        var bolts = new List<(byte, byte[], int, int)> { Row(24, 202, (12, 3), (16, 4)), Row(24, 201, (12, 3), (16, 4)) };
        var welds = new List<(byte, byte[], int, int)> { Row(24, 302, (4, 73)), Row(24, 301, (4, 72)) };
        if (duplicate)
        {
            bolts.Insert(0, Row(24, 201, (12, 1), (16, 2)));
            welds.Insert(0, Row(24, 301, (4, 71)));
        }

        return Synthetic.Gzip(Synthetic.Db1TablesPayload(
            Synthetic.Db1Section(null, 4, [1]),
            Synthetic.Db1Section(1, 72, [1], Row(72, 201, (4, 201), (28, 9)), Row(72, 202, (4, 202), (28, 9)),
                Row(72, 301, (4, 301), (28, 13)), Row(72, 302, (4, 302), (28, 13))),
            Synthetic.Db1Section(13, 32, [1], Point(1, 0), Point(2, 1000), Point(3, 5000), Point(4, 7000)),
            Synthetic.Db1Section(BoltRow.TableKey, BoltRow.ExpectedRowSize, [1], bolts.ToArray()),
            Synthetic.Db1Section(WeldingRow.TableKey, WeldingRow.ExpectedRowSize, [1], welds.ToArray())));

        static (byte, byte[], int, int) Row(int size, int id, params (int Offset, int Value)[] fields)
        {
            var body = new byte[size];
            Synthetic.Le32(id).CopyTo(body, 0);
            foreach (var (offset, value) in fields)
                Synthetic.Le32(value).CopyTo(body, offset);
            return (4, body, 1, 8);
        }

        static (byte, byte[], int, int) Point(int id, double x)
        {
            var row = Row(32, id);
            BinaryPrimitives.WriteDoubleLittleEndian(row.Item2.AsSpan(8), x);
            return row;
        }
    }

    private static TeklaModel ReadDuplicateRows(bool duplicate)
    {
        var assemblies = new List<(byte, byte[], int, int)> { Assembly(200, "Canonical child"), Assembly(300, "Grandchild"), Assembly(100, "Root") };
        var parts = new List<(byte, byte[], int, int)> { Part(901, 5, 6), Part(201, 3, 4) };
        if (duplicate)
        {
            assemblies.Insert(0, Assembly(200, "Earlier duplicate"));
            parts.Insert(0, Part(201, 1, 2));
        }

        using var stream = new MemoryStream(Synthetic.Gzip(Synthetic.Db1TablesPayload(
            Synthetic.Db1Section(null, 4, [1]),
            Synthetic.Db1Section(1, 72, [1], Object(100, 100, 1), Object(200, 100, 1), Object(300, 200, 1),
                Object(201, 200, 2), Object(901, 0, 2)),
            Synthetic.Db1Section(2, 92, [1], assemblies.ToArray()),
            Synthetic.Db1Section(10, 64, [1], parts.ToArray()),
            Synthetic.Db1Section(13, 32, [1], Point(1, 0), Point(2, 1000), Point(3, 5000), Point(4, 7000),
                Point(5, 10000), Point(6, 11000)))));
        return Assert.IsType<Db1Document>(TdbFile.Open(stream)).ReadModel();

        static (byte, byte[], int, int) Row(int size, int id)
        {
            var body = new byte[size];
            Synthetic.Le32(id).CopyTo(body, 0);
            return (4, body, 1, 8);
        }

        static (byte, byte[], int, int) Assembly(int id, string name)
        {
            var row = Row(92, id);
            Encoding.ASCII.GetBytes(name).CopyTo(row.Item2, 20);
            return row;
        }

        static (byte, byte[], int, int) Object(int id, int parent, int type)
        {
            var row = Row(72, id);
            Synthetic.Le32(id).CopyTo(row.Item2, 4);
            Synthetic.Le32(parent).CopyTo(row.Item2, 8);
            Synthetic.Le32(type).CopyTo(row.Item2, 28);
            return row;
        }

        static (byte, byte[], int, int) Part(int id, int start, int end)
        {
            var row = Row(64, id);
            Synthetic.Le32(start).CopyTo(row.Item2, 12);
            Synthetic.Le32(end).CopyTo(row.Item2, 16);
            return row;
        }

        static (byte, byte[], int, int) Point(int id, double x)
        {
            var row = Row(32, id);
            BinaryPrimitives.WriteDoubleLittleEndian(row.Item2.AsSpan(8), x);
            return row;
        }
    }
}
