using System.Buffers.Binary;
using TdbIO.Internal;
using TdbIO.Tests;
using Xunit;

namespace TdbIO.Scene.Tests;

public sealed class VariableReinforcementTests
{
    [Fact]
    public void AppliesLapLengthsAndAlternatesTheLateralOffsetsInTheScene()
    {
        var first = Group(1, 0, 100, 10, 120);
        var second = Group(2, 100, 200, 120, 240);
        var third = Group(3, 200, 300, 240, 340, uniform: true);
        var lap1 = Splice(11, first, second, 40);
        var lap2 = Splice(12, second, third, 60);
        first.Splices = [lap1];
        second.Splices = [lap1, lap2];
        third.Splices = [lap2];
        using var catalogInput = new MemoryStream("TEST A 8 U 8 10"u8.ToArray());
        var catalog = ReinforcementCatalog.Read(catalogInput);

        var geometry = Assert.IsType<ModelVariableReinforcementGeometry>(second.ResolveVariableBarGeometry(catalog));
        Assert.Equal(3, geometry.BarCount);
        Assert.Equal(new(new(80, 0, -10), new(230, 0, -10)), geometry.GetAxis(0));
        Assert.Equal(new(new(90, 0, -110), new(250, 0, -110)), geometry.GetAxis(1));
        Assert.Equal(new(new(100, 0, -210), new(270, 0, -210)), geometry.GetAxis(2));
        Assert.Throws<ArgumentOutOfRangeException>(() => geometry.GetAxis(3));
        Assert.Equal(new ModelVector3D(120, 0, 0), first.ResolveVariableBarGeometry(catalog)!.GetAxis(0).End);
        var uniform = Assert.IsType<ModelReinforcementBarGeometry>(third.ResolveBarGeometry(catalog));
        Assert.Equal(new ModelVector3D(170, 0, 0), uniform.Path.Vertices[0]);
        Assert.Equal(new ModelVector3D(40, 0, -200), uniform.Placement!.LastOffset);

        using var input = new MemoryStream(Synthetic.Gzip(Synthetic.Db1TablesPayload(Synthetic.Db1Section(null, 4, [1]))));
        var model = new TeklaModel(Assert.IsType<Db1Document>(TdbFile.Open(input)), Guid.Empty, [], [], [], [],
            [first, second, third, lap1, lap2])
        {
            Reinforcements = [first, second, third],
        };
        var scene = TdbSceneReader.Read(model, new TdbSceneOptions { ModelKey = "variable", ReinforcementCatalog = catalog });
        Assert.Equal(3, scene.StraightReinforcementGroupCount);
        Assert.Equal(9, scene.Document.Instances.Count);

        second.Splices = [lap1, lap1, lap2];
        Assert.Null(second.ResolveVariableBarGeometry(catalog));
        Assert.Null(third.ResolveBarGeometry(catalog));
    }

    [Fact]
    public void LeavesTheGroupUnresolvedWhenTheSpacingRulesDisagree()
    {
        var bar = Group(1, 0, 100, 0, 120, target: 140);
        Assert.Null(bar.StraightLayout);
    }

    [Fact]
    public void UsesOneAxisForAnExplicitSingletonEvenWithANonzeroStoredSpan()
    {
        var first = Group(1, 0, 100, 0, 100, uniform: true, singleton: true);
        var second = Group(2, 100, 200, 100, 200, uniform: true, singleton: true);
        var lap = Splice(11, first, second, 40);
        first.Splices = [lap];
        second.Splices = [lap];
        using var catalogInput = new MemoryStream("TEST A 8 U 8 10"u8.ToArray());
        var geometry = Assert.IsType<ModelReinforcementBarGeometry>(second.ResolveBarGeometry(ReinforcementCatalog.Read(catalogInput)));
        Assert.Equal(1, geometry.Placement!.BarCount);
        Assert.Equal(default, geometry.Placement.LastOffset);
        Assert.Equal(new ModelVector3D(80, 0, -10), geometry.Path.Vertices[0]);
        Assert.Equal(new ModelVector3D(200, 0, -10), geometry.Path.Vertices[1]);
    }

    private static ModelReinforcement Group(int id, double firstStart, double firstEnd, double lastStart, double lastEnd,
        double target = 100, bool uniform = false, bool singleton = false)
    {
        var rebar = new ModelReinforcement(default(ObjectRow) with { Id = id, Type = 47, Subtype = 1 }, 0, null, null, null)
        {
            Grade = "A",
            Size = "8",
            Hooks = [default, default],
            ReferencePath = uniform ? [new(firstStart, 0, 0), new(firstEnd, 0, 0)] :
                [new(firstStart, 0, 0), new(firstEnd, 0, 0), new(lastStart, 0, -200), new(lastEnd, 0, -200)],
            Distribution = new(singleton ? 2 : 3, [singleton ? 1 : target],
                [default, new(uniform ? lastStart - firstStart : 0, 0, -200), default, default]),
        };
        var frame = new ModelReinforcementFrame(default, new(1, 0, 0), new(0, 1, 0), new(0, 0, 1));
        if (uniform)
        {
            rebar.StraightLayout = StraightReinforcementLayoutReader.ReadSplicedUniform(rebar, frame);
            return rebar;
        }
        var settings = new byte[60];
        foreach (var (offset, value) in new[] { (8, 7), (20, 3), (24, 3), (28, 1), (40, 1), (44, 2) })
            BinaryPrimitives.WriteInt32LittleEndian(settings.AsSpan(offset), value);
        rebar.StraightLayout = StraightReinforcementLayoutReader.ReadVariable(rebar, frame,
            new(0, 4, new byte[56], 0, 0), new(0, 4, new byte[32], 0, 0), new(0, 4, settings, 0, 0));
        return rebar;
    }

    private static ModelReinforcementSplice Splice(int id, ModelReinforcement first, ModelReinforcement second, double length) =>
        new(default(ObjectRow) with { Id = id, Type = 74 }, 0, null, null)
        {
            StoredSplice = new(id, first.Id, second.Id, 0, 1, 2, length, 0, 0, 1),
            FirstReinforcement = first,
            SecondReinforcement = second,
        };
}
