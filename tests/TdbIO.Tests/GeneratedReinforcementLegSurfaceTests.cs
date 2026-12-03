using System.Text;
using Xunit;

namespace TdbIO.Tests;

public sealed class GeneratedReinforcementLegSurfaceTests
{
    [Fact]
    public void UsesTheCutOutlineAndSeparateEndInsetsWithTheSavedLastStation()
    {
        var group = CreateGroup();
        var geometry = Assert.IsType<ModelGeneratedReinforcementGeometry>(group.ResolveLegSurfaceBarGeometry(Catalog()));

        Assert.Equal(4, geometry.ActualDiameter);
        Assert.Null(geometry.TranslatedAxes);
        Assert.Equal(4, geometry.CutAxes.Count);
        var expectedStations = new double[] { 20, 35, 50, 63 };
        for (int i = 0; i < expectedStations.Length; i++)
        {
            double station = expectedStations[i];
            var axis = geometry.CutAxes[i];
            Assert.Equal(station, axis.Start.X);
            Assert.Equal(7, axis.Start.Y);
            Assert.Equal(-9 + station / 10, axis.Start.Z, 8);
            Assert.Equal(new ModelVector3D(station, 7, 8), axis.End);
        }
    }

    [Fact]
    public void RefusesUnknownAttachmentsAndExtentInconsistentWithTheSurface()
    {
        var group = CreateGroup();
        var source = group.Source!;
        var catalog = Catalog();
        Assert.Null(group.ResolveLegSurfaceBarGeometry(null));

        source.ModifierIds = [71];
        Assert.Null(group.ResolveLegSurfaceBarGeometry(catalog));
        source.ModifierIds = [];

        source.LegSurfaceIds = [13, 14];
        Assert.Null(group.ResolveLegSurfaceBarGeometry(catalog));
        source.LegSurfaceIds = [13];

        group.StoredBounds = new(new(20, 7, -9), new(63, 7, 8));
        Assert.Null(group.ResolveLegSurfaceBarGeometry(catalog));
        group.StoredBounds = new(new(20, 7, -7), new(72, 7, 8));
        Assert.Null(group.ResolveLegSurfaceBarGeometry(catalog));
    }

    private static ModelGeneratedReinforcementGroup CreateGroup()
    {
        var part = new ModelPart(2, Guid.Empty, 2, 0, 0, null, null, "", "", "", "", 1, 0, 0, "",
            new(1, 0, 0, 0), new(2, 100, 0, 0), 100, null)
        {
            LocalFrame = new(default, new(1, new(1, 0, 0), new(0, 1, 0))),
            RectangularSection = new(20, 20),
            RectangularSectionPlacement = default(ModelRectangularSectionPlacement),
        };
        var cutter = new ModelPart(3, Guid.Empty, 11, 1, 0, null, null, "", "", "", "", 1, 0, 0, "",
            null, null, 0, null)
        {
            CenteredPlateGeometry = new(10, new(0, 1, 0), CutFace(5), CutFace(15)),
        };
        part.GeometryOperations = [new(new(1, 11, part.Id, cutter.Id, "", 0), cutter)];
        var surface = new ModelRebarLegSurface(default, 0, null, null)
        {
            ParentPart = part,
            StoredPick = new(new(50, 10, 0), new(0, 1, 0)),
        };
        var source = new ModelReinforcement(default, 0, null, null, null)
        {
            LegSurfaceIds = [13],
            LegSurfaces = [surface],
            StoredSubtype9Definition = new(new(10, null, "Steel", "4", null, 0), [],
                [new ReinforcementSubtype9Element(11, 12, [new(new(0, 10, 10), 0), new(new(100, 10, 10), 0)])
                {
                    StoredSettings = new(20, 21, 22, 1, 1, [3, 0, 15]),
                }])
            {
                StoredFrame = new(default, new(1, 0, 0), new(0, 1, 0), new(0, 0, 1)),
            },
        };
        return new(default, 0, null, null)
        {
            Source = source,
            Members = [new(30, null, null), new(31, null, null), new(32, null, null), new(33, null, null)],
            StoredBounds = new(new(20, 7, -7), new(63, 7, 8)),
        };

        static ModelVector3D[] CutFace(double y) => [new(0, y, -20), new(100, y, -20), new(100, y, 0), new(0, y, -10)];
    }

    private static ReinforcementCatalog Catalog()
    {
        using var stream = new MemoryStream(Encoding.ASCII.GetBytes("Series Steel 4 main 4 4"));
        return ReinforcementCatalog.Read(stream);
    }
}
