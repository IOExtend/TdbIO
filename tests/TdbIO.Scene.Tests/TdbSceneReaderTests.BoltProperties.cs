using System.Text;
using IOScene;
using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Scene.Tests;

public sealed partial class TdbSceneReaderTests
{
    [Fact]
    public void BoltDisplaysSinglePrecisionWithoutChangingMetres()
    {
        using var input = new MemoryStream(BoltPropertyDb1(1, "CAT", 17.2f, 0.1f, 1));
        var model = Assert.IsType<Db1Document>(TdbFile.Open(input)).ReadModel();
        var props = Assert.Single(TdbSceneReader.Read(model).Document.PropertySets, p => p.Key == "tekla:bolt").Properties;
        Check("nominal_diameter", 17.2f, "17.2 mm");
        Check("hole_tolerance", 0.1f, "0.1 mm");
        Check("configured_round_hole_diameter", (double)17.2f + 0.1f, "17.3 mm");

        void Check(string key, double mm, string display)
        {
            var value = Assert.Single(props, p => p.Key == $"tekla:bolt:{key}").Value;
            Assert.Equal(mm * 0.001, value.Number);
            Assert.Equal(display, value.Text);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ConnectionsKeepNumericAttributesOnTheirOwnElements(bool geometry)
    {
        using var input = new MemoryStream(ConnectionAttributesDb1("CODE"));
        var model = Assert.IsType<Db1Document>(TdbFile.Open(input)).ReadModel();
        Assert.Equal(-3.25, Assert.Single(model.Bolts).GetNumericAttribute("FACTOR"));
        Assert.Equal(0, Assert.Single(model.Welds).GetNumericAttribute("FACTOR"));
        var scene = TdbSceneReader.Read(model, new() { GenerateGeometry = geometry }).Document;
        Assert.Empty(scene.Validate());
        Check("tekla:bolt", -3.25, "-3.25");
        Check("tekla:weld", 0, "0");

        void Check(string key, double expected, string display)
        {
            var props = Assert.Single(scene.PropertySets, p => p.Key == key).Properties;
            var value = Assert.Single(props, p => p.Key == "tekla:numattr:FACTOR").Value;
            Assert.Equal(expected, value.Number);
            Assert.Null(value.Unit);
            Assert.Equal(display, value.Text);
            Assert.DoesNotContain(props, p => p.Key == "tekla:attr:FACTOR");
            if (key == "tekla:weld")
            {
                Assert.Equal("A", Assert.Single(props, p => p.Key == "tekla:attr:CODE").Value.Text);
                Assert.Equal(4, Assert.Single(props, p => p.Key == "tekla:numattr:CODE").Value.Number);
            }
            else
                Assert.DoesNotContain(props, p => p.Name == "CODE");
        }
    }

    [Fact]
    public void NumericConnectionKeyDoesNotDependOnTextHomonym()
    {
        // Same numeric row as the first test; only the text row is renamed from CODE to NOTE.
        using var input = new MemoryStream(ConnectionAttributesDb1("NOTE"));
        var model = Assert.IsType<Db1Document>(TdbFile.Open(input)).ReadModel();
        var scene = TdbSceneReader.Read(model).Document;
        var props = Assert.Single(scene.PropertySets, p => p.Key == "tekla:weld").Properties;

        Assert.Equal(4, Assert.Single(props, p => p.Key == "tekla:numattr:CODE").Value.Number);
        Assert.DoesNotContain(props, p => p.Key == "tekla:attr:CODE");
        Assert.Equal("A", Assert.Single(props, p => p.Key == "tekla:attr:NOTE").Value.Text);
    }

    private static byte[] ConnectionAttributesDb1(string textName)
    {
        static byte[] Row(int size, params int[] fields)
        {
            var bytes = new byte[size];
            for (int i = 0; i < fields.Length; i++)
                Le32(fields[i]).CopyTo(bytes, 4 * i);
            return bytes;
        }

        static byte[] Number(int id, double value, string name)
        {
            var bytes = Row(NumAttrAttrRow.ExpectedRowSize, id);
            System.Buffers.Binary.BinaryPrimitives.WriteDoubleLittleEndian(bytes.AsSpan(8), value);
            Encoding.ASCII.GetBytes(name).CopyTo(bytes, 16);
            return bytes;
        }

        var text = Row(StrAttrAttrRow.ExpectedRowSize, 61);
        Encoding.ASCII.GetBytes(textName).CopyTo(text, 8);
        text[29] = (byte)'A';
        int size = NumAttrRow.ExpectedRowSize;
        return Gzip(Db1TablesPayload(Db1Section(null, 4, [1]),
            Db1Section(BoltRow.TableKey, BoltRow.ExpectedRowSize, [1], (4, Row(BoltRow.ExpectedRowSize, 20), 1, 1)),
            Db1Section(WeldingRow.TableKey, WeldingRow.ExpectedRowSize, [1], (4, Row(WeldingRow.ExpectedRowSize, 30), 1, 1)),
            Db1Section(StrAttrAttrRow.TableKey, text.Length, [1], (4, text, 1, 1)),
            Db1Section(StrAttrRow.TableKey, StrAttrRow.ExpectedRowSize, [1],
                (4, Row(StrAttrRow.ExpectedRowSize, 62, 61, 30), 1, 1)),
            Db1Section(NumAttrAttrRow.TableKey, NumAttrAttrRow.ExpectedRowSize, [1],
                (4, Number(41, -3.25, "FACTOR"), 1, 1), (4, Number(42, 0, "FACTOR"), 2, 2),
                (4, Number(43, 4, "CODE"), 3, 3)),
            Db1Section(NumAttrRow.TableKey, size, [1],
                (4, Row(size, 51, 41, 20), 1, 1), (4, Row(size, 52, 42, 30), 2, 2),
                (4, Row(size, 53, 43, 30), 3, 3))));
    }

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
