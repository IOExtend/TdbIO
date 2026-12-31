using System.Text;
using IOScene;
using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Scene.Tests;

public sealed partial class TdbSceneReaderTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void BoltGroupExposesSavedDimensionsAndStandard(bool generateGeometry)
    {
        using var input = new MemoryStream(BoltPropertyDb1(1, "CAT-M18", 17.5f, 2.25f, 6));
        var model = Assert.IsType<Db1Document>(TdbFile.Open(input)).ReadModel();
        Assert.Equal("CAT-M18", Assert.Single(model.Bolts).StoredAttributes?.Standard);

        var result = TdbSceneReader.Read(model, new() { GenerateGeometry = generateGeometry });
        var props = Assert.Single(result.Document.PropertySets, p => p.Key == "tekla:bolt").Properties;
        Assert.Equal("CAT-M18", Assert.Single(props, p => p.Key == "tekla:bolt:standard").Value.Text);
        Assert.Equal(6, Assert.Single(props, p => p.Key == "tekla:bolt:stored_point_count").Value.Integer);
        Assert.Equal(0, Assert.Single(props, p => p.Key == "tekla:bolt:position_count").Value.Integer);
        AssertMeasurement("nominal_diameter", 0.0175, "17.5 mm");
        AssertMeasurement("hole_tolerance", 0.00225, "2.25 mm");
        AssertMeasurement("configured_round_hole_diameter", 0.01975, "19.75 mm");
        Assert.Empty(result.Document.Validate());
        Assert.Empty(result.Document.Geometries);

        void AssertMeasurement(string name, double expected, string display)
        {
            var value = Assert.Single(props, p => p.Key == $"tekla:bolt:{name}").Value;
            Assert.Equal(expected, value.Number!.Value, 12);
            Assert.Equal("m", value.Unit);
            Assert.Equal(display, value.Text);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void BoltGroupDoesNotInventPropertiesForUnresolvedAttributes(int activeRows)
    {
        using var input = new MemoryStream(BoltPropertyDb1(activeRows, "NOT-RESOLVED", 20, 2, 6));
        var model = Assert.IsType<Db1Document>(TdbFile.Open(input)).ReadModel();
        Assert.Null(Assert.Single(model.Bolts).StoredAttributes);
        var result = TdbSceneReader.Read(model);
        var props = Assert.Single(result.Document.PropertySets, p => p.Key == "tekla:bolt").Properties;
        Assert.Equal(new[] { "tekla:bolt:hole_count", "tekla:bolt:position_count", "tekla:bolt:phase" }, props.Select(p => p.Key));
        Assert.Empty(result.Document.Validate());
    }

    [Fact]
    public void BoltGroupPreservesSignedToleranceButNotInvalidDerivedDiameter()
    {
        using var input = new MemoryStream(BoltPropertyDb1(1, "", 2, -2.5f, -1));
        var model = Assert.IsType<Db1Document>(TdbFile.Open(input)).ReadModel();
        var result = TdbSceneReader.Read(model);
        var props = Assert.Single(result.Document.PropertySets, p => p.Key == "tekla:bolt").Properties;
        Assert.Equal(-0.0025, Assert.Single(props, p => p.Key == "tekla:bolt:hole_tolerance").Value.Number);
        Assert.DoesNotContain(props, p => p.Key is "tekla:bolt:configured_round_hole_diameter" or "tekla:bolt:stored_point_count" or "tekla:bolt:standard");
        Assert.Empty(result.Document.Validate());
    }

    [Fact]
    public void BoltGroupDoesNotPublishNonfiniteMeasurements()
    {
        using var input = new MemoryStream(BoltPropertyDb1(1, "CAT", float.PositiveInfinity, float.NaN, 0));
        var model = Assert.IsType<Db1Document>(TdbFile.Open(input)).ReadModel();
        var result = TdbSceneReader.Read(model);
        var props = Assert.Single(result.Document.PropertySets, p => p.Key == "tekla:bolt").Properties;
        Assert.DoesNotContain(props, p => p.Key is "tekla:bolt:nominal_diameter" or "tekla:bolt:hole_tolerance" or "tekla:bolt:configured_round_hole_diameter");
        Assert.Equal("CAT", Assert.Single(props, p => p.Key == "tekla:bolt:standard").Value.Text);
        Assert.Equal(0, Assert.Single(props, p => p.Key == "tekla:bolt:stored_point_count").Value.Integer);
        Assert.Empty(result.Document.Validate());
    }

    private static byte[] BoltPropertyDb1(int activeRows, string standard, float diameter, float tolerance, int pointCount)
    {
        var row = new byte[BoltAttrRow.ExpectedRowSize];
        Le32(45).CopyTo(row, 0);
        Le32(pointCount).CopyTo(row, 20);
        Encoding.ASCII.GetBytes(standard).CopyTo(row, 156);
        Le32(BitConverter.SingleToInt32Bits(diameter)).CopyTo(row, 252);
        Le32(BitConverter.SingleToInt32Bits(tolerance)).CopyTo(row, 256);
        return Gzip(Db1TablesPayload(Db1Section(null, 4, [1]),
            Db1Section(BoltRow.TableKey, BoltRow.ExpectedRowSize, [1], (4, Concat(Le32(20), Le32(45), new byte[16]), 1, 1)),
            Db1Section(BoltAttrRow.TableKey, BoltAttrRow.ExpectedRowSize, [1],
                Enumerable.Range(0, activeRows).Select(i => ((byte)4, row, i + 1, i + 2)).ToArray())));
    }
}
