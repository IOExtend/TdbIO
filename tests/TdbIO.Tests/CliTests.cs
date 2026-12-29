using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using TdbIO.CommandLine;
using TdbIO.Internal;
using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

/// <summary>The <c>tdbio</c> command line on synthetic files written to a temporary folder.</summary>
public sealed class CliTests : IDisposable
{
    private const string Pair = "11111111-2222-4333-8444-555555555555 66666666-7777-4888-9999-aaaaaaaaaaaa";
    private static readonly Guid A = new("0a0b0c0d-1111-4222-8333-444455556666");

    // Revealed save text with a made-up person name: it must never reach the output, in any form.
    private const string StampText = "01.02.2003;04:05:06;Someone;host";

    private readonly string _folder = Directory.CreateTempSubdirectory("tdbio-cli-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private string File(string name, byte[] data)
    {
        string path = Path.Combine(_folder, name);
        System.IO.File.WriteAllBytes(path, data);
        return path;
    }

    private static (int Exit, string Out, string Err) Run(params string[] args)
    {
        var stdout = new StringWriter();
        var stderr = new StringWriter();
        int exit = Cli.Run(args, stdout, stderr);
        return (exit, stdout.ToString(), stderr.ToString());
    }

    private static string[] Lines(string text) => text.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);

    private string Db1WithText(uint field65 = 0x0D) => File("m.db1", Gzip(Concat(
        XsteelHead(),
        IdMapBody([(1, A, 7)], field65),
        TextSectionBytes([.. ChainRows(1, 3, Ascii("Plain\ttext\\")), .. ChainRows(10, 5, HiddenSaveText(StampText))]))));

    private string Db1WithTables() => File("t.db1", Gzip(Db1TablesPayload(
        Db1Section(null, 4, [1], (0x04, Counting(4), 1, 2)),
        Db1Section(7, 8, [1, 0], (0x0C, Counting(8), -1, 3), (0x04, Counting(8, 8), 4, 5)))));

    private string Dbv() => File("d.db5", Gzip(new DbvParts { Sections = [DbvSection(4, [1], (1, Counting(4), 0x401, 0x402))] }.Build()));

    [Theory]
    [InlineData("HI", "400-15-20*300", false)]
    [InlineData("HK", "400-15-20*300-100", true)]
    [InlineData("HI", "400-299.99-20*300-20*350", false)]
    public void ExportsDoNotCountParametricOutlinesAsProxyBoxes(string prefix, string parameters, bool proxy)
    {
        string model = File("parametric.db1", ParametricProfilePartDb1(prefix, parameters));

        foreach (string format in new[] { "--ifc", "--scene-json" })
        {
            var (exit, _, err) = Run("export", model, format);
            Assert.Equal(Cli.ExitOk, exit);
            Assert.Equal(proxy, err.Contains("1 of 1 part uses rectangular proxy boxes", StringComparison.Ordinal));
        }
    }

    [Theory]
    [InlineData("D", "80", 0, false)]
    [InlineData("PD", "80*10", 0, false)]
    [InlineData("D", "80", 1, true)]
    [InlineData("D", "0.0004", 0, true)]
    [InlineData("PD", "80*0.0004", 0, true)]
    public void IfcReportsProxyOnlyWhenRoundStockCannotBeWritten(string prefix, string parameters, int depth, bool proxy)
    {
        string model = File("round.db1", ParametricProfilePartDb1(prefix, parameters, depth: depth));
        var (exit, output, err) = Run("export", model, "--ifc");
        Assert.Equal(Cli.ExitOk, exit);
        Assert.Equal(proxy, err.Contains("1 of 1 part uses rectangular proxy boxes", StringComparison.Ordinal));
        Assert.Equal(!proxy, output.Contains("IFCEXTRUDEDAREASOLID", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void IfcReportsMissingBodyInsteadOfAnUnwrittenProxy(bool toFile)
    {
        const double x = 1000.0 * (1L << 43), y = 1000.0 * (1L << 44);
        string input = File("round.db1", ParametricProfilePartDb1("D", "24",
            reference: (new(x, y, 0), new(x + 1, y + 2, 0), new(0, 0, 1))));
        string outputPath = Path.Combine(_folder, "round.ifc");
        var (exit, stdout, err) = toFile ? Run("export", input, outputPath) : Run("export", input, "--ifc");
        Assert.Equal(Cli.ExitOk, exit);
        string ifc = toFile ? System.IO.File.ReadAllText(outputPath) : stdout;
        Assert.Contains("=IFCMEMBER(", ifc, StringComparison.Ordinal);
        Assert.DoesNotContain("=IFCPRODUCTDEFINITIONSHAPE(", ifc, StringComparison.Ordinal);
        Assert.Equal("tdbio: warning: 1 of 1 part has no usable IFC geometry.", Assert.Single(Lines(err)));
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1e16, true)]
    public void IfcReportsProxyWhenTranslatedTubeWallCannotBeRepresented(double translation, bool proxy)
    {
        string model = File("round.db1", ParametricProfilePartDb1("PD", "2.4*0.4",
            reference: (new(translation, translation, 0), new(translation, translation, 100), new(1, 0, 0))));
        var (exit, output, err) = Run("export", model, "--ifc");
        Assert.Equal(Cli.ExitOk, exit);
        Assert.Equal(proxy, err.Contains("1 of 1 part uses rectangular proxy boxes", StringComparison.Ordinal));
        Assert.Equal(!proxy, output.Contains("IFCEXTRUDEDAREASOLID", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(8, true)]
    public void IfcReportsProxyOnlyWhenRectangularPlacementIsUnconfirmed(double centerZ, bool proxy)
    {
        string model = File("rectangular.db1", ParametricProfilePartDb1("PL", "90*12", depth: 0, frameZ: centerZ));
        var (exit, _, err) = Run("export", model, "--ifc");
        Assert.Equal(Cli.ExitOk, exit);
        Assert.Equal(proxy, err.Contains("1 of 1 part uses rectangular proxy boxes", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("90*0.0004")]
    [InlineData("90*0.1")]
    public void IfcReportsProxyOnlyWhenPlacedStockSurvivesItsWrittenRepresentation(string parameters)
    {
        string model = File("placed.db1", ParametricProfilePartDb1("", parameters));
        var (exit, _, err) = Run("export", model, "--ifc");
        Assert.Equal(Cli.ExitOk, exit);
        Assert.Equal(parameters == "90*0.0004",
            err.Contains("1 of 1 part uses rectangular proxy boxes", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public void IfcReportsProxyWhenEitherPlacedStockCapCollapses(bool distant, bool reverse)
    {
        string model = File("rolled.db1", RolledRectangularStockDb1(distant, reverse));
        var (exit, _, err) = Run("export", model, "--ifc");
        Assert.Equal(Cli.ExitOk, exit);
        Assert.Equal(distant, err.Contains("1 of 1 part uses rectangular proxy boxes", StringComparison.Ordinal));
    }

    [Fact]
    public void IfcReportsProxyWhenPlacedStockOutlineUnderflowsToZeroArea()
    {
        string tiny = "0." + new string('0', 162) + "1";
        string model = File("underflow.db1", ParametricProfilePartDb1("", $"{tiny}*{tiny}"));
        var (exit, stdout, err) = Run("export", model, "--ifc");
        Assert.Equal(Cli.ExitOk, exit);
        Assert.StartsWith("tdbio: warning: 1 of 1 part uses rectangular proxy boxes", Assert.Single(Lines(err)));
        Assert.Equal(8, Lines(stdout).Count(line => line.Contains("=IFCCARTESIANPOINT((", StringComparison.Ordinal) &&
            line.Contains("0.075", StringComparison.Ordinal)));
    }

    [Fact]
    public void IfcReportsMissingBodyWhenPlacedStockOverflowsAndProxyCollapses()
    {
        string height = "1" + new string('0', 308);
        string model = File("overflow.db1", ParametricProfilePartDb1("", $"{height}*90", referenceY: 1.5e308));
        var (exit, stdout, err) = Run("export", model, "--ifc");
        Assert.Equal(Cli.ExitOk, exit);
        Assert.Equal("tdbio: warning: 1 of 1 part has no usable IFC geometry.", Assert.Single(Lines(err)));
        Assert.DoesNotContain("=IFCPRODUCTDEFINITIONSHAPE(", stdout, StringComparison.Ordinal);
    }

    // Only the second reference position puts a corner of the 2e307 mm high outline past the largest finite number.
    [Theory]
    [InlineData(1.5e308, false, 14)]
    [InlineData(1.75e308, true, 0)]
    public void IfcReportsMissingBodyWhenParametricOutlineOverflowsAndProxyCollapses(double referenceY, bool missing, int faces)
    {
        string height = "2" + new string('0', 307);
        string model = File("overflow.db1", ParametricProfilePartDb1("HI", $"{height}-1-1*2",
            frameY: referenceY, referenceY: referenceY));
        var (exit, stdout, err) = Run("export", model, "--ifc");
        Assert.Equal(Cli.ExitOk, exit);
        Assert.Equal(missing ? "tdbio: warning: 1 of 1 part has no usable IFC geometry." : "", err.TrimEnd());
        Assert.Equal(faces, Lines(stdout).Count(line => line.Contains("=IFCFACEOUTERBOUND(", StringComparison.Ordinal)));
    }

    [Fact]
    public void InfoAndTablesReportTheDrawingDatabase()
    {
        string file = File("drawing.dg", Gzip(DrawingDatabaseTests.BasicPayload()));
        var info = Run("info", file, "--json");
        Assert.Equal(Cli.ExitOk, info.Exit);
        Assert.Empty(info.Err);
        using var decodedInfo = JsonDocument.Parse(info.Out);
        Assert.Equal("DrawingDatabase", decodedInfo.RootElement.GetProperty("kind").GetString());
        Assert.Equal(2, decodedInfo.RootElement.GetProperty("sections").GetInt32());

        var tables = Run("tables", file, "--json");
        Assert.Equal(Cli.ExitOk, tables.Exit);
        Assert.Empty(tables.Err);
        using var decodedTables = JsonDocument.Parse(tables.Out);
        var sections = decodedTables.RootElement.GetProperty("sections");
        Assert.Equal(2, sections.GetArrayLength());
        Assert.Equal(4, sections[0].GetProperty("rowSize").GetInt32());
        Assert.Equal(2, sections[0].GetProperty("rows").GetInt32());
        Assert.Equal(0, sections[1].GetProperty("rows").GetInt32());
    }

    [Fact]
    public void InfoShowsTrimBimObjectGuidCount()
    {
        string file = File("cache.trb", TrimBimPayload(A));
        var (exit, stdout, stderr) = Run("info", file, "--json");
        Assert.Equal(Cli.ExitOk, exit);
        Assert.Empty(stderr);
        using var json = JsonDocument.Parse(stdout);
        Assert.Equal("TrimBim", json.RootElement.GetProperty("kind").GetString());
        Assert.Equal(1, json.RootElement.GetProperty("objectGuids").GetInt32());
        Assert.False(json.RootElement.TryGetProperty("importMetadata", out _));
        Assert.False(json.RootElement.TryGetProperty("geometryLayers", out _));
    }

    [Fact]
    public void InfoCountsOlderReferenceDrawablesAndZKitGeometry()
    {
        string links = File("objects.tsfodat", Gzip(LegacyReferenceDrawableRecord(11, 5, 3, 25)));
        var linkInfo = Run("info", links, "--json");
        Assert.Equal(Cli.ExitOk, linkInfo.Exit);
        using var decodedLinks = JsonDocument.Parse(linkInfo.Out);
        Assert.Equal(1, decodedLinks.RootElement.GetProperty("drawables").GetInt32());

        string geometry = File("zkit.tsfodat", Gzip(Concat(LegacyReferenceZKitMeshRecord(11),
            LegacyReferenceZKitPathRecord(12))));
        var info = Run("info", geometry, "--json");
        Assert.Equal(Cli.ExitOk, info.Exit);
        using var decoded = JsonDocument.Parse(info.Out);
        Assert.Equal("LegacyReferenceZKit", decoded.RootElement.GetProperty("kind").GetString());
        Assert.Equal(1, decoded.RootElement.GetProperty("meshes").GetInt32());
        Assert.Equal(1, decoded.RootElement.GetProperty("lineSets").GetInt32());
        Assert.Equal(1, decoded.RootElement.GetProperty("curveSets").GetInt32());
    }

    [Fact]
    public void InfoSummarizesOlderReferenceImportDiagnostics()
    {
        string file = File("info.tsfodat", Gzip(Concat(
            LegacyReferenceRecord(1, Concat(Le32(3), Le32(0))),
            LegacyReferenceRecord(2, Concat(Le32(4), Le32(2), Le32(29), Le32(17))),
            LegacyReferenceRecord(3, Concat(Le32(6), new byte[6 * sizeof(double)])),
            LegacyReferenceRecord(4, Le32(99)),
            LegacyReferenceRecord(5, Concat(Le32(5), Le32(10), Le32(14), Le32(2), Le32(1))))));
        var info = Run("info", file, "--json");
        Assert.Equal(Cli.ExitOk, info.Exit);
        Assert.Empty(info.Err);
        using var decoded = JsonDocument.Parse(info.Out);
        var json = decoded.RootElement;
        Assert.Equal("LegacyReferenceInfo", json.GetProperty("kind").GetString());
        Assert.Equal(1, json.GetProperty("importMessages").GetInt32());
        Assert.Equal(1, json.GetProperty("classCounts").GetInt32());
        Assert.Equal(10, json.GetProperty("zKitTriangles").GetInt32());
        Assert.Equal(14, json.GetProperty("zKitFirstEdges").GetInt32());
        Assert.Equal(2, json.GetProperty("zKitSecondEdges").GetInt32());
        Assert.Equal(1, json.GetProperty("zKitLines").GetInt32());
        Assert.True(json.GetProperty("hasSavedBounds").GetBoolean());
        Assert.Equal(1, json.GetProperty("unsupportedRecords").GetInt32());
    }

    [Fact]
    public void InfoCountsLegacyReferenceSolidsAndTheirContours()
    {
        byte[] vertices = new byte[3 * 3 * sizeof(double)];
        byte[] mesh = Concat(Le32(3), Le32(1), vertices, Le32(1), Le32(3),
            Le32(0), Le32(1), Le32(2), Le32(3), Le32(2), Le32(1), Le32(0));
        string file = File("solids.tsfodat", Gzip(Concat(
            LegacyReferenceRecord(6, Concat(Le32(49), Le32(3), Le32(mesh.Length), mesh)),
            LegacyReferenceRecord(8, Concat(Le32(49), Le32(50), Le32(0))))));
        var info = Run("info", file, "--json");
        Assert.Equal(Cli.ExitOk, info.Exit);
        Assert.Empty(info.Err);
        using var decoded = JsonDocument.Parse(info.Out);
        var json = decoded.RootElement;
        Assert.Equal("LegacyReferenceSolids", json.GetProperty("kind").GetString());
        Assert.Equal(1, json.GetProperty("solids").GetInt32());
        Assert.Equal(1, json.GetProperty("solidFaces").GetInt32());
        Assert.Equal(1, json.GetProperty("solidHoleContours").GetInt32());
        Assert.Equal(1, json.GetProperty("unsupportedRecords").GetInt32());
    }

    [Fact]
    public void InfoShowsSavedLegacyReferenceLayerNames()
    {
        string file = File("layers.tsfodat", Gzip(Concat(Le32(1), Le32(22),
            Le32(7), Encoding.Unicode.GetBytes("Outline"), Le32(1))));
        var (exit, stdout, stderr) = Run("info", file, "--json");
        Assert.Equal(Cli.ExitOk, exit);
        Assert.Empty(stderr);
        using var json = JsonDocument.Parse(stdout);
        Assert.Equal("LegacyReferenceLayers", json.RootElement.GetProperty("kind").GetString());
        Assert.Equal(1, json.RootElement.GetProperty("layers").GetInt32());
        Assert.Equal("Outline", json.RootElement.GetProperty("geometryLayers")[0].GetString());
    }

    [Fact]
    public void InfoCountsOlderReferenceObjectMetadata()
    {
        var bounds = new LegacyReferenceOrientedBounds(default, new(1, 0, 0), new(0, 0, 1), default, new(1, 2, 3));
        string file = File("foreignobjects.tsfodat", Gzip(Concat(
            LegacyTypedReferenceObjectRecord(8, "0000000000000000000001", 69, 10),
            LegacyReferenceOrientedBoundsRecord(9, null, bounds, extended: true, measurements: new(3.125, new(4, 5, 6), new(7, 8, 9))))));
        var (exit, stdout, stderr) = Run("info", file, "--json");
        Assert.Equal(Cli.ExitOk, exit);
        Assert.Empty(stderr);
        using var json = JsonDocument.Parse(stdout);
        Assert.Equal("LegacyReferenceObjects", json.RootElement.GetProperty("kind").GetString());
        Assert.Equal(2, json.RootElement.GetProperty("objects").GetInt32());
        Assert.Equal(1, json.RootElement.GetProperty("ifcGlobalIds").GetInt32());
        Assert.Equal(1, json.RootElement.GetProperty("ifcTypes").GetInt32());
        Assert.Equal(1, json.RootElement.GetProperty("storeys").GetInt32());
        Assert.Equal(1, json.RootElement.GetProperty("orientedBounds").GetInt32());
        Assert.Equal(1, json.RootElement.GetProperty("objectMeasurements").GetInt32());
        Assert.Equal(1, json.RootElement.GetProperty("diagonalBounds").GetInt32());
    }

    [Fact]
    public void InfoCountsOlderReferenceRelationships()
    {
        string file = File("hierarchy.tsfodat", Gzip(Concat(
            LegacyReferenceRelationRecord(1, 2, 18, 25), LegacyReferenceRelationRecord(2, 0, 26, 25))));
        var (exit, stdout, stderr) = Run("info", file, "--json");
        Assert.Equal(Cli.ExitOk, exit);
        Assert.Empty(stderr);
        using var json = JsonDocument.Parse(stdout);
        Assert.Equal("LegacyReferenceHierarchy", json.RootElement.GetProperty("kind").GetString());
        Assert.Equal(2, json.RootElement.GetProperty("relationships").GetInt32());
    }

    [Fact]
    public void InfoCountsOlderReferenceObjectAttributes()
    {
        string file = File("attributes.tsfodat", Gzip(Concat(LegacyReferenceNameRecord(1, 25, "Post"),
            LegacyReferenceLabelRecord(2, 25, "Post", "Steel post", "Post type"),
            LegacyReferenceObjectMaterialRecord(3, 25, "Steel"), LegacyReferenceObjectMaterialRecord(4, 26, "Concrete"),
            LegacyReferencePropertySetRecord(5, 25, "Properties"),
            LegacyReferenceCalculatedGeometryRecord(6, 25, 3, 10, 1250, 0, 0, 1),
            LegacyReferenceCircularHollowExtrusionRecord(7, 25),
            LegacyReferenceCircularExtrusionRecord(8, 26),
            LegacyReferenceRectangularExtrusionRecord(9, 27),
            LegacyReferenceISectionExtrusionRecord(10, 28),
            LegacyReferenceAngleExtrusionRecord(11, 29),
            LegacyReferenceChannelExtrusionRecord(12, 30),
            LegacyReferenceCustomExtrusionRecord(13, 31),
            LegacyReferenceCoordinateReferenceRecord(14, 32, new(default, default, 1, 0, 1,
                null, null, null, null, null, null, null, 1)),
            LegacyReferenceGridAxisRecord(15, 33, "5", default, new(6000, 1000, 0)),
            LegacyReferenceIdentityAttributeRecord(16, 25, "0000000000000000000025"))));
        var (exit, stdout, stderr) = Run("info", file, "--json");
        Assert.Equal(Cli.ExitOk, exit);
        Assert.Empty(stderr);
        using var json = JsonDocument.Parse(stdout);
        Assert.Equal("LegacyReferenceAttributes", json.RootElement.GetProperty("kind").GetString());
        Assert.Equal(1, json.RootElement.GetProperty("ifcGlobalIds").GetInt32());
        Assert.Equal(1, json.RootElement.GetProperty("objectLabels").GetInt32());
        Assert.Equal(2, json.RootElement.GetProperty("materialNames").GetInt32());
        Assert.Equal(1, json.RootElement.GetProperty("propertySets").GetInt32());
        Assert.Equal(1, json.RootElement.GetProperty("calculatedGeometryValues").GetInt32());
        Assert.Equal(1, json.RootElement.GetProperty("circularHollowExtrusions").GetInt32());
        Assert.Equal(1, json.RootElement.GetProperty("circularExtrusions").GetInt32());
        Assert.Equal(1, json.RootElement.GetProperty("rectangularExtrusions").GetInt32());
        Assert.Equal(1, json.RootElement.GetProperty("iSectionExtrusions").GetInt32());
        Assert.Equal(1, json.RootElement.GetProperty("angleExtrusions").GetInt32());
        Assert.Equal(1, json.RootElement.GetProperty("channelExtrusions").GetInt32());
        Assert.Equal(1, json.RootElement.GetProperty("customExtrusions").GetInt32());
        Assert.Equal(1, json.RootElement.GetProperty("coordinateReferences").GetInt32());
        Assert.Equal(1, json.RootElement.GetProperty("gridAxes").GetInt32());
    }

    [Fact]
    public void InfoShowsSavedTrimBimGeometryLayersInOrder()
    {
        string file = File("layers.trb", TrimBimScenePayload(layers: ["Structure", "Слой 样板"], secondLayer: 1));
        var (exit, stdout, stderr) = Run("info", file, "--json");
        Assert.Equal(Cli.ExitOk, exit);
        Assert.Empty(stderr);
        using var json = JsonDocument.Parse(stdout);
        Assert.Collection(json.RootElement.GetProperty("geometryLayers").EnumerateArray(),
            item => Assert.Equal("Structure", item.GetString()),
            item => Assert.Equal("Слой 样板", item.GetString()));
    }

    [Fact]
    public void InfoShowsSavedTrimBimImportMetadata()
    {
        string file = File("import.trb", TrimBimImportPayload());
        var (exit, stdout, stderr) = Run("info", file, "--json");
        Assert.Equal(Cli.ExitOk, exit);
        Assert.Empty(stderr);
        using var json = JsonDocument.Parse(stdout);
        var entries = json.RootElement.GetProperty("importMetadata").EnumerateArray();
        Assert.Collection(entries,
            e => AssertEntry(e, "PluginName", "Probe.dll"),
            e => AssertEntry(e, "PluginVersion", "2.7 样\t"),
            e => AssertEntry(e, "TrimBimConverter", "2026.9"),
            e => AssertEntry(e, "PluginName", ""));
        var text = Run("info", file);
        Assert.Equal(Cli.ExitOk, text.Exit);
        Assert.Contains(@"PluginVersion=2.7 样\x09", text.Out);

        static void AssertEntry(JsonElement element, string name, string value)
        {
            Assert.Equal(name, element.GetProperty("name").GetString());
            Assert.Equal(value, element.GetProperty("value").GetString());
        }
    }

    [Fact]
    public void InfoReportsMalformedTrimBimImportMetadata()
    {
        string file = File("import.trb", TrimBimImportPayload(malformedName: true));
        var (exit, stdout, stderr) = Run("info", file, "--json");
        Assert.Equal(Cli.ExitInput, exit);
        Assert.Contains("offset", stderr);
        using var json = JsonDocument.Parse(stdout);
        Assert.Equal("TrimBim", json.RootElement.GetProperty("kind").GetString());
        Assert.False(json.RootElement.TryGetProperty("importMetadata", out _));
    }

    [Fact]
    public void ExportsTrimBimToSceneJsonAndHtml()
    {
        string file = File("cache.trb", TrimBimScenePayload());
        var jsonResult = Run("export", file, "--scene-json");
        Assert.Equal(Cli.ExitOk, jsonResult.Exit);
        Assert.Empty(jsonResult.Err);
        using var json = JsonDocument.Parse(jsonResult.Out);
        Assert.Equal("ioscene", json.RootElement.GetProperty("Kind").GetString());
        Assert.Equal(2, json.RootElement.GetProperty("Instances").GetArrayLength());
        Assert.Equal(24, json.RootElement.GetProperty("Geometries")[0].GetProperty("Indices").GetArrayLength());

        string htmlPath = Path.Combine(_folder, "viewer.html");
        var htmlResult = Run("export", file, htmlPath);
        Assert.Equal(Cli.ExitOk, htmlResult.Exit);
        Assert.Empty(htmlResult.Err);
        Assert.Contains("<!DOCTYPE html>", System.IO.File.ReadAllText(htmlPath), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(Cli.ExitInput, Run("export", file, "--ifc").Exit);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SceneJsonWritesInChunksToTheSuppliedOutput(bool indented)
    {
        string file = File("cache.trb", TrimBimScenePayload());
        string[] args = ["export", file, "--scene-json"];
        if (indented) args = [.. args, "--indent"];
        using var stdout = new ChunkedOutputWriter { NewLine = "\r\n" };
        using var stderr = new StringWriter();

        int exit = Cli.Run(args, stdout, stderr);

        Assert.Equal(Cli.ExitOk, exit);
        Assert.Empty(stderr.ToString());
        Assert.True(stdout.ChunkCount > 0);
        Assert.Equal(0, stdout.StringCount);
        string result = stdout.ToString();
        Assert.EndsWith("\r\n", result);
        Assert.Equal(indented, result[..^2].Contains('\n'));
        using var json = JsonDocument.Parse(result);
        Assert.Equal("ioscene", json.RootElement.GetProperty("Kind").GetString());
        Assert.Equal(2, json.RootElement.GetProperty("Instances").GetArrayLength());
    }

    [Fact]
    public void IncrementalUtf8OutputKeepsCharactersThatSpanWritersChunks()
    {
        const string text = "Aé柱😀Z";
        using var writer = new StringWriter { NewLine = "\n" };
        Output.WriteUtf8Line(writer, stream =>
        {
            foreach (byte value in Encoding.UTF8.GetBytes(text)) stream.WriteByte(value);
        });
        writer.Write("still open");

        Assert.Equal(text + "\nstill open", writer.ToString());
    }

    private sealed class ChunkedOutputWriter : StringWriter
    {
        internal int ChunkCount { get; private set; }
        internal int StringCount { get; private set; }

        public override void Write(ReadOnlySpan<char> buffer)
        {
            ChunkCount++;
            base.Write(buffer);
        }

        public override void Write(string? value)
        {
            StringCount++;
            base.Write(value);
        }
    }

    [Fact]
    public void ExportsOnlyReferencesVisibleInTheSelectedFileAndProtectsTheirCache()
    {
        string db = File("host.db1", ReferenceScenePayload());
        string refFolder = Path.Combine(_folder, "datastorage", "ref");
        Directory.CreateDirectory(refFolder);
        string cache = Path.Combine(refFolder, $"{ReferenceSceneHash}.trb");
        byte[] trb = TrimBimScenePayload();
        System.IO.File.WriteAllBytes(cache, trb);
        string settings = File("xs_user.local", Ascii($"REFE {FirstReferenceGuid:D} 1\nREFE {SecondReferenceGuid:D} 0\n"));
        var visible = Run("export", db, "--scene-json", "--reference-visibility", settings);
        Assert.Equal(Cli.ExitOk, visible.Exit);
        Assert.Empty(visible.Err);
        using var json = JsonDocument.Parse(visible.Out);
        var models = json.RootElement.GetProperty("Models");
        Assert.Equal(2, models.GetArrayLength());
        Assert.EndsWith(FirstReferenceGuid.ToString("D"), models[1].GetProperty("Key").GetString());
        var overwrite = Run("export", db, cache, "--scene-json", "--reference-models");
        Assert.Equal(Cli.ExitUsage, overwrite.Exit);
        Assert.Contains("reference cache", overwrite.Err);
        Assert.Equal(trb, System.IO.File.ReadAllBytes(cache));
    }

    [Fact]
    public void ExportsAndProtectsAnOlderReferenceCacheWhenTrimBimIsMissing()
    {
        string db = File("host.db1", ReferenceScenePayload());
        string cache = Path.Combine("RefCacheFolders", $"7_{ReferenceSceneHash}");
        Directory.CreateDirectory(Path.Combine(_folder, cache));
        File(Path.Combine(cache, "definitions.tsfodat"), Gzip(LegacyReferenceMeshRecord(18, type: 4)));
        File(Path.Combine(cache, "layers.tsfodat"), Gzip(LegacyReferenceLayerRecord(3, "Outline", 1)));
        File(Path.Combine(cache, "materials.tsfodat"), Gzip(LegacyReferenceMaterialRecord(5, [255, 255, 255, 180], texture: 6)));
        File(Path.Combine(cache, "textures.tsfodat"), Gzip(LegacyReferenceImageRecord(6,
            [0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a])));
        byte[] saved = Gzip(LegacyReferenceInstanceRecord(18, 5, 3, 25));
        string instances = File(Path.Combine(cache, "instances.tsfodat"), saved);
        byte[] foreignObjects = Gzip(LegacyReferenceObjectRecord(25, "0000000000000000000001", 18));
        string objects = File(Path.Combine(cache, "foreignobjects.tsfodat"), foreignObjects);
        byte[] relations = Gzip([]);
        string hierarchy = File(Path.Combine(cache, "hierarchy.tsfodat"), relations);
        byte[] labels = Gzip(LegacyReferenceNameRecord(1, 25, "Named reference member"));
        string attributes = File(Path.Combine(cache, "attributes.tsfodat"), labels);

        var export = Run("export", db, "--scene-json", "--reference-models");
        Assert.Equal(Cli.ExitOk, export.Exit);
        Assert.Empty(export.Err);
        using var json = JsonDocument.Parse(export.Out);
        var root = json.RootElement;
        Assert.Equal(3, root.GetProperty("Models").GetArrayLength());
        Assert.Equal(2, root.GetProperty("Instances").GetArrayLength());
        var geometry = Assert.Single(root.GetProperty("Geometries").EnumerateArray());
        Assert.Equal(24, geometry.GetProperty("Indices").GetArrayLength());
        Assert.Equal(16, geometry.GetProperty("UVs").GetArrayLength());
        Assert.Single(root.GetProperty("Textures").EnumerateArray());
        Assert.Single(root.GetProperty("Materials").EnumerateArray());
        Assert.Contains("Outline", export.Out);

        var overwrite = Run("export", db, instances, "--scene-json", "--reference-models");
        Assert.Equal(Cli.ExitUsage, overwrite.Exit);
        Assert.Contains("reference cache", overwrite.Err);
        Assert.Equal(saved, System.IO.File.ReadAllBytes(instances));

        overwrite = Run("export", db, objects, "--scene-json", "--reference-models");
        Assert.Equal(Cli.ExitUsage, overwrite.Exit);
        Assert.Contains("reference cache", overwrite.Err);
        Assert.Equal(foreignObjects, System.IO.File.ReadAllBytes(objects));

        overwrite = Run("export", db, hierarchy, "--scene-json", "--reference-models");
        Assert.Equal(Cli.ExitUsage, overwrite.Exit);
        Assert.Contains("reference cache", overwrite.Err);
        Assert.Equal(relations, System.IO.File.ReadAllBytes(hierarchy));

        var overwriteLabels = Run("export", db, attributes, "--scene-json", "--reference-models");
        Assert.Equal(Cli.ExitUsage, overwriteLabels.Exit);
        Assert.Contains("reference cache", overwriteLabels.Err);
        Assert.Equal(labels, System.IO.File.ReadAllBytes(attributes));

        Directory.CreateDirectory(Path.Combine(_folder, "RefCacheFolders", $"8_{ReferenceSceneHash}"));
        var ambiguous = Run("export", db, "--scene-json", "--reference-models");
        Assert.Contains("Several older cache folders", ambiguous.Err);
    }

    [Fact]
    public void ExportsSavedLegacyAxesAsLinesAndPointsWithAnAxisOnlyWarning()
    {
        string db = File("host.db1", ReferenceScenePayload());
        string cache = Path.Combine("RefCacheFolders", $"7_{ReferenceSceneHash}");
        Directory.CreateDirectory(Path.Combine(_folder, cache));
        File(Path.Combine(cache, "definitions.tsfodat"),
            Gzip(Concat(LegacyReferenceCurvesRecord(18), LegacyReferenceCurvesRecord(19, envelope: 0.1))));
        File(Path.Combine(cache, "layers.tsfodat"), Gzip(LegacyReferenceLayerRecord(3, "Outline", 1)));
        File(Path.Combine(cache, "materials.tsfodat"), Gzip(LegacyReferenceMaterialRecord(5, [3, 17, 31, 190])));
        File(Path.Combine(cache, "instances.tsfodat"), Gzip(Concat(
            LegacyReferenceInstanceRecord(18, 5, 3, 25), LegacyReferenceInstanceRecord(19, 5, 3, 26))));

        var export = Run("export", db, "--scene-json", "--reference-models");
        Assert.Equal(Cli.ExitOk, export.Exit);
        Assert.Contains("saved axes where surfaces are unavailable (instance count 1)", export.Err);
        using var json = JsonDocument.Parse(export.Out);
        var root = json.RootElement;
        Assert.Equal(8, root.GetProperty("Instances").GetArrayLength());
        var geometries = root.GetProperty("Geometries").EnumerateArray().ToArray();
        Assert.Equal(4, geometries.Length);
        for (int index = 0; index < geometries.Length; index += 2)
        {
            var lines = geometries[index];
            var point = geometries[index + 1];
            Assert.Equal((int)IOScene.SceneTopology.Lines, lines.GetProperty("Topology").GetInt32());
            double[] vertices = lines.GetProperty("Vertices").EnumerateArray().Select(v => v.GetDouble()).ToArray();
            Assert.Equal(new[] { 0d, 0d, 0d, 1.234567890123, 0d, 0d }, vertices[..6]);
            Assert.InRange((vertices.Length - 6) / 6, 1, 720);
            Assert.Equal(0, vertices.Length % 6);
            const double radius = 2.34567890123;
            Assert.Equal(new[] { radius, 0d, 0d }, vertices[6..9]);
            Assert.InRange(Math.Abs(vertices[^3]), 0, 1e-12);
            Assert.Equal(-radius, vertices[^2], 12);
            Assert.Equal(0d, vertices[^1]);
            for (int i = 6; i < vertices.Length; i += 6)
            {
                if (i > 6) Assert.Equal(vertices[(i - 3)..i], vertices[i..(i + 3)]);
                double x = (vertices[i] + vertices[i + 3]) * 0.5;
                double y = (vertices[i + 1] + vertices[i + 4]) * 0.5;
                Assert.InRange(radius - Math.Sqrt(x * x + y * y), 0, 0.0005);
            }
            Assert.Equal((int)IOScene.SceneTopology.Points, point.GetProperty("Topology").GetInt32());
            Assert.Equal(new[] { 3d, 4d, 5d }, point.GetProperty("Vertices").EnumerateArray().Select(v => v.GetDouble()));
        }
    }

    [Fact]
    public void AppliesSavedReferenceVisibilityToHtmlViewpoints()
    {
        byte[] hidden = ModelViewTests.ViewRow(1416, 45, "References hidden");
        byte[] shown = ModelViewTests.ViewRow(1416, 46, "References shown");
        shown[602] = 1 << 3;
        string input = File("views.db1", ReferenceScenePayload(additionalSections:
        [
            Db1Section(ModelViewRow.TableKey, hidden.Length, [1], (0x04, hidden, 1, 1), (0x04, shown, 1, 1)),
        ]));
        Directory.CreateDirectory(Path.Combine(_folder, "datastorage", "ref"));
        File(Path.Combine("datastorage", "ref", $"{ReferenceSceneHash}.trb"), TrimBimScenePayload());

        var scene = Run("export", input, "--scene-json", "--model-views", "--reference-models");
        Assert.Equal(Cli.ExitOk, scene.Exit);
        using var document = JsonDocument.Parse(scene.Out);
        var hostId = document.RootElement.GetProperty("Models")[0].GetProperty("Id").GetInt32();
        int[] linkedIndices = document.RootElement.GetProperty("Elements").EnumerateArray()
            .Select((element, index) => (ModelId: element.GetProperty("ModelId").GetInt32(), Index: index))
            .Where(element => element.ModelId != hostId)
            .Select(element => element.Index).ToArray();
        Assert.NotEmpty(linkedIndices);

        string output = Path.Combine(_folder, "views.html");
        var export = Run("export", input, output, "--model-views", "--reference-models");
        Assert.Equal(Cli.ExitOk, export.Exit);
        Assert.Empty(export.Err);
        string html = System.IO.File.ReadAllText(output);
        const string tag = "<script id=\"ioviewer-meta\" type=\"application/json\">";
        int start = html.IndexOf(tag, StringComparison.Ordinal) + tag.Length;
        int end = html.IndexOf("</script>", start, StringComparison.Ordinal);
        using var meta = JsonDocument.Parse(html[start..end]);
        var views = meta.RootElement.GetProperty("viewpoints");
        Assert.Equal(linkedIndices, views[0].GetProperty("hiddenElements").EnumerateArray().Select(index => index.GetInt32()));
        Assert.Empty(views[1].GetProperty("hiddenElements").EnumerateArray());
    }

    [Fact]
    public void ReportsModelViewPresetAsJson()
    {
        string input = File("model.mvi", Ascii("""
            encoding 1252
            v1_floor 0
            v1_name "Section"
            v1_perspective 0
            v1_depth_up 1250.5
            v1_depth_up_enable 1
            PourBreakVisibility 0
            """));

        var result = Run("info", input, "--json");
        Assert.Equal(Cli.ExitOk, result.Exit);
        using var json = JsonDocument.Parse(result.Out);
        Assert.Equal("ModelViewPreset", json.RootElement.GetProperty("kind").GetString());
        Assert.Equal("Section", json.RootElement.GetProperty("viewName").GetString());
        Assert.Equal("Orthographic", json.RootElement.GetProperty("projection").GetString());
        Assert.Equal(1250.5, json.RootElement.GetProperty("depthUp").GetDouble());
        Assert.True(json.RootElement.GetProperty("depthUpEnabled").GetBoolean());
        Assert.False(json.RootElement.GetProperty("pourBreaksVisible").GetBoolean());
    }

    [Fact]
    public void ReportsAndExportsProfileCatalogTextProperties()
    {
        string path = File("profdb.bin", Gzip(ProfileCatalogTests.CatalogWithTextProperties()));
        var info = Run("info", path, "--json", "--encoding", "cp1252");
        Assert.Equal(Cli.ExitOk, info.Exit);
        using var infoJson = JsonDocument.Parse(info.Out);
        Assert.Equal(3, infoJson.RootElement.GetProperty("textProperties").GetInt32());
        Assert.Equal(1, infoJson.RootElement.GetProperty("propertyDefinitions").GetInt32());

        var export = Run("export", path, "--encoding", "cp1252");
        Assert.Equal(Cli.ExitOk, export.Exit);
        using var data = JsonDocument.Parse(export.Out);
        Assert.Equal("Série", data.RootElement.GetProperty("textProperties")[0].GetProperty("value").GetString());
        Assert.Equal("Libellé", data.RootElement.GetProperty("propertyDefinitions")[0].GetProperty("label").GetString());
    }

    [Fact]
    public void ReportsAndExportsAMaterialCatalog()
    {
        byte[] payload = MaterialCatalogTests.Payload(MaterialCatalogTests.Grade(1, "Acier spécial"));
        string path = File("matdb.bin", Gzip(payload));
        var info = Run("info", path, "--json");
        Assert.Equal(Cli.ExitOk, info.Exit);
        using var infoJson = JsonDocument.Parse(info.Out);
        Assert.Equal("MaterialCatalog", infoJson.RootElement.GetProperty("kind").GetString());
        Assert.Equal(1, infoJson.RootElement.GetProperty("grades").GetInt32());
        Assert.Equal(0, infoJson.RootElement.GetProperty("properties").GetInt32());
        Assert.Equal(0, infoJson.RootElement.GetProperty("propertyDefinitions").GetInt32());
        Assert.Equal(0, infoJson.RootElement.GetProperty("labels").GetInt32());

        var export = Run("export", path, "--encoding", "cp1252");
        Assert.Equal(Cli.ExitOk, export.Exit);
        using var exportJson = JsonDocument.Parse(export.Out);
        var grade = exportJson.RootElement.GetProperty("grades")[0];
        Assert.Equal("Acier spécial", grade.GetProperty("name").GetString());
        Assert.Equal("Steel", grade.GetProperty("materialType").GetString());
    }

    [Fact]
    public void ReportsAndExportsNativeBoltCatalogs()
    {
        string screws = File("screwdb.db", NativeBoltCatalogTests.Catalog(116, NativeBoltCatalogTests.Element("Screw", 1, 40)));
        string assemblies = File("assdb.db", NativeBoltCatalogTests.Catalog(355, NativeBoltCatalogTests.Assembly("ASSEMBLY")));

        var info = Run("info", screws, "--json");
        Assert.Equal(Cli.ExitOk, info.Exit);
        using var infoJson = JsonDocument.Parse(info.Out);
        Assert.Equal("BoltCatalog", infoJson.RootElement.GetProperty("kind").GetString());
        Assert.Equal(1, infoJson.RootElement.GetProperty("elements").GetInt32());

        var boltExport = Run("export", screws);
        Assert.Equal(Cli.ExitOk, boltExport.Exit);
        using var boltJson = JsonDocument.Parse(boltExport.Out);
        Assert.Equal(6, boltJson.RootElement.GetProperty("elements")[0].GetProperty("parameters").GetProperty("p6").GetInt32());

        var assemblyInfo = Run("info", assemblies, "--json");
        Assert.Equal(Cli.ExitOk, assemblyInfo.Exit);
        using var assemblyInfoJson = JsonDocument.Parse(assemblyInfo.Out);
        Assert.Equal("BoltAssemblyCatalog", assemblyInfoJson.RootElement.GetProperty("kind").GetString());
        Assert.Equal(1, assemblyInfoJson.RootElement.GetProperty("assemblies").GetInt32());

        var export = Run("export", assemblies, "--encoding", "cp1252");
        Assert.Equal(Cli.ExitOk, export.Exit);
        using var exportJson = JsonDocument.Parse(export.Out);
        var row = exportJson.RootElement.GetProperty("assemblies")[0];
        Assert.Equal("Spécial", row.GetProperty("shortName").GetString());
        Assert.Equal("SCREW", row.GetProperty("screwStandard").GetString());
    }

    [Fact]
    public void ReportsSavedGridPresetValuesAsJson()
    {
        string input = File("grid.grd", Ascii("""
            dia_grid_dialog.xcoord "100 2*450"
            dia_grid_dialog.ycoord "0 250"
            dia_grid_dialog.zcoord "0 600"
            dia_grid_dialog.xtext "A B C"
            dia_grid_dialog.Magnetic 1
            dia_grid_dialog.MagneticEnabled 1
            """));

        var result = Run("info", input, "--json");

        Assert.Equal(Cli.ExitOk, result.Exit);
        Assert.Empty(result.Err);
        using var json = JsonDocument.Parse(result.Out);
        Assert.Equal("RectangularGridPreset", json.RootElement.GetProperty("kind").GetString());
        Assert.Equal("100 2*450", json.RootElement.GetProperty("coordinateX").GetString());
        Assert.Equal("A B C", json.RootElement.GetProperty("labelX").GetString());
        Assert.True(json.RootElement.GetProperty("magnetic").GetBoolean());
        Assert.True(json.RootElement.GetProperty("magneticEnabled").GetBoolean());
    }

    [Fact]
    public void ReportsRadialGridAndGridLinePresetsAsJson()
    {
        string radial = File("grid.rgrd", Ascii(AdditionalGridPresetTests.Radial));
        string line = File("grid.grdp", Ascii(AdditionalGridPresetTests.Line));

        var radialResult = Run("info", radial, "--json");
        Assert.Equal(Cli.ExitOk, radialResult.Exit);
        using var radialDoc = JsonDocument.Parse(radialResult.Out);
        Assert.Equal("RadialGridPreset", radialDoc.RootElement.GetProperty("kind").GetString());
        Assert.Equal("-25 2*15 -8", radialDoc.RootElement.GetProperty("angularCoordinates").GetString());

        var lineResult = Run("info", line, "--json");
        Assert.Equal(Cli.ExitOk, lineResult.Exit);
        using var lineDoc = JsonDocument.Parse(lineResult.Out);
        Assert.Equal("GridLinePreset", lineDoc.RootElement.GetProperty("kind").GetString());
        Assert.True(lineDoc.RootElement.GetProperty("drawingVisibility").GetBoolean());
        Assert.False(lineDoc.RootElement.GetProperty("drawingVisibilityEnabled").GetBoolean());
        Assert.Equal([100d, 125d], lineDoc.RootElement.GetProperty("leftBelow").EnumerateArray().Select(x => x.GetDouble()));
    }

    [Fact]
    public void HistoryJsonIncludesLinksAndKeepsPrivateColumnsOut()
    {
        string file = File("history.db", HistoryChangeTests.Database());
        var (exit, stdout, stderr) = Run("history", file, "--json");
        Assert.Equal(Cli.ExitOk, exit);
        Assert.Empty(stderr);
        Assert.DoesNotContain("Private test comment", stdout);
        using JsonDocument json = JsonDocument.Parse(stdout);
        var revisions = json.RootElement.GetProperty("revisions").EnumerateArray().ToArray();
        Assert.Equal(-2, revisions[0].GetProperty("storedTime").GetInt64());
        var actions = json.RootElement.GetProperty("objectActions").EnumerateArray().ToArray();
        Assert.Equal(HistoryChangeTests.ItemGuid, actions[0].GetProperty("objectGuid").GetGuid());
        Assert.Equal(3, actions[0].GetProperty("actionCode").GetInt64());
        Assert.Equal("removed", actions[0].GetProperty("actionKind").GetString());
        Assert.Equal(HistoryChangeTests.CreationTimeGuid, actions[0].GetProperty("creationTimeGuid").GetGuid());
        Assert.Equal(HistoryChangeTests.ActionTimeGuid, actions[0].GetProperty("actionTimeGuid").GetGuid());
        Assert.Equal(JsonValueKind.Null, actions[1].GetProperty("actionCode").ValueKind);
        Assert.Equal("unknown", actions[1].GetProperty("actionKind").GetString());
        Assert.Equal(JsonValueKind.Null, actions[1].GetProperty("creationTimeGuid").ValueKind);
        Assert.Equal(JsonValueKind.Null, actions[1].GetProperty("actionTimeGuid").ValueKind);

        var malformed = Run("history", File("unrelated.db", [1, 2, 3]));
        Assert.Equal(Cli.ExitInput, malformed.Exit);
        Assert.Empty(malformed.Out);
    }

    // Usage errors

    [Theory]
    [InlineData]
    [InlineData("dump", "x")]
    [InlineData("info")]
    [InlineData("info", "")]
    [InlineData("info", " ")]
    [InlineData("info", "a", "b")]
    [InlineData("info", "a", "--json", "--json")]
    [InlineData("info", "a", "--xml")]
    [InlineData("info", "a", "--encoding")]
    [InlineData("info", "a", "--encoding", "utf-16")]
    [InlineData("info", "a", "--encoding", "ascii", "--encoding", "ascii")]
    [InlineData("tables", "a", "--encoding", "ascii")]
    [InlineData("export")]
    [InlineData("export", "a", "--indent", "--indent")]
    [InlineData("export", "a", "--encoding")]
    [InlineData("export", "a", "--encoding", "utf-16")]
    [InlineData("text", "-h")]
    [InlineData("--help", "x")]
    public void UsageErrorsExitOneWithTwoLines(params string[] args)
    {
        var (exit, stdout, stderr) = Run(args);
        Assert.Equal(Cli.ExitUsage, exit);
        Assert.Equal("", stdout);
        string[] lines = Lines(stderr);
        Assert.Equal(2, lines.Length);
        Assert.StartsWith("tdbio: ", lines[0]);
        Assert.Equal("Run 'tdbio --help' for usage.", lines[1]);
    }

    [Fact]
    public void EndOfOptionsPreservesExportOptionsBeforeIt()
    {
        string input = Db1WithTables();
        string output = Path.Combine(_folder, "-converted.json");
        var expected = Run("export", input, "--indent");

        var result = Run("export", "--indent", "--", input, output);

        Assert.Equal(Cli.ExitOk, expected.Exit);
        Assert.Equal(Cli.ExitOk, result.Exit);
        Assert.Empty(result.Err);
        Assert.Equal(expected.Out.TrimEnd(), System.IO.File.ReadAllText(output).TrimEnd());
    }

    [Fact]
    public void EndOfOptionsDoesNotInterpretFollowingFileNamesAsFlags()
    {
        var result = Run("info", "--", "--json");

        Assert.Equal(Cli.ExitInput, result.Exit);
        Assert.Empty(result.Out);
        Assert.Contains("--json", result.Err, StringComparison.Ordinal);
        Assert.DoesNotContain("usage", result.Err, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("info", "--encoding", "needs a value")]
    [InlineData("export", "--profile-catalog", "needs a file path")]
    public void EndOfOptionsCannotBeConsumedAsAnOptionValue(string command, string flag, string diagnostic)
    {
        var result = Run(command, flag, "--", Db1WithTables());

        Assert.Equal(Cli.ExitUsage, result.Exit);
        Assert.Empty(result.Out);
        Assert.Contains($"Option '{flag}' {diagnostic}.", result.Err, StringComparison.Ordinal);
    }

    [Fact]
    public void ProfileCatalogAcceptsAPathStartingWithTwoHyphens()
    {
        string catalog = $"--{Path.GetFileName(_folder)}.bin";

        var result = Run("export", "--scene-json", "--profile-catalog", catalog, Db1WithTables());

        Assert.Equal(Cli.ExitInput, result.Exit);
        Assert.Empty(result.Out);
        Assert.Contains(catalog, result.Err, StringComparison.Ordinal);
    }

    [Fact]
    public void EncodingOnAFileWithoutTextValuesIsAUsageError()
    {
        var (exit, stdout, _) = Run("info", File("p.nc1", Nc1File(Nc1Rectangle())), "--encoding", "cp1251");
        Assert.Equal(Cli.ExitUsage, exit);
        Assert.Equal("", stdout);
    }

    [Fact]
    public void EncodingOnAMalformedFileIsAUsageError()
    {
        var (exit, stdout, _) = Run("info", File("broken.db1", [0x1F, 0x8B, 0x08, 0x00]), "--encoding", "cp1251");
        Assert.Equal(Cli.ExitUsage, exit);
        Assert.Equal("", stdout);
    }

    [Theory]
    [InlineData("--help")]
    [InlineData("-h")]
    public void HelpShowsUsage(string flag)
    {
        var (exit, stdout, stderr) = Run(flag);
        Assert.Equal(Cli.ExitOk, exit);
        Assert.StartsWith("Usage: tdbio info <file>", stdout);
        Assert.Equal("", stderr);
    }

    [Fact]
    public void VersionIsTheAssemblyVersion()
    {
        var (exit, stdout, _) = Run("--version");
        Assert.Equal(Cli.ExitOk, exit);
        Assert.Matches(@"^tdbio \d+\.\d+\.\d+", stdout);
    }

    // info

    private static Dictionary<string, string> Fields(string stdout) =>
        Lines(stdout).Select(l => l.Split(": ", 2)).ToDictionary(p => p[0], p => p[1]);

    [Fact]
    public void InfoOnModelDatabase()
    {
        var (exit, stdout, stderr) = Run("info", Db1WithText());
        Assert.Equal(Cli.ExitOk, exit);
        Assert.Equal("", stderr);
        var f = Fields(stdout);
        Assert.Equal("Db1", f["kind"]);
        Assert.Equal("9.99", f["version"]);
        Assert.Equal(ContainerGuidText, f["modelGuid"]);
        Assert.Equal("1", f["idMapEntries"]);
        Assert.Equal("0xD", f["idMapField65"]);
        Assert.Equal("0", f["drawings"]);
        Assert.Equal("1", f["textSections"]);
        Assert.Equal("2", f["textChains"]);
        Assert.Equal("1", f["saveStamps"]);
        Assert.Equal("2003-02-01T04:05:06", f["lastSavedAt"]);
        Assert.Equal("0", f["warnings"]);
    }

    [Fact]
    public void InfoOnOtherKinds()
    {
        string db2 = File("m.db2", Gzip(Concat(XsteelHead(0x80), Db2Record(1, 2, 3, [4, 1, 2, 3, 4, 4, 5, 6]))));
        Assert.Equal(("Db2", "2"), (Fields(Run("info", db2).Out)["kind"], Fields(Run("info", db2).Out)["rows"]));

        Assert.Equal("1", Fields(Run("info", File("guid.mapper", Gzip(GuidMapperText(Pair)))).Out)["pairs"]);

        var ranges = Fields(Run("info", File("m.idrm", Gzip(IdRangeFile(30, (10, A, 0, 20))))).Out);
        Assert.Equal(("IdRanges", "30", "1"), (ranges["kind"], ranges["next"], ranges["ranges"]));

        var dbv = Fields(Run("info", Dbv()).Out);
        Assert.Equal(("Dbv", "Abc", "2", "1", "1"), (dbv["kind"], dbv["name"], dbv["records"], dbv["sections"], dbv["rows"]));

        var nc1 = Fields(Run("info", File("p.nc1", Nc1File(Nc1Rectangle()))).Out);
        Assert.Equal(("Nc1", "ST,AK,EN", "A1", "GRADE-X", "3", "PL12", "100"),
            (nc1["kind"], nc1["blocks"], nc1["mark"], nc1["material"], nc1["quantity"], nc1["profile"], nc1["length"]));

        var tpl = Fields(Run("info", File("a.tpl", Ascii(Template))).Out);
        Assert.Equal(("Template", "ascii", "template", "_tmp_0", "TEXTUAL", "2.5", "3", "2"),
            (tpl["kind"], tpl["encoding"], tpl["rootKeyword"], tpl["instance"], tpl["type"], tpl["version"], tpl["blocks"], tpl["maxDepth"]));

        var xsr = Fields(Run("info", File("r.xsr", Ascii("  a\r\n\f  b\r\n"))).Out);
        Assert.Equal(("Report", "ascii", "2", "1", "true"), (xsr["kind"], xsr["encoding"], xsr["lines"], xsr["pages"], xsr["endsWithLineBreak"]));
    }

    [Fact]
    public void InfoOnHistoryWarnsAboutTheLength()
    {
        var (exit, stdout, stderr) = Run("info", File("history.db", SqliteHead(512, 3)));
        Assert.Equal(Cli.ExitOk, exit);
        var f = Fields(stdout);
        Assert.Equal(("History", "512", "3", "100", "1"), (f["kind"], f["pageSize"], f["pageCount"], f["length"], f["warnings"]));
        Assert.StartsWith("tdbio: warning: ", Assert.Single(Lines(stderr)));
    }

    [Fact]
    public void ForcedEncodingIsUsed()
    {
        var f = Fields(Run("info", File("r.xsr", Ascii("  a\r\n")), "--encoding", "cp1252").Out);
        Assert.Equal("windows-1252", f["encoding"]);
    }

    [Fact]
    public void ForcedEncodingThatDoesNotFitIsAnInputError()
    {
        var (exit, stdout, stderr) = Run("info", File("r.xsr", [0x20, 0xC3, 0x0D, 0x0A]), "--encoding", "ascii");
        Assert.Equal(Cli.ExitInput, exit);
        Assert.Equal("", stdout);
        Assert.Contains("at offset 0x1", Assert.Single(Lines(stderr)));
    }

    [Fact]
    public void ForcedUtf8DropsTheByteOrderMark()
    {
        var (exit, stdout, _) = Run("info", File("t.tpl", Synthetic.Concat([0xEF, 0xBB, 0xBF], Ascii("template {\r\n};\r\n"))),
            "--encoding", "utf-8");
        Assert.Equal(0, exit);
        Assert.Equal("utf-8", Fields(stdout)["encoding"]);
    }

    [Fact]
    public void WarningsGoToStderrAndKeepExitZero()
    {
        var (exit, stdout, stderr) = Run("info", Db1WithText(field65: 0x99));
        Assert.Equal(Cli.ExitOk, exit);
        Assert.Equal("1", Fields(stdout)["warnings"]);
        Assert.StartsWith("tdbio: warning: ", Assert.Single(Lines(stderr)));
    }

    [Fact]
    public void InfoJsonParsesAndHoldsWarnings()
    {
        string path = Db1WithText(field65: 0x99);
        var (exit, stdout, _) = Run("info", path, "--json");
        Assert.Equal(Cli.ExitOk, exit);
        using var json = JsonDocument.Parse(stdout);
        var root = json.RootElement;
        Assert.Equal("Db1", root.GetProperty("kind").GetString());
        Assert.Equal(0x99, root.GetProperty("idMapField65").GetInt32());
        Assert.Equal(1, root.GetProperty("idMapEntries").GetInt32());
        Assert.Equal("2003-02-01T04:05:06", root.GetProperty("lastSavedAt").GetString());
        Assert.Equal(1, root.GetProperty("warnings").GetArrayLength());
        Assert.DoesNotContain(_folder.Replace(@"\", @"\\"), stdout);
        Assert.DoesNotContain("m.db1", stdout);
    }

    // drawings

    private static byte[] DrawingRowBody()
    {
        var body = new byte[DrawingRow.ExpectedRowSize];
        BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(0), 1001);
        BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(4), 34);
        Encoding.ASCII.GetBytes("Mark [1]").CopyTo(body.AsSpan(8));
        BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(88), 1000000001);
        Encoding.ASCII.GetBytes("D00000000-0000-0000-0000-000000000000.dg").CopyTo(body.AsSpan(100));
        Encoding.ASCII.GetBytes("Made-up type").CopyTo(body.AsSpan(144));
        return body;
    }

    private string Db1WithDrawings() => File("d.db1", Gzip(Db1TablesPayload(
        Db1Section(null, 4, [1], (0x04, Counting(4), 1, 2)),
        Db1Section(27, 256, [1], (0x04, DrawingRowBody(), 1, 2)))));

    [Fact]
    public void InfoCountsTheDrawingsOfTheDrawingTable()
    {
        var (exit, stdout, stderr) = Run("info", Db1WithDrawings());
        Assert.Equal(Cli.ExitOk, exit);
        Assert.Empty(stderr);
        Assert.Equal("1", Fields(stdout)["drawings"]);

        var (jsonExit, jsonOut, _) = Run("info", Db1WithDrawings(), "--json");
        Assert.Equal(Cli.ExitOk, jsonExit);
        using var json = JsonDocument.Parse(jsonOut);
        Assert.Equal(1, json.RootElement.GetProperty("drawings").GetInt32());

        // A file without the drawing table reports none.
        var (_, without, _) = Run("info", Db1WithTables());
        Assert.Equal("0", Fields(without)["drawings"]);
    }

    [Fact]
    public void InfoOnUnreadableTablesWarnsAndLeavesOutDrawings()
    {
        // A good drawing table before a section with a damaged closer: the drawings are not counted, a warning says
        // why, and the exit code stays 0.
        byte[] broken = Db1Section(99, 4, [1], (0x04, Counting(4), 1, 2));
        broken[^1] ^= 0xFF;
        string path = File("broken_tables.db1", Gzip(Db1TablesPayload(
            Db1Section(null, 4, [1]), Db1Section(27, 256, [1], (0x04, DrawingRowBody(), 1, 2)), broken)));

        var (exit, stdout, stderr) = Run("info", path);
        Assert.Equal(Cli.ExitOk, exit);
        var f = Fields(stdout);
        Assert.False(f.ContainsKey("drawings"));
        Assert.Equal("0", f["textSections"]);
        Assert.Equal("1", f["warnings"]);
        string warning = Assert.Single(Lines(stderr));
        Assert.StartsWith("tdbio: warning: drawings are not counted: ", warning);
        Assert.Contains("closer", warning);

        var (jsonExit, jsonOut, _) = Run("info", path, "--json");
        Assert.Equal(Cli.ExitOk, jsonExit);
        using var json = JsonDocument.Parse(jsonOut);
        Assert.False(json.RootElement.TryGetProperty("drawings", out _));
        var listed = Assert.Single(json.RootElement.GetProperty("warnings").EnumerateArray());
        Assert.Equal(warning["tdbio: warning: ".Length..], listed.GetString());
    }

    [Fact]
    public void InfoWarnsWhenTheTextOfADrawingDoesNotDecode()
    {
        byte[] body = DrawingRowBody();
        body[8] = 0xC0;
        string path = File("text.db1", Gzip(Db1TablesPayload(
            Db1Section(null, 4, [1]), Db1Section(27, 256, [1], (0x04, body, 1, 2)))));

        var (exit, stdout, stderr) = Run("info", path, "--encoding", "ascii");

        Assert.Equal(Cli.ExitOk, exit);
        Assert.False(Fields(stdout).ContainsKey("drawings"));
        Assert.StartsWith("tdbio: warning: drawings are not counted: ", Assert.Single(Lines(stderr)));
    }

    // tables

    [Fact]
    public void TablesOnModelDatabase()
    {
        var (exit, stdout, _) = Run("tables", Db1WithTables());
        Assert.Equal(Cli.ExitOk, exit);
        string[] lines = Lines(stdout);
        Assert.Equal("ordinal\toffset\tkey\trowSize\tdescriptors\trows\tend", lines[0]);
        Assert.Equal(3, lines.Length);
        string[] plain = lines[1].Split('\t');
        Assert.Equal(("0", "-", "4", "1", "1"), (plain[0], plain[2], plain[3], plain[4], plain[5]));
        Assert.StartsWith("0x", plain[1]);
        string[] keyed = lines[2].Split('\t');
        Assert.Equal(("1", "7", "8", "1,0", "2"), (keyed[0], keyed[2], keyed[3], keyed[4], keyed[5]));
    }

    [Fact]
    public void TablesJsonOnDbv()
    {
        var (exit, stdout, _) = Run("tables", Dbv(), "--json");
        Assert.Equal(Cli.ExitOk, exit);
        using var json = JsonDocument.Parse(stdout);
        var section = Assert.Single(json.RootElement.GetProperty("sections").EnumerateArray());
        Assert.Equal(JsonValueKind.Null, section.GetProperty("key").ValueKind);
        Assert.Equal(4, section.GetProperty("rowSize").GetInt32());
        Assert.Equal(1, section.GetProperty("rows").GetInt32());
        Assert.True(section.GetProperty("end").GetInt64() > section.GetProperty("offset").GetInt64());
        Assert.Equal(0, json.RootElement.GetProperty("warnings").GetArrayLength());
    }

    // text

    [Fact]
    public void TextShowsOpenTextEscapedAndOnlyTheDateOfSaveStamps()
    {
        var (exit, stdout, _) = Run("text", Db1WithText());
        Assert.Equal(Cli.ExitOk, exit);
        string[] lines = Lines(stdout);
        Assert.Equal("section\theadId\trows\tlength\tstamp\tsavedAt\ttext", lines[0]);
        Assert.Equal("0\t1\t1\t11\tfalse\t-\tPlain\\ttext\\\\", lines[1]);
        string[] stamp = lines[2].Split('\t');
        Assert.Equal(("0", "10", "true", "2003-02-01T04:05:06", "-"), (stamp[0], stamp[1], stamp[4], stamp[5], stamp[6]));
        Assert.DoesNotContain("Someone", stdout);
        Assert.DoesNotContain("rabrzbF", stdout);
        Assert.DoesNotContain("Save:", stdout);
    }

    [Fact]
    public void TextJsonHidesSaveStampText()
    {
        var (exit, stdout, _) = Run("text", Db1WithText(), "--json");
        Assert.Equal(Cli.ExitOk, exit);
        using var json = JsonDocument.Parse(stdout);
        var chains = json.RootElement.GetProperty("chains").EnumerateArray().ToList();
        Assert.Equal(2, chains.Count);
        Assert.Equal(@"Plain\ttext\\", chains[0].GetProperty("text").GetString());
        Assert.Equal(JsonValueKind.Null, chains[1].GetProperty("text").ValueKind);
        Assert.Empty(json.RootElement.GetProperty("orphans").EnumerateArray());
        Assert.DoesNotContain("Someone", stdout);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PoolSaveStampOutputExposesOnlyMetadata(bool json)
    {
        byte[] payload = Db1TablesPayload(Db1Section(null, 4, [1]),
            Db1Section(50, 45, [1], PoolChain(10, HiddenSaveText(StampText))
                .Select((row, index) => ((byte)4, row, index + 1, index + 2)).ToArray()));
        string path = File("pool.db1", Gzip(payload));
        string[] args = json ? ["text", path, "--pool-save-stamps", "--json"] : ["text", path, "--pool-save-stamps"];
        var (exit, stdout, stderr) = Run(args);
        Assert.Equal(Cli.ExitOk, exit);
        Assert.Empty(stderr);
        if (json)
        {
            using var result = JsonDocument.Parse(stdout);
            var stamp = Assert.Single(result.RootElement.GetProperty("poolSaveStamps").EnumerateArray());
            Assert.Equal(["headId", "offset", "savedAt"], stamp.EnumerateObject().Select(field => field.Name));
            Assert.Equal(10, stamp.GetProperty("headId").GetInt32());
            Assert.Equal("2003-02-01T04:05:06", stamp.GetProperty("savedAt").GetString());
        }
        else
        {
            string[] lines = Lines(stdout);
            Assert.Equal("headId\toffset\tsavedAt", lines[0]);
            Assert.Equal("2003-02-01T04:05:06", lines[1].Split('\t')[2]);
        }
        Assert.DoesNotContain("Someone", stdout);
        Assert.DoesNotContain("Save:", stdout);
    }

    [Fact]
    public void OrphanRowsArePrinted()
    {
        byte[] section = TextSectionBytes([.. ChainRows(1, 3, Ascii("x")), TextRow(9, 0, 0xFFFFFFFF, Ascii("y"))]);
        var (exit, stdout, _) = Run("text", File("o.db1", Gzip(Concat(XsteelHead(), IdMapBody([]), section))));
        Assert.Equal(Cli.ExitOk, exit);
        Assert.Equal("0\t-\torphan\t9", Lines(stdout)[^1]);
    }

    [Fact]
    public void BytesAreEscaped() =>
        Assert.Equal(@"a\\\t\n\x00\x7F\xC3\x0D~", Output.EscapeBytes([(byte)'a', (byte)'\\', 9, 10, 0, 0x7F, 0xC3, 13, (byte)'~']));

    // Input errors

    [Fact]
    public void MissingFileIsAnInputError() => AssertInputError("info", Path.Combine(_folder, "none.db1"));

    [Fact]
    public void UnsupportedDrawingVersionIsAnInputError() =>
        AssertInputError("info", File("x.dg", Gzip(XsteelHead(0x20))));

    [Fact]
    public void DrawingInfoReportsTheHeaderAndContentLength()
    {
        string path = File("drawing.dg", Gzip(DrawingPayload()));
        var (exit, stdout, stderr) = Run("info", path);
        Assert.Equal(Cli.ExitOk, exit);
        Assert.Empty(stderr);
        Assert.Equal(["kind: Drawing", "version: 9.52", "headerEntries: 2", "contentOffset: 26",
            "contentLength: 3", "warnings: 0"], Lines(stdout));

        var (jsonExit, json, jsonError) = Run("info", path, "--json");
        Assert.Equal(Cli.ExitOk, jsonExit);
        Assert.Empty(jsonError);
        using var output = JsonDocument.Parse(json);
        Assert.Equal("Drawing", output.RootElement.GetProperty("kind").GetString());
        Assert.Equal("9.52", output.RootElement.GetProperty("version").GetString());
        Assert.Equal(2, output.RootElement.GetProperty("headerEntries").GetInt32());
        Assert.Equal(26, output.RootElement.GetProperty("contentOffset").GetInt32());
        Assert.Equal(3, output.RootElement.GetProperty("contentLength").GetInt32());
    }

    [Fact]
    public void LayoutInfoReportsItsVersionAndHeader()
    {
        string path = File("sheet-layout.lay", DrawingLayoutPayload("9.52"));
        var (exit, json, stderr) = Run("info", path, "--json");
        Assert.Equal(Cli.ExitOk, exit);
        Assert.Empty(stderr);
        using var output = JsonDocument.Parse(json);
        Assert.Equal("DrawingLayout", output.RootElement.GetProperty("kind").GetString());
        Assert.Equal("9.52", output.RootElement.GetProperty("version").GetString());
        Assert.Equal(3, output.RootElement.GetProperty("headerEntries").GetInt32());
        Assert.Equal(30, output.RootElement.GetProperty("contentOffset").GetInt32());
    }

    [Fact]
    public void SnapshotInfoReportsItsStoredHeader()
    {
        byte[] bytes = DrawingSnapshotPayload();
        string path = File("sheet.dg.dpm", bytes);
        var (exit, json, stderr) = Run("info", path, "--json");
        Assert.Equal(Cli.ExitOk, exit);
        Assert.Empty(stderr);
        using var output = JsonDocument.Parse(json);
        Assert.Equal("DrawingSnapshot", output.RootElement.GetProperty("kind").GetString());
        Assert.Equal("Test sheet", output.RootElement.GetProperty("title").GetString());
        Assert.Equal(620.5, output.RootElement.GetProperty("width").GetDouble());
        Assert.Equal(475.25, output.RootElement.GetProperty("height").GetDouble());
        Assert.Equal(73, output.RootElement.GetProperty("firstViewId").GetInt32());
        Assert.Equal(144, output.RootElement.GetProperty("contentOffset").GetInt32());
        Assert.Equal(bytes.Length - 144, output.RootElement.GetProperty("contentLength").GetInt32());
    }

    [Fact]
    public void ShapeGeometrySupportsInfoAndNativeExport()
    {
        string path = File("shape.tez", Gzip(Ascii(ShapeDocumentTests.Geometry)));
        var (infoExit, info, infoError) = Run("info", path, "--json");
        Assert.Equal(Cli.ExitOk, infoExit);
        Assert.Empty(infoError);
        using var header = JsonDocument.Parse(info);
        Assert.Equal("ShapeGeometry", header.RootElement.GetProperty("kind").GetString());
        Assert.Equal(6, header.RootElement.GetProperty("points").GetInt32());
        var (exportExit, json, exportError) = Run("export", path);
        Assert.Equal(Cli.ExitOk, exportExit);
        Assert.Empty(exportError);
        using var mesh = JsonDocument.Parse(json);
        Assert.Equal("VisibleEdge", mesh.RootElement.GetProperty("edges")[0].GetProperty("edgeType").GetString());
    }

    [Fact]
    public void LegacyShapeDefinitionSupportsInfoAndNativeExport()
    {
        string path = File("definition.xml", Ascii(ShapeDocumentTests.LegacyDefinition));
        var info = Run("info", path, "--json");
        Assert.Equal(Cli.ExitOk, info.Exit);
        using var metadata = JsonDocument.Parse(info.Out);
        Assert.Equal("ShapeDefinition", metadata.RootElement.GetProperty("kind").GetString());
        Assert.True(metadata.RootElement.GetProperty("isSolid").GetBoolean());

        var export = Run("export", path);
        Assert.Equal(Cli.ExitOk, export.Exit);
        using var document = JsonDocument.Parse(export.Out);
        Assert.Equal(1000, document.RootElement.GetProperty("coordinateSystem")
            .GetProperty("axisX").GetProperty("x").GetDouble());
    }

    [Fact]
    public void TablesOnDrawingIsAnInputError() => AssertInputError("tables", File("x.dg", Gzip(DrawingPayload())));

    [Fact]
    public void TablesOnDstvIsAnInputError() => AssertInputError("tables", File("p.nc1", Nc1File(Nc1Rectangle())));

    [Fact]
    public void TextOnDbvIsAnInputError() => AssertInputError("text", Dbv());

    [Fact]
    public void UnknownFileIsAnInputError() => AssertInputError("info", File("x.bin", Ascii("hello")));

    [Fact]
    public void CutGzipIsAnInputError()
    {
        byte[] gz = Gzip(Concat(XsteelHead(), IdMapBody([])));
        AssertInputError("info", File("cut.db1", gz[..^3]));
    }

    [Fact]
    public void MalformedDstvIsAnInputError() => AssertInputError("info", File("bad.nc1", Ascii("ST\r\nAK\r\n")));

    [Fact]
    public void InfoReportsBothDstvLengthsInFileOrder()
    {
        string[] fields = [.. Nc1Fields];
        fields[8] = "100  98.5";
        var data = Nc1([.. Nc1Header(fields), .. Nc1Rectangle(), "EN"]);

        var (exit, stdout, _) = Run("info", File("p.nc1", data));
        Assert.Equal(0, exit);
        var values = Fields(stdout);
        Assert.Equal("100", values["length"]);
        Assert.Equal("98.5", values["secondaryLength"]);
    }

    [Fact]
    public void BrokenTablesAreAnInputErrorWithNoOutput() =>
        AssertInputError("tables", File("m.db1", Gzip(Concat(XsteelHead(), IdMapBody([])))));

    [Fact]
    public void BrokenTextSectionInInfoPrintsHeaderAndReportsError()
    {
        var brokenText = Concat(TextSectionSignature, TextRow(1, 9, 1, []), [0], TextSectionCloser);
        byte[] payload = Concat(XsteelHead(), IdMapBody([]), brokenText);
        string file = File("broken_text.db1", Gzip(payload));
        var (exit, stdout, stderr) = Run("info", file);
        Assert.Equal(Cli.ExitInput, exit);
        var f = Fields(stdout);
        Assert.Equal("Db1", f["kind"]);
        Assert.Equal("9.99", f["version"]);
        Assert.Equal("0", f["idMapEntries"]);
        Assert.False(f.ContainsKey("textSections"));
        Assert.StartsWith("tdbio: ", Assert.Single(Lines(stderr)));
    }

    [Fact]
    public void BrokenTextSectionInJsonInfoPrintsHeaderAndReportsError()
    {
        var brokenText = Concat(TextSectionSignature, TextRow(1, 9, 1, []), [0], TextSectionCloser);
        byte[] payload = Concat(XsteelHead(), IdMapBody([]), brokenText);
        string file = File("broken_text_json.db1", Gzip(payload));
        var (exit, stdout, stderr) = Run("info", file, "--json");
        Assert.Equal(Cli.ExitInput, exit);
        using var json = JsonDocument.Parse(stdout);
        Assert.Equal("Db1", json.RootElement.GetProperty("kind").GetString());
        Assert.Equal("9.99", json.RootElement.GetProperty("version").GetString());
        Assert.False(json.RootElement.TryGetProperty("textSections", out _));
        Assert.StartsWith("tdbio: ", Assert.Single(Lines(stderr)));
    }

    [Fact]
    public void ExportOnDbvIsAnInputError() => AssertInputError("export", Dbv());

    [Fact]
    public void ExportWritesSnapshotJsonToStdoutAndFileWithExplicitEncoding()
    {
        byte[] text = Concat([5], new byte[28], [1, 0xe9, 0]);
        byte[] record = GraphicObject(42, 10, Concat([1], new byte[7], text));
        string path = File("view.dg.dpm", SnapshotWithViews(0x78, ViewHeader(121, 101, 4, 8, 20, 1), record));

        var (exit, stdout, stderr) = Run("export", path, "--encoding", "cp1252", "--indent");
        Assert.Equal(Cli.ExitOk, exit);
        Assert.Empty(stderr);
        using var output = JsonDocument.Parse(stdout);
        var root = output.RootElement;
        Assert.Equal("DrawingSnapshot", root.GetProperty("kind").GetString());
        Assert.Equal("é", root.GetProperty("views")[0].GetProperty("objects")[0].GetProperty("texts")[0]
            .GetProperty("contents").GetString());

        string target = Path.Combine(_folder, "snapshot.json");
        var (fileExit, fileStdout, fileStderr) = Run("export", path, target, "--encoding", "cp1252", "--indent");
        Assert.Equal(Cli.ExitOk, fileExit);
        Assert.Empty(fileStdout);
        Assert.Empty(fileStderr);
        Assert.Equal(stdout.TrimEnd(), System.IO.File.ReadAllText(target));
    }

    [Theory]
    [InlineData("--ifc")]
    [InlineData("--html")]
    [InlineData("--scene-json")]
    public void SnapshotExportRequiresTheNativeFormat(string option)
    {
        string path = File("view.dg.dpm", SnapshotWithViews(0x78, ViewHeader(121, 101, 4, 8, 20, 0)));
        var (exit, stdout, stderr) = Run("export", path, option);
        Assert.Equal(Cli.ExitInput, exit);
        Assert.Empty(stdout);
        Assert.Contains("Drawing snapshot export supports native JSON.", stderr);
    }

    [Fact]
    public void ModelJsonIncludesProjectMetadataWhenRequested()
    {
        var phase = new byte[992];
        Le32(21).CopyTo(phase, 0);
        Le32(9).CopyTo(phase, 4);
        Ascii("Documentation").CopyTo(phase, 8);
        var project = new byte[1536];
        Ascii("Example project").CopyTo(project, 90);
        Ascii(A.ToString("D")).CopyTo(project, 1074);
        var point = new byte[928];
        Le32(31).CopyTo(point, 0);
        Ascii(A.ToString("D")).CopyTo(point, 4);
        Ascii("Reference").CopyTo(point, 82);
        BinaryPrimitives.WriteDoubleLittleEndian(point.AsSpan(872), 17.125);
        var reference = new byte[361];
        Le32(41).CopyTo(reference, 0);
        BinaryPrimitives.WriteDoubleLittleEndian(reference.AsSpan(8), 1.0);
        Ascii("reference.ifc").CopyTo(reference, 20);
        var planningTask = new byte[332];
        Le32(51).CopyTo(planningTask, 0);
        Le32(80).CopyTo(planningTask, 4);
        Ascii("Foundation work").CopyTo(planningTask, 8);
        string source = File("model.db1", Gzip(Db1TablesPayload(
            Db1Section(null, 4, [1]),
            Db1Section(null, 992, [1, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0],
                (12, phase, 4, 8), (4, phase, 9, 12)),
            Db1Section(34, 1536, [1], (4, project, 4, 8)),
            Db1Section(55, 361, [1], (4, reference, 4, 8)),
            Db1Section(87, 332, [1], (4, planningTask, 4, 8)),
            Db1Section(130, 928, [1], (4, point, 4, 8)))));

        var model = Assert.IsType<Db1Document>(TdbFile.Open(source)).ReadModel();
        Assert.Equal("Example project", model.ProjectInfo?.Name);
        Assert.Equal(9, Assert.Single(model.PhaseDefinitions).PhaseNumber);
        Assert.True(Assert.Single(model.BasePoints).IsProjectBasePoint);

        var everyday = Run("export", source);
        Assert.Equal(Cli.ExitOk, everyday.Exit);
        Assert.Equal(model.ToJson(), everyday.Out.TrimEnd());
        using var ordinary = JsonDocument.Parse(everyday.Out);
        Assert.False(ordinary.RootElement.TryGetProperty("projectInfo", out _));
        Assert.False(ordinary.RootElement.TryGetProperty("phaseDefinitions", out _));
        Assert.False(ordinary.RootElement.TryGetProperty("basePoints", out _));
        Assert.False(ordinary.RootElement.TryGetProperty("referenceModels", out _));
        Assert.False(ordinary.RootElement.TryGetProperty("planning", out _));

        var full = Run("export", source, "--project-metadata");
        Assert.Equal(Cli.ExitOk, full.Exit);
        Assert.Empty(full.Err);
        Assert.Equal(model.ToJson(indented: false, includeProjectMetadata: true), full.Out.TrimEnd());
        using var enriched = JsonDocument.Parse(full.Out);
        var root = enriched.RootElement;
        Assert.Equal(A, root.GetProperty("projectInfo").GetProperty("projectBasePointGuid").GetGuid());
        Assert.Equal(9, Assert.Single(root.GetProperty("phaseDefinitions").EnumerateArray()).GetProperty("phaseNumber").GetInt32());
        var savedPoint = Assert.Single(root.GetProperty("basePoints").EnumerateArray());
        Assert.True(savedPoint.GetProperty("isProjectBasePoint").GetBoolean());
        Assert.Equal(17.125, savedPoint.GetProperty("elevation").GetDouble());
        Assert.False(savedPoint.TryGetProperty("row", out _));
        var savedReference = Assert.Single(root.GetProperty("referenceModels").EnumerateArray());
        Assert.Equal("reference.ifc", savedReference.GetProperty("sourcePath").GetString());
        Assert.Empty(savedReference.GetProperty("revisions").EnumerateArray());
        var savedTask = Assert.Single(root.GetProperty("planning").GetProperty("tasks").EnumerateArray());
        Assert.Equal("Foundation work", savedTask.GetProperty("name").GetString());

        using var stream = new MemoryStream();
        using var writer = new Utf8JsonWriter(stream);
        model.WriteJson(writer, includeProjectMetadata: true);
        writer.Flush();
        Assert.Equal(full.Out.TrimEnd(), Encoding.UTF8.GetString(stream.ToArray()));
        string output = Path.Combine(_folder, "with-project-metadata.json");
        Assert.Equal(Cli.ExitOk, Run("export", source, output, "--project-metadata").Exit);
        Assert.Equal(full.Out.TrimEnd(), System.IO.File.ReadAllText(output));
    }

    [Theory]
    [InlineData("--scene-json")]
    [InlineData("--ifc")]
    [InlineData("--html")]
    [InlineData("out.scene.json")]
    public void ProjectMetadataOptionRequiresNativeModelJson(string other)
    {
        var (exit, stdout, stderr) = Run("export", Db1WithTables(), other, "--project-metadata");
        Assert.Equal(Cli.ExitUsage, exit);
        Assert.Empty(stdout);
        Assert.Contains("Option '--project-metadata' applies to native model JSON.", stderr);
    }

    [Fact]
    public void ProjectMetadataOptionRequiresAModelDatabase()
    {
        string source = File("view.dg.dpm", SnapshotWithViews(0x78, ViewHeader(121, 101, 4, 8, 20, 0)));
        var (exit, stdout, stderr) = Run("export", source, "--project-metadata");
        Assert.Equal(Cli.ExitUsage, exit);
        Assert.Empty(stdout);
        Assert.Contains("Option '--project-metadata' applies to native model JSON.", stderr);
    }

    [Fact]
    public void SnapshotExportPreservesDestinationWhenALaterViewIsTruncated()
    {
        string path = File("view.dg.dpm", SnapshotWithViews(0x78, ViewHeader(121, 101, 4, 8, 20, 1),
            GraphicObject(42, 10, new byte[8]), [6]));
        string target = File("snapshot.json", Ascii("previous"));

        var (exit, stdout, stderr) = Run("export", path, target);
        Assert.Equal(Cli.ExitInput, exit);
        Assert.Empty(stdout);
        Assert.Contains("drawing snapshot view header", stderr);
        Assert.Equal("previous", System.IO.File.ReadAllText(target));

        var (stdoutExit, output, _) = Run("export", path);
        Assert.Equal(Cli.ExitInput, stdoutExit);
        Assert.Empty(output);
    }

    [Fact]
    public void ExportOutputsJsonForDb1()
    {
        var (exit, stdout, stderr) = Run("export", Db1WithTables(), "--indent");
        Assert.Equal(Cli.ExitOk, exit);
        Assert.Equal("", stderr);
        using var json = JsonDocument.Parse(stdout);
        var root = json.RootElement;
        Assert.True(root.TryGetProperty("modelGuid", out _));
        Assert.True(root.TryGetProperty("assemblies", out _));
        Assert.True(root.TryGetProperty("parts", out _));
        Assert.True(root.TryGetProperty("counts", out _));
    }

    [Fact]
    public void ExportOnModelWithNonFiniteNumberReturnsExitInput()
    {
        var partBytes = new byte[PartRow.ExpectedRowSize];
        BinaryPrimitives.WriteInt32LittleEndian(partBytes.AsSpan(0), 101);
        BinaryPrimitives.WriteDoubleLittleEndian(partBytes.AsSpan(56), double.NaN);

        var objBytes = new byte[ObjectRow.ExpectedRowSize];
        BinaryPrimitives.WriteInt32LittleEndian(objBytes.AsSpan(0), 101);
        BinaryPrimitives.WriteInt32LittleEndian(objBytes.AsSpan(28), 1); // Type = 1 (Part)

        byte[] unkeyedSec = Db1Section(null, 4, [1], (0x04, Counting(4), 1, 2));
        byte[] objSec = Db1Section(ObjectRow.TableKey, ObjectRow.ExpectedRowSize, [1], (0x04, objBytes, 1, 2));
        byte[] partSec = Db1Section(PartRow.TableKey, PartRow.ExpectedRowSize, [1], (0x04, partBytes, 1, 2));

        string nanFile = File("nan.db1", Gzip(Db1TablesPayload(unkeyedSec, objSec, partSec)));

        var (exit, stdout, stderr) = Run("export", nanFile);
        Assert.Equal(Cli.ExitInput, exit);
        Assert.Contains("Non-finite number NaN in 'length'", stderr);
        Assert.Contains("0x152", stderr);

        // Finite counterpart succeeds
        var finitePartBytes = (byte[])partBytes.Clone();
        BinaryPrimitives.WriteDoubleLittleEndian(finitePartBytes.AsSpan(56), 1000.0);
        byte[] finitePartSec = Db1Section(PartRow.TableKey, PartRow.ExpectedRowSize, [1], (0x04, finitePartBytes, 1, 2));
        string okFile = File("ok.db1", Gzip(Db1TablesPayload(unkeyedSec, objSec, finitePartSec)));

        var (okExit, okStdout, okStderr) = Run("export", okFile);
        Assert.Equal(Cli.ExitOk, okExit);
        Assert.Empty(okStderr);
        using var json = JsonDocument.Parse(okStdout);
        Assert.Equal(1000.0, json.RootElement.GetProperty("parts")[0].GetProperty("length").GetDouble());
    }

    [Fact]
    public void Export_ToIfcHtmlAndSceneJson_Succeeds()
    {
        var objBytes = new byte[ObjectRow.ExpectedRowSize];
        BinaryPrimitives.WriteInt32LittleEndian(objBytes.AsSpan(0), 101);
        BinaryPrimitives.WriteInt32LittleEndian(objBytes.AsSpan(28), 1); // Part

        var partBytes = new byte[PartRow.ExpectedRowSize];
        BinaryPrimitives.WriteInt32LittleEndian(partBytes.AsSpan(0), 101);
        BinaryPrimitives.WriteDoubleLittleEndian(partBytes.AsSpan(56), 1000.0);

        byte[] unkeyedSec = Db1Section(null, 4, [1], (0x04, Counting(4), 1, 2));
        byte[] objSec = Db1Section(ObjectRow.TableKey, ObjectRow.ExpectedRowSize, [1], (0x04, objBytes, 1, 2));
        byte[] partSec = Db1Section(PartRow.TableKey, PartRow.ExpectedRowSize, [1], (0x04, partBytes, 1, 2));

        string okFile = File("export_test.db1", Gzip(Db1TablesPayload(unkeyedSec, objSec, partSec)));

        // 1. Export to IFC file
        string ifcOut = Path.Combine(_folder, "model.ifc");
        var (ifcExit, _, ifcErr) = Run("export", okFile, ifcOut);
        Assert.Equal(Cli.ExitOk, ifcExit);
        Assert.Equal("tdbio: warning: 1 of 1 part has no usable IFC geometry.", Assert.Single(Lines(ifcErr)));
        Assert.True(System.IO.File.Exists(ifcOut));
        Assert.Contains("ISO-10303-21;", System.IO.File.ReadAllText(ifcOut));

        // 2. Export to HTML viewer file: the part has no endpoints, so the scene conversion warns on standard error
        string htmlOut = Path.Combine(_folder, "model.html");
        var (htmlExit, _, htmlErr) = Run("export", okFile, htmlOut);
        Assert.Equal(Cli.ExitOk, htmlExit);
        string[] htmlWarnings = Lines(htmlErr);
        Assert.Equal(2, htmlWarnings.Length);
        Assert.StartsWith("tdbio: warning: 1 part has no usable geometry:", htmlWarnings[0]);
        Assert.StartsWith("tdbio: warning:   Part ", htmlWarnings[1]);
        Assert.True(System.IO.File.Exists(htmlOut));
        Assert.Contains("<!DOCTYPE html>", System.IO.File.ReadAllText(htmlOut));

        // 3. Export to Scene JSON file: the same warnings, and the JSON file stays free of them
        string sceneJsonOut = Path.Combine(_folder, "model.scene.json");
        var (sceneExit, _, sceneErr) = Run("export", okFile, sceneJsonOut, "--scene-json");
        Assert.Equal(Cli.ExitOk, sceneExit);
        Assert.Equal(htmlErr, sceneErr);
        Assert.True(System.IO.File.Exists(sceneJsonOut));
        string sceneJson = System.IO.File.ReadAllText(sceneJsonOut);
        Assert.Contains("\"Kind\"", sceneJson);
        Assert.DoesNotContain("tdbio: warning:", sceneJson, StringComparison.Ordinal);

        var transparent = Run("export", okFile, "--scene-json", "--transparent-parts");
        Assert.Equal(Cli.ExitOk, transparent.Exit);
        using var transparentJson = JsonDocument.Parse(transparent.Out);
        Assert.Equal(128, transparentJson.RootElement.GetProperty("Materials")[0].GetProperty("Color")[3].GetInt32());

        var unsupported = Run("export", okFile, "--ifc", "--transparent-parts");
        Assert.Equal(Cli.ExitUsage, unsupported.Exit);
        Assert.Contains("scene JSON and HTML", unsupported.Err);

        // 4. Export IFC to stdout
        var (stdoutIfcExit, stdoutIfc, stdoutIfcErr) = Run("export", okFile, "--ifc");
        Assert.Equal(Cli.ExitOk, stdoutIfcExit);
        Assert.Equal(ifcErr, stdoutIfcErr);
        Assert.StartsWith("ISO-10303-21;", stdoutIfc);
    }

    [Theory]
    [InlineData("proCLASS", true)]
    [InlineData("MATERIAL_TYPE", true)]
    [InlineData("unsupported_property", false)]
    public void ExportModelViewsWritesHtmlSectionAndSceneCamera(string filterProperty, bool supportedFilter)
    {
        bool materialFilter = filterProperty == "MATERIAL_TYPE";
        string category = materialFilter ? "TemplateCategory" : "co_part";
        string filterValue = materialFilter ? "STEEL" : "42";
        string appearanceProperty = materialFilter ? "MATERIAL_TYPE" : "proCLASS";
        string appearanceValue = materialFilter ? "CONCRETE" : "0";
        var body = new byte[1416];
        BinaryPrimitives.WriteInt32LittleEndian(body, ModelViewRow.TableKey);
        BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(4), 45);
        Ascii("Level").CopyTo(body, 640);
        Ascii("custom").CopyTo(body, ModelViewReader.RepresentationOffset);
        foreach (int offset in new[] { 64, 96, 264, 296 })
            BinaryPrimitives.WriteDoubleLittleEndian(body.AsSpan(offset), 1);
        foreach (int offset in new[] { 576, 584, 592 })
            BinaryPrimitives.WriteDoubleLittleEndian(body.AsSpan(offset), 4000);
        BinaryPrimitives.WriteDoubleLittleEndian(body.AsSpan(152), 2000);
        BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(808), 0x22);
        BinaryPrimitives.WriteDoubleLittleEndian(body.AsSpan(32), 750);
        BinaryPrimitives.WriteDoubleLittleEndian(body.AsSpan(40), 250);
        var part = new byte[PartRow.ExpectedRowSize];
        Le32(101).CopyTo(part, 0);
        Le32(102).CopyTo(part, 4);
        var attribute = new byte[PartAttrRow.ExpectedRowSize];
        Le32(102).CopyTo(attribute, 0);
        Ascii("0").CopyTo(attribute, 32);
        Ascii("Local grade").CopyTo(attribute, 268);
        var shown = (byte[])body.Clone();
        Le32(46).CopyTo(shown, 4);
        Ascii("Level with parts").CopyTo(shown, 640);
        shown[600] = 1 << 1;
        var filtered = (byte[])shown.Clone();
        Le32(47).CopyTo(filtered, 4);
        filtered.AsSpan(ModelViewReader.NameOffset, ModelViewReader.NameWidth).Clear();
        Ascii("Filtered level").CopyTo(filtered, 640);
        Ascii("custom").CopyTo(filtered, ModelViewReader.FilterOffset);
        string input = File("views.db1", Gzip(Db1TablesPayload(Db1Section(null, 4, [1]),
            Db1Section(PartRow.TableKey, part.Length, [1], (0x04, part, 1, 1)),
            Db1Section(PartAttrRow.TableKey, attribute.Length, [1], (0x04, attribute, 1, 1)),
            Db1Section(ModelViewRow.TableKey, body.Length, [1], (0x04, body, 1, 1),
                (0x04, filtered, 1, 1), (0x04, shown, 1, 1)))));
        Directory.CreateDirectory(Path.Combine(_folder, "attributes"));
        string filter = File(Path.Combine("attributes", "custom.VObjGrp"), Ascii($$"""
            TITLE_OBJECT_GROUP
            {
            Version= 1.05
            Count= 1
            SECTION_OBJECT_GROUP
            {
            0
            1
            {{category}}
            {{filterProperty}}
            {{filterProperty}}
            ==
            Equals
            {{filterValue}}
            0
            Empty
            }
            }
            """));

        File(Path.Combine("attributes", "Color group.PObjGrp"), Ascii($$"""
            TITLE_OBJECT_GROUP
            {
            Version= 1.05
            Count= 1
            SECTION_OBJECT_GROUP
            {
            0
            1
            {{category}}
            {{appearanceProperty}}
            {{appearanceProperty}}
            ==
            Equals
            {{appearanceValue}}
            0
            Empty
            }
            }
            """));
        string appearance = File(Path.Combine("attributes", "custom.rep"), Ascii("""
            REPRESENTATIONS
            {
            Version= 1.04
            Count= 3
            SECTION_UTILITY_LIMITS
            {
            0
            0
            0
            0
            }
            SECTION_OBJECT_REP
            {
            Unavailable ignored group
            112233
            -1
            }
            SECTION_OBJECT_REP_BY_ATTRIBUTE
            {
            (SETTING NOT DEFINED)
            }
            SECTION_OBJECT_REP_RGB_VALUE
            {
            255
            0
            0
            }
            SECTION_UTILITY_LIMITS
            {
            0
            0
            0
            0
            }
            SECTION_OBJECT_REP
            {
            Color group
            112233
            3
            }
            SECTION_OBJECT_REP_BY_ATTRIBUTE
            {
            (SETTING NOT DEFINED)
            }
            SECTION_OBJECT_REP_RGB_VALUE
            {
            42
            128
            200
            }
            SECTION_UTILITY_LIMITS
            {
            0
            0
            0
            0
            }
            SECTION_OBJECT_REP
            {
            All
            -2
            10
            }
            SECTION_OBJECT_REP_BY_ATTRIBUTE
            {
            (SETTING NOT DEFINED)
            }
            SECTION_OBJECT_REP_RGB_VALUE
            {
            -1
            -1
            -1
            }
            }
            """));

        string? catalog = materialFilter
            ? File("matdb.bin", Gzip(MaterialCatalogTests.Payload(MaterialCatalogTests.Grade(2, "Local grade"))))
            : null;

        var scene = Run("export", input, "--scene-json", "--model-views");
        Assert.Equal(Cli.ExitOk, scene.Exit);
        using var sceneJson = JsonDocument.Parse(scene.Out);
        Assert.Equal("Level", sceneJson.RootElement.GetProperty("Viewpoints")[0].GetProperty("Name").GetString());
        Assert.DoesNotContain("object representation", scene.Err);
        Assert.Equal([42, 128, 200, 77], sceneJson.RootElement.GetProperty("Materials")[0].GetProperty("Color")
            .EnumerateArray().Select(channel => channel.GetInt32()));

        string htmlOut = Path.Combine(_folder, "views.html");
        var export = Run("export", input, htmlOut, "--model-views");
        Assert.Equal(Cli.ExitOk, export.Exit);
        string html = System.IO.File.ReadAllText(htmlOut);
        const string tag = "<script id=\"ioviewer-meta\" type=\"application/json\">";
        int start = html.IndexOf(tag, StringComparison.Ordinal) + tag.Length;
        int end = html.IndexOf("</script>", start, StringComparison.Ordinal);
        using var meta = JsonDocument.Parse(html[start..end]);
        var saved = meta.RootElement.GetProperty("viewpoints")[0];
        Assert.Equal("Level", saved.GetProperty("name").GetString());
        Assert.Equal("perspective", saved.GetProperty("camera").GetProperty("projection").GetString());
        var box = saved.GetProperty("sections").GetProperty("box");
        Assert.Equal(1.75, box.GetProperty("min")[2].GetDouble());
        Assert.Equal(2.75, box.GetProperty("max")[2].GetDouble());
        Assert.Single(saved.GetProperty("hiddenElements").EnumerateArray());
        var views = meta.RootElement.GetProperty("viewpoints");
        Assert.Equal(supportedFilter ? 1 : 0, views[1].GetProperty("hiddenElements").GetArrayLength());
        Assert.Empty(views[2].GetProperty("hiddenElements").EnumerateArray());
        Assert.Equal(!supportedFilter, export.Err.Contains("unsupported rules", StringComparison.Ordinal));

        var collision = Run("export", input, filter, "--html", "--model-views");
        Assert.Equal(Cli.ExitUsage, collision.Exit);
        Assert.Contains("same as a model view attribute", collision.Err);

        var repCollision = Run("export", input, appearance, "--html", "--model-views");
        Assert.Equal(Cli.ExitUsage, repCollision.Exit);
        Assert.Contains("same as a model view attribute", repCollision.Err);

        if (catalog is not null)
        {
            var catalogCollision = Run("export", input, catalog, "--html", "--model-views");
            Assert.Equal(Cli.ExitUsage, catalogCollision.Exit);
            Assert.Equal(TdbFileKind.MaterialCatalog, TdbFile.DetectKind(catalog));

            string overridePath = File("override.bin",
                Gzip(MaterialCatalogTests.Payload(MaterialCatalogTests.Grade(1, "Local grade"))));
            var overridden = Run("export", input, "--scene-json", "--model-views", "--material-catalog", overridePath);
            Assert.Equal(Cli.ExitOk, overridden.Exit);
            using var overriddenJson = JsonDocument.Parse(overridden.Out);
            Assert.Equal(255, overriddenJson.RootElement.GetProperty("Materials")[0].GetProperty("Color")[3].GetInt32());
            var overrideCollision = Run("export", input, overridePath, "--html", "--material-catalog", overridePath);
            Assert.Equal(Cli.ExitUsage, overrideCollision.Exit);

            File("matdb.bin", Ascii("invalid catalog"));
            var fallback = Run("export", input, "--scene-json", "--model-views");
            Assert.Equal(Cli.ExitOk, fallback.Exit);
            Assert.Contains("material catalog could not be read", fallback.Err);
            var invalid = Run("export", input, "--scene-json", "--model-views", "--material-catalog", catalog);
            Assert.Equal(Cli.ExitInput, invalid.Exit);
        }
    }

    [Fact]
    public void SelectsTheSavedRepresentationForOneOfSeveralViews()
    {
        byte[] part = new byte[PartRow.ExpectedRowSize];
        Le32(101).CopyTo(part, 0);
        Le32(102).CopyTo(part, 4);
        byte[] attributes = new byte[PartAttrRow.ExpectedRowSize];
        Le32(102).CopyTo(attributes, 0);
        Ascii("4").CopyTo(attributes, 32);
        string input = File("views.db1", Gzip(Db1TablesPayload(Db1Section(null, 4, [1]),
            Db1Section(PartRow.TableKey, part.Length, [1], (4, part, 1, 1)),
            Db1Section(PartAttrRow.TableKey, attributes.Length, [1], (4, attributes, 1, 1)),
            Db1Section(ModelViewRow.TableKey, ModelViewReader.CurrentRowSize, [1],
                (4, View(17, "Custom", "custom"), 1, 1),
                (4, View(18, "Standard", "standard"), 1, 1)))));
        Directory.CreateDirectory(Path.Combine(_folder, "attributes"));
        string representation = File(Path.Combine("attributes", "custom.rep"), Ascii("""
            REPRESENTATIONS
            {
            Version= 1.04
            Count= 1
            SECTION_UTILITY_LIMITS
            {
            0
            0
            0
            0
            }
            SECTION_OBJECT_REP
            {
            All
            112233
            5
            }
            SECTION_OBJECT_REP_BY_ATTRIBUTE
            {
            (SETTING NOT DEFINED)
            }
            SECTION_OBJECT_REP_RGB_VALUE
            {
            33
            117
            201
            }
            }
            """));

        var all = Run("export", input, "--scene-json", "--model-views");
        Assert.Equal(Cli.ExitOk, all.Exit);
        Assert.Contains("different object representations", all.Err);
        using var allScene = JsonDocument.Parse(all.Out);
        Assert.Equal(2, allScene.RootElement.GetProperty("Viewpoints").GetArrayLength());

        var custom = Run("export", input, "--scene-json", "--model-view", "17");
        Assert.Equal(Cli.ExitOk, custom.Exit);
        Assert.DoesNotContain("object representation", custom.Err);
        using var customScene = JsonDocument.Parse(custom.Out);
        var customView = Assert.Single(customScene.RootElement.GetProperty("Viewpoints").EnumerateArray());
        Assert.Equal("17", customView.GetProperty("Id").GetString());
        Assert.Equal([33, 117, 201, 128], customScene.RootElement.GetProperty("Materials")[0].GetProperty("Color")
            .EnumerateArray().Select(value => value.GetInt32()));

        var standard = Run("export", input, "--scene-json", "--model-view", "18");
        Assert.Equal(Cli.ExitOk, standard.Exit);
        using var standardScene = JsonDocument.Parse(standard.Out);
        var standardView = Assert.Single(standardScene.RootElement.GetProperty("Viewpoints").EnumerateArray());
        Assert.Equal("18", standardView.GetProperty("Id").GetString());
        Assert.Equal(allScene.RootElement.GetProperty("Materials").GetRawText(),
            standardScene.RootElement.GetProperty("Materials").GetRawText());

        var missing = Run("export", input, "--scene-json", "--model-view", "19");
        Assert.Equal(Cli.ExitUsage, missing.Exit);
        Assert.Contains("No unique named model view", missing.Err);
        Assert.Equal(Cli.ExitUsage, Run("export", input, "--model-view", "17").Exit);
        Assert.Equal(Cli.ExitUsage, Run("export", input, "--scene-json", "--model-view", "17", "--model-views").Exit);
        Assert.Equal(Cli.ExitUsage, Run("export", input, representation, "--html", "--model-view", "17").Exit);

        string output = Path.Combine(_folder, "selected.html");
        Assert.Equal(Cli.ExitOk, Run("export", input, output, "--model-view", "17").Exit);
        const string tag = "<script id=\"ioviewer-meta\" type=\"application/json\">";
        string html = System.IO.File.ReadAllText(output);
        int start = html.IndexOf(tag, StringComparison.Ordinal) + tag.Length;
        int end = html.IndexOf("</script>", start, StringComparison.Ordinal);
        using var metadata = JsonDocument.Parse(html[start..end]);
        var viewpoint = Assert.Single(metadata.RootElement.GetProperty("viewpoints").EnumerateArray());
        Assert.Equal("Custom", viewpoint.GetProperty("name").GetString());

        static byte[] View(int id, string name, string representation)
        {
            var body = new byte[ModelViewReader.CurrentRowSize];
            Le32(ModelViewRow.TableKey).CopyTo(body, 0);
            Le32(id).CopyTo(body, 4);
            Ascii(name).CopyTo(body, ModelViewReader.NameOffset);
            Ascii(representation).CopyTo(body, ModelViewReader.RepresentationOffset);
            foreach (int offset in new[] { 64, 96, 264, 296 })
                BinaryPrimitives.WriteDoubleLittleEndian(body.AsSpan(offset), 1);
            foreach (int offset in new[] { 576, 584, 592 })
                BinaryPrimitives.WriteDoubleLittleEndian(body.AsSpan(offset), 4000);
            body[600] = 1 << 1;
            return body;
        }
    }

    [Theory]
    [InlineData("fixture.scene.json", false)]
    [InlineData("fixture.html", false)]
    [InlineData("fixture.scene.json", true)]
    [InlineData("fixture.html", true)]
    public void Export_OptionalCatalogDrawsSupportedReinforcement(string filename, bool bent)
    {
        string input = File("fixture.db1", bent ? BentReinforcementDb1() : StraightReinforcementDb1());
        string catalog = File("rebar_database.inp", Ascii("TEST GRADE SIZE U 16 20"));
        string output = Path.Combine(_folder, filename);

        var (exit, _, error) = Run("export", input, output, "--rebar-catalog", catalog);

        Assert.Equal(Cli.ExitOk, exit);
        Assert.DoesNotContain("proxy box", error);
        Assert.Contains("Reinforcing bar SIZE", System.IO.File.ReadAllText(output));
    }

    [Theory]
    [InlineData("straight")]
    [InlineData("elbow")]
    [InlineData("U")]
    public void Export_ReinforcementGroupIsPreservedAsOneObjectInHtml(string shape)
    {
        byte[] data = shape switch
        {
            "straight" => StraightReinforcementGroupDb1(3, [250, 0, 0]),
            "elbow" => ElbowReinforcementDb1(isGroup: true),
            "U" => CountedUReinforcementGroupDb1(5, inline: false),
            _ => throw new ArgumentOutOfRangeException(nameof(shape)),
        };
        string input = File("group.db1", data);
        string catalog = File("rebar_database.inp", Ascii("TEST GRADE SIZE U 16 20"));
        string output = Path.Combine(_folder, "group.html");

        var (exit, _, error) = Run("export", input, output, "--rebar-catalog", catalog);

        Assert.Equal(Cli.ExitOk, exit);
        Assert.DoesNotContain("proxy box", error);
        Assert.Contains("Reinforcement group SIZE", System.IO.File.ReadAllText(output));
    }

    [Fact]
    public void Export_AcceptsOrderedShapeFoldersAndProtectsTheFallbackFiles()
    {
        string input = File("fixture.db1", StraightReinforcementDb1());
        string model = Path.Combine(_folder, "model-shapes");
        string environment = Path.Combine(_folder, "environment-shapes");
        Directory.CreateDirectory(model);
        string meshes = Directory.CreateDirectory(Path.Combine(environment, "ShapeGeometries")).FullName;
        string mesh = Path.Combine(meshes, "e2a016f7-c480-4c34-8db9-c89d8f9b2164.xml");
        System.IO.File.WriteAllText(mesh, ShapeDocumentTests.Geometry);

        var export = Run("export", input, "--scene-json", "--shape-catalog", model, "--shape-catalog", environment);
        Assert.Equal(Cli.ExitOk, export.Exit);
        using var scene = JsonDocument.Parse(export.Out);
        Assert.Equal("ioscene", scene.RootElement.GetProperty("Kind").GetString());

        var overwrite = Run("export", input, mesh, "--scene-json", "--shape-catalog", model, "--shape-catalog", environment);
        Assert.Equal(Cli.ExitUsage, overwrite.Exit);
        Assert.Contains("same as a shape catalog file", overwrite.Err);
        Assert.Equal(ShapeDocumentTests.Geometry, System.IO.File.ReadAllText(mesh));
    }

    [Fact]
    public void Export_AcceptsShapeArchivesAndProtectsTheArchiveFile()
    {
        string input = File("fixture.db1", StraightReinforcementDb1());
        byte[] data = Gzip(ShapeDocumentTests.ShapeArchivePayload());
        string archive = File("shape.tsc", data);

        var export = Run("export", input, "--scene-json", "--shape-catalog", archive);
        Assert.Equal(Cli.ExitOk, export.Exit);
        using var scene = JsonDocument.Parse(export.Out);
        Assert.Equal("ioscene", scene.RootElement.GetProperty("Kind").GetString());

        var overwrite = Run("export", input, archive, "--scene-json", "--shape-catalog", archive);
        Assert.Equal(Cli.ExitUsage, overwrite.Exit);
        Assert.Contains("same as a shape catalog file", overwrite.Err);
        Assert.Equal(data, System.IO.File.ReadAllBytes(archive));
    }

    [Fact]
    public void Export_AcceptsRoundBarAliasesForDb1JsonAndRejectsThemForIfc()
    {
        string file = File("fixture.db1", StraightReinforcementDb1());
        var native = Run("export", file, "--round-bar-alias", "BAR", "--round-bar-alias", "SOLID");
        Assert.Equal(Cli.ExitOk, native.Exit);
        using var json = JsonDocument.Parse(native.Out);
        Assert.True(json.RootElement.TryGetProperty("parts", out _));

        var ifc = Run("export", file, "--ifc", "--round-bar-alias", "BAR");
        Assert.Equal(Cli.ExitUsage, ifc.Exit);
        Assert.Contains("--round-bar-alias", ifc.Err);
        Assert.Empty(ifc.Out);
    }

    [Fact]
    public void Export_ReinforcementCatalogIsOnlyForSceneAndRemainsAnInput()
    {
        string input = File("fixture.db1", StraightReinforcementDb1());
        const string data = "TEST GRADE SIZE U 16 20";
        string catalog = File("rebar_database.inp", Ascii(data));

        var unsupported = Run("export", input, "--ifc", "--rebar-catalog", catalog);
        Assert.Equal(Cli.ExitUsage, unsupported.Exit);
        Assert.Contains("applies to scene JSON and HTML", unsupported.Err);

        var overwrite = Run("export", input, catalog, "--scene-json", "--rebar-catalog", catalog);
        Assert.Equal(Cli.ExitUsage, overwrite.Exit);
        Assert.Contains("same as the reinforcement catalog", overwrite.Err);
        Assert.Equal(data, System.IO.File.ReadAllText(catalog));
    }

    [Fact]
    public void Export_ReinforcementModelOptionsRequireTheCatalogAndRemainAnInput()
    {
        string input = File("fixture.db1", StraightReinforcementDb1());
        string catalog = File("rebar_database.inp", Ascii("TEST GRADE SIZE U 16 20"));
        var parts = new DbvParts { Name = "EnvModelOptions", Prologue = [1, 2, 0, 0, 0, 1] };
        byte[] original = Gzip(parts.Build());
        string options = File("options_model.db", original);

        var unsupported = Run("export", input, "--scene-json", "--rebar-model-options", options);
        Assert.Equal(Cli.ExitUsage, unsupported.Exit);
        Assert.Contains("with '--rebar-catalog'", unsupported.Err);

        var overwrite = Run("export", input, options, "--scene-json", "--rebar-catalog", catalog, "--rebar-model-options", options);
        Assert.Equal(Cli.ExitUsage, overwrite.Exit);
        Assert.Contains("same as the reinforcement model options", overwrite.Err);
        Assert.Equal(original, System.IO.File.ReadAllBytes(options));

        var wrongKind = Run("export", input, "--scene-json", "--rebar-catalog", catalog, "--rebar-model-options", input);
        Assert.Equal(Cli.ExitInput, wrongKind.Exit);
        Assert.Contains("EnvModelOptions database", wrongKind.Err);

        var valid = Run("export", input, "--scene-json", "--rebar-catalog", catalog, "--rebar-model-options", options);
        Assert.Equal(Cli.ExitOk, valid.Exit);
        Assert.Contains("Reinforcing bar SIZE", valid.Out);
    }

    [Fact]
    public void Export_IfcHeaderNamesTheOutputFile()
    {
        string input = File("header.db1", Gzip(Db1TablesPayload(Db1Section(null, 4, [1], (0x04, Counting(4), 1, 2)))));
        string folder = Directory.CreateDirectory(Path.Combine(_folder, "out")).FullName;
        string output = Path.Combine(folder, "building.ifc");

        var (exit, _, err) = Run("export", input, output);
        Assert.Equal(Cli.ExitOk, exit);
        Assert.Empty(err);
        Assert.Contains("FILE_NAME('building.ifc',", System.IO.File.ReadAllText(output));
        // Nothing of the temporary write stays next to the output.
        Assert.Equal(output, Assert.Single(Directory.GetFileSystemEntries(folder)));
    }

    [Fact]
    public void Export_IntoAMissingFolderIsAnInputErrorAndCreatesNothing()
    {
        string input = File("header.db1", Gzip(Db1TablesPayload(Db1Section(null, 4, [1], (0x04, Counting(4), 1, 2)))));
        string folder = Path.Combine(_folder, "missing");

        var (exit, _, err) = Run("export", input, Path.Combine(folder, "building.ifc"));
        Assert.Equal(Cli.ExitInput, exit);
        Assert.Contains(folder, err);
        Assert.False(Directory.Exists(folder));
    }

    [Fact]
    public void Export_ThatCannotReplaceItsOutputLeavesNothingBehind()
    {
        string input = File("header.db1", Gzip(Db1TablesPayload(Db1Section(null, 4, [1], (0x04, Counting(4), 1, 2)))));
        string folder = Directory.CreateDirectory(Path.Combine(_folder, "out")).FullName;
        // A folder stands where the output goes: the temporary file is written and then cannot be moved there.
        string output = Directory.CreateDirectory(Path.Combine(folder, "taken.ifc")).FullName;

        var (exit, _, err) = Run("export", input, output);
        Assert.Equal(Cli.ExitInput, exit);
        Assert.NotEmpty(err);
        Assert.Equal(output, Assert.Single(Directory.GetFileSystemEntries(folder)));
        Assert.Empty(Directory.GetFileSystemEntries(output));
    }

    [Fact]
    public void Export_RejectsOutputPathIdenticalToInputFile()
    {
        var objBytes = new byte[ObjectRow.ExpectedRowSize];
        BinaryPrimitives.WriteInt32LittleEndian(objBytes.AsSpan(0), 101);
        BinaryPrimitives.WriteInt32LittleEndian(objBytes.AsSpan(28), 1);

        byte[] unkeyedSec = Db1Section(null, 4, [1], (0x04, Counting(4), 1, 2));
        byte[] objSec = Db1Section(ObjectRow.TableKey, ObjectRow.ExpectedRowSize, [1], (0x04, objBytes, 1, 2));

        byte[] originalContent = Gzip(Db1TablesPayload(unkeyedSec, objSec));
        string inputFile = File("identity_test.db1", originalContent);

        // Identical path
        var (exit1, _, err1) = Run("export", inputFile, inputFile);
        Assert.Equal(Cli.ExitUsage, exit1);
        Assert.Contains("The output file path must not be the same as the input file.", err1);
        Assert.Equal(originalContent, System.IO.File.ReadAllBytes(inputFile));

        // Redundant relative segments resolving to the same file
        string redundantPath = Path.Combine(Path.GetDirectoryName(inputFile)!, ".", Path.GetFileName(inputFile));
        var (exit2, _, err2) = Run("export", inputFile, redundantPath);
        Assert.Equal(Cli.ExitUsage, exit2);
        Assert.Contains("The output file path must not be the same as the input file.", err2);
        Assert.Equal(originalContent, System.IO.File.ReadAllBytes(inputFile));
    }

    [Fact]
    public void Export_PreservesPreviousDestinationWhenConversionFails()
    {
        var objBytes = new byte[ObjectRow.ExpectedRowSize];
        BinaryPrimitives.WriteInt32LittleEndian(objBytes.AsSpan(0), 101);
        BinaryPrimitives.WriteInt32LittleEndian(objBytes.AsSpan(28), 1);

        var partBytes = new byte[PartRow.ExpectedRowSize];
        BinaryPrimitives.WriteInt32LittleEndian(partBytes.AsSpan(0), 101);
        BinaryPrimitives.WriteDoubleLittleEndian(partBytes.AsSpan(56), double.NaN); // NaN in length

        byte[] unkeyedSec = Db1Section(null, 4, [1], (0x04, Counting(4), 1, 2));
        byte[] objSec = Db1Section(ObjectRow.TableKey, ObjectRow.ExpectedRowSize, [1], (0x04, objBytes, 1, 2));
        byte[] partSec = Db1Section(PartRow.TableKey, PartRow.ExpectedRowSize, [1], (0x04, partBytes, 1, 2));

        string nanFile = File("nan_length.db1", Gzip(Db1TablesPayload(unkeyedSec, objSec, partSec)));
        string destFile = Path.Combine(_folder, "existing_report.txt");
        const string sentinel = "EXISTING_REPORT";
        System.IO.File.WriteAllText(destFile, sentinel);

        var (exit, _, err) = Run("export", nanFile, destFile);
        Assert.Equal(Cli.ExitInput, exit);
        Assert.Contains("Non-finite number", err);
        Assert.Equal(sentinel, System.IO.File.ReadAllText(destFile));
    }

    [Fact]
    public void Export_RejectsNonFiniteModelDataAcrossRenderers()
    {
        var objBytes = new byte[ObjectRow.ExpectedRowSize];
        BinaryPrimitives.WriteInt32LittleEndian(objBytes.AsSpan(0), 101);
        BinaryPrimitives.WriteInt32LittleEndian(objBytes.AsSpan(28), 1);

        var pointBytes = new byte[PointRow.ExpectedRowSize];
        BinaryPrimitives.WriteInt32LittleEndian(pointBytes.AsSpan(0), 201);
        BinaryPrimitives.WriteDoubleLittleEndian(pointBytes.AsSpan(8), double.NaN); // NaN in point X

        var partBytes = new byte[PartRow.ExpectedRowSize];
        BinaryPrimitives.WriteInt32LittleEndian(partBytes.AsSpan(0), 101);
        BinaryPrimitives.WriteInt32LittleEndian(partBytes.AsSpan(16), 201); // EndPointId = 201
        BinaryPrimitives.WriteDoubleLittleEndian(partBytes.AsSpan(56), 1000.0);

        byte[] unkeyedSec = Db1Section(null, 4, [1], (0x04, Counting(4), 1, 2));
        byte[] objSec = Db1Section(ObjectRow.TableKey, ObjectRow.ExpectedRowSize, [1], (0x04, objBytes, 1, 2));
        byte[] ptSec = Db1Section(PointRow.TableKey, PointRow.ExpectedRowSize, [1], (0x04, pointBytes, 1, 2));
        byte[] partSec = Db1Section(PartRow.TableKey, PartRow.ExpectedRowSize, [1], (0x04, partBytes, 1, 2));

        string nanCoordFile = File("nan_coord.db1", Gzip(Db1TablesPayload(unkeyedSec, objSec, ptSec, partSec)));

        // 1. Scene JSON export rejected
        var (sceneExit, _, sceneErr) = Run("export", nanCoordFile, "--scene-json");
        Assert.Equal(Cli.ExitInput, sceneExit);
        Assert.Contains("Non-finite number", sceneErr);
        Assert.Contains("offset", sceneErr);

        // 2. IFC export rejected
        var (ifcExit, _, ifcErr) = Run("export", nanCoordFile, "--ifc");
        Assert.Equal(Cli.ExitInput, ifcExit);
        Assert.Contains("Non-finite number", ifcErr);
        Assert.Contains("offset", ifcErr);

        // 3. HTML export rejected and output file not created
        string htmlPath = Path.Combine(_folder, "should_not_exist.html");
        var (htmlExit, _, htmlErr) = Run("export", nanCoordFile, htmlPath);
        Assert.Equal(Cli.ExitInput, htmlExit);
        Assert.Contains("Non-finite number", htmlErr);
        Assert.False(System.IO.File.Exists(htmlPath));
    }

    [Fact]
    public void Export_RejectsOutputPathIdenticalViaDirectoryJunction()
    {
        if (!OperatingSystem.IsWindows()) return;

        string targetDir = Path.Combine(_folder, "alias-target");
        string linkDir = Path.Combine(_folder, "alias-link");
        Directory.CreateDirectory(targetDir);

        using var proc = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
        {
            FileName = "cmd.exe",
            Arguments = $"/c mklink /J \"{linkDir}\" \"{targetDir}\"",
            CreateNoWindow = true,
            UseShellExecute = false
        });
        proc?.WaitForExit();
        if (!Directory.Exists(linkDir)) return;

        try
        {
            var objBytes = new byte[ObjectRow.ExpectedRowSize];
            BinaryPrimitives.WriteInt32LittleEndian(objBytes.AsSpan(0), 101);
            BinaryPrimitives.WriteInt32LittleEndian(objBytes.AsSpan(28), 1);

            byte[] unkeyedSec = Db1Section(null, 4, [1], (0x04, Counting(4), 1, 2));
            byte[] objSec = Db1Section(ObjectRow.TableKey, ObjectRow.ExpectedRowSize, [1], (0x04, objBytes, 1, 2));

            byte[] originalContent = Gzip(Db1TablesPayload(unkeyedSec, objSec));
            string targetFile = Path.Combine(targetDir, "model.db1");
            System.IO.File.WriteAllBytes(targetFile, originalContent);
            string linkFile = Path.Combine(linkDir, "model.db1");

            var (exit, _, err) = Run("export", linkFile, targetFile);
            Assert.Equal(Cli.ExitUsage, exit);
            Assert.Contains("The output file path must not be the same as the input file.", err);
            Assert.Equal(originalContent, System.IO.File.ReadAllBytes(targetFile));
        }
        finally
        {
            if (Directory.Exists(linkDir))
            {
                Directory.Delete(linkDir, false);
            }
        }
    }

    [Fact]
    public void ExportReadsTheTextValuesInTheGivenEncoding()
    {
        // A profile name of a model saved with code page 1252. Its bytes are all 0xC0 or above, which the detection
        // reads as code page 1251; --encoding gives the right page.
        var objBytes = new byte[ObjectRow.ExpectedRowSize];
        BinaryPrimitives.WriteInt32LittleEndian(objBytes.AsSpan(0), 101);
        BinaryPrimitives.WriteInt32LittleEndian(objBytes.AsSpan(28), 1);
        var pointBytes1 = new byte[PointRow.ExpectedRowSize];
        BinaryPrimitives.WriteInt32LittleEndian(pointBytes1.AsSpan(0), 201);
        var pointBytes2 = new byte[PointRow.ExpectedRowSize];
        BinaryPrimitives.WriteInt32LittleEndian(pointBytes2.AsSpan(0), 202);
        BinaryPrimitives.WriteDoubleLittleEndian(pointBytes2.AsSpan(8), 1000.0);
        var partAttrBytes = new byte[PartAttrRow.ExpectedRowSize];
        BinaryPrimitives.WriteInt32LittleEndian(partAttrBytes.AsSpan(0), 501);
        CodePagesEncodingProvider.Instance.GetEncoding(1252)!.GetBytes("été").CopyTo(partAttrBytes.AsSpan(116));
        var partBytes = new byte[PartRow.ExpectedRowSize];
        BinaryPrimitives.WriteInt32LittleEndian(partBytes.AsSpan(0), 101);
        BinaryPrimitives.WriteInt32LittleEndian(partBytes.AsSpan(4), 501);
        BinaryPrimitives.WriteInt32LittleEndian(partBytes.AsSpan(12), 201);
        BinaryPrimitives.WriteInt32LittleEndian(partBytes.AsSpan(16), 202);
        BinaryPrimitives.WriteDoubleLittleEndian(partBytes.AsSpan(56), 1000.0);
        string path = File("cp1252.db1", Gzip(Db1TablesPayload(
            Db1Section(null, 4, [1], (0x04, Counting(4), 1, 2)),
            Db1Section(ObjectRow.TableKey, ObjectRow.ExpectedRowSize, [1], (0x04, objBytes, 1, 2)),
            Db1Section(PointRow.TableKey, PointRow.ExpectedRowSize, [1, 1], (0x04, pointBytes1, 1, 2), (0x04, pointBytes2, 2, 3)),
            Db1Section(PartAttrRow.TableKey, PartAttrRow.ExpectedRowSize, [1], (0x04, partAttrBytes, 1, 2)),
            Db1Section(PartRow.TableKey, PartRow.ExpectedRowSize, [1], (0x04, partBytes, 1, 2)))));

        static List<string?> Profiles(string json)
        {
            using var document = JsonDocument.Parse(json);
            var found = new List<string?>();
            void Walk(JsonElement e)
            {
                if (e.ValueKind == JsonValueKind.Object)
                    foreach (var p in e.EnumerateObject())
                        if (p.Name == "profile") found.Add(p.Value.GetString());
                        else Walk(p.Value);
                else if (e.ValueKind == JsonValueKind.Array)
                    foreach (var item in e.EnumerateArray()) Walk(item);
            }
            Walk(document.RootElement);
            return found;
        }

        var (exit, stdout, stderr) = Run("export", path, "--encoding", "cp1252");
        Assert.True(exit == Cli.ExitOk, stderr);
        Assert.Equal(["été"], Profiles(stdout));

        var (plainExit, plain, plainErr) = Run("export", path);
        Assert.True(plainExit == Cli.ExitOk, plainErr);
        Assert.Equal(["йtй"], Profiles(plain));
    }

    [Fact]
    public void ExportReadsCp932CharactersAcrossStringPoolChunks()
    {
        var result = Run("export", Db1WithCp932Pool("構造", includeTrailBytes: true), "--encoding", "cp932");

        Assert.True(result.Exit == Cli.ExitOk, result.Err);
        using var json = JsonDocument.Parse(result.Out);
        var assembly = Assert.Single(json.RootElement.GetProperty("assemblies").EnumerateArray());
        Assert.Equal(new string('A', 28) + "構造", assembly.GetProperty("stringAttributes").GetProperty("LABEL").GetString());
    }

    [Fact]
    public void ExportRejectsAnIncompleteCp932CharacterInTheStringPool()
    {
        var result = Run("export", Db1WithCp932Pool("構造", includeTrailBytes: false), "--encoding", "cp932");

        Assert.Equal(Cli.ExitInput, result.Exit);
        Assert.Empty(result.Out);
        Assert.Contains("string pool chain 1", result.Err);
        Assert.Contains("shift_jis", result.Err);
    }

    private string Db1WithCp932Pool(string value, bool includeTrailBytes)
    {
        byte[] bytes = CodePagesEncodingProvider.Instance.GetEncoding(932)!.GetBytes(value);
        Assert.True(bytes.Length >= 2);
        var head = new byte[StringPoolRow.ExpectedRowSize];
        var tail = new byte[StringPoolRow.ExpectedRowSize];
        BinaryPrimitives.WriteInt32LittleEndian(head, 1);
        BinaryPrimitives.WriteInt32LittleEndian(head.AsSpan(4), 2);
        head.AsSpan(16, 28).Fill((byte)'A');
        head[44] = bytes[0];
        BinaryPrimitives.WriteInt32LittleEndian(tail, 2);
        BinaryPrimitives.WriteInt32LittleEndian(tail.AsSpan(4), -1);
        if (includeTrailBytes) bytes.AsSpan(1).CopyTo(tail.AsSpan(16));

        var assembly = new byte[AssemblyRow.ExpectedRowSize];
        BinaryPrimitives.WriteInt32LittleEndian(assembly, 100);
        var definition = new byte[StrAttrAttrRow.ExpectedRowSize];
        BinaryPrimitives.WriteInt32LittleEndian(definition, 10);
        "LABEL"u8.CopyTo(definition.AsSpan(8));
        BinaryPrimitives.WriteInt32LittleEndian(definition.AsSpan(112), 1);
        var attribute = new byte[StrAttrRow.ExpectedRowSize];
        BinaryPrimitives.WriteInt32LittleEndian(attribute, 1);
        BinaryPrimitives.WriteInt32LittleEndian(attribute.AsSpan(4), 10);
        BinaryPrimitives.WriteInt32LittleEndian(attribute.AsSpan(8), 100);

        return File("model.db1", Gzip(Db1TablesPayload(
            Db1Section(null, 4, [1], (0x04, Counting(4), 1, 2)),
            Db1Section(AssemblyRow.TableKey, AssemblyRow.ExpectedRowSize, [1], (0x04, assembly, 1, 2)),
            Db1Section(StrAttrRow.TableKey, StrAttrRow.ExpectedRowSize, [1], (0x04, attribute, 1, 2)),
            Db1Section(StrAttrAttrRow.TableKey, StrAttrAttrRow.ExpectedRowSize, [1], (0x04, definition, 1, 2)),
            Db1Section(StringPoolRow.TableKey, StringPoolRow.ExpectedRowSize, [1], (0x04, head, 1, 2), (0x04, tail, 1, 2)))));
    }

    [Fact]
    public void Export_RejectsNonFiniteProfileAcrossRenderers()
    {
        var objBytes = new byte[ObjectRow.ExpectedRowSize];
        BinaryPrimitives.WriteInt32LittleEndian(objBytes.AsSpan(0), 101);
        BinaryPrimitives.WriteInt32LittleEndian(objBytes.AsSpan(28), 1);

        var pointBytes1 = new byte[PointRow.ExpectedRowSize];
        BinaryPrimitives.WriteInt32LittleEndian(pointBytes1.AsSpan(0), 201);
        var pointBytes2 = new byte[PointRow.ExpectedRowSize];
        BinaryPrimitives.WriteInt32LittleEndian(pointBytes2.AsSpan(0), 202);
        BinaryPrimitives.WriteDoubleLittleEndian(pointBytes2.AsSpan(8), 1000.0);

        var partAttrBytes = new byte[PartAttrRow.ExpectedRowSize];
        BinaryPrimitives.WriteInt32LittleEndian(partAttrBytes.AsSpan(0), 501);
        Encoding.ASCII.GetBytes("PLNaN*200").CopyTo(partAttrBytes.AsSpan(116));

        var partBytes = new byte[PartRow.ExpectedRowSize];
        BinaryPrimitives.WriteInt32LittleEndian(partBytes.AsSpan(0), 101);
        BinaryPrimitives.WriteInt32LittleEndian(partBytes.AsSpan(4), 501); // PartAttrId = 501
        BinaryPrimitives.WriteInt32LittleEndian(partBytes.AsSpan(12), 201); // StartPointId = 201
        BinaryPrimitives.WriteInt32LittleEndian(partBytes.AsSpan(16), 202); // EndPointId = 202
        BinaryPrimitives.WriteDoubleLittleEndian(partBytes.AsSpan(56), 1000.0);

        byte[] unkeyedSec = Db1Section(null, 4, [1], (0x04, Counting(4), 1, 2));
        byte[] objSec = Db1Section(ObjectRow.TableKey, ObjectRow.ExpectedRowSize, [1], (0x04, objBytes, 1, 2));
        byte[] ptSec = Db1Section(PointRow.TableKey, PointRow.ExpectedRowSize, [1, 1],
            (0x04, pointBytes1, 1, 2),
            (0x04, pointBytes2, 2, 3));
        byte[] paSec = Db1Section(PartAttrRow.TableKey, PartAttrRow.ExpectedRowSize, [1], (0x04, partAttrBytes, 1, 2));
        byte[] partSec = Db1Section(PartRow.TableKey, PartRow.ExpectedRowSize, [1], (0x04, partBytes, 1, 2));

        string nanProfFile = File("nan_prof.db1", Gzip(Db1TablesPayload(unkeyedSec, objSec, ptSec, paSec, partSec)));

        // 1. IFC export rejected
        var (ifcExit, _, ifcErr) = Run("export", nanProfFile, "--ifc");
        Assert.Equal(Cli.ExitInput, ifcExit);
        Assert.Contains("Non-finite", ifcErr);
        Assert.Contains("PLNaN*200", ifcErr);

        // 2. Scene JSON export rejected
        var (sceneExit, _, sceneErr) = Run("export", nanProfFile, "--scene-json");
        Assert.Equal(Cli.ExitInput, sceneExit);
        Assert.Contains("Non-finite", sceneErr);
        Assert.Contains("PLNaN*200", sceneErr);

        // 3. HTML export rejected and output file not created
        string htmlPath = Path.Combine(_folder, "should_not_exist_prof.html");
        var (htmlExit, _, htmlErr) = Run("export", nanProfFile, htmlPath);
        Assert.Equal(Cli.ExitInput, htmlExit);
        Assert.Contains("Non-finite", htmlErr);
        Assert.False(System.IO.File.Exists(htmlPath));
    }

    [Fact]
    public void Export_AcceptsFiniteCustomProfileWithSubstringsAcrossAllRenderers()
    {
        var objBytes = new byte[ObjectRow.ExpectedRowSize];
        BinaryPrimitives.WriteInt32LittleEndian(objBytes.AsSpan(0), 101);
        BinaryPrimitives.WriteInt32LittleEndian(objBytes.AsSpan(28), 1);

        var pointBytes1 = new byte[PointRow.ExpectedRowSize];
        BinaryPrimitives.WriteInt32LittleEndian(pointBytes1.AsSpan(0), 201);
        var pointBytes2 = new byte[PointRow.ExpectedRowSize];
        BinaryPrimitives.WriteInt32LittleEndian(pointBytes2.AsSpan(0), 202);
        BinaryPrimitives.WriteDoubleLittleEndian(pointBytes2.AsSpan(8), 6000.0);

        var partAttrBytes = new byte[PartAttrRow.ExpectedRowSize];
        BinaryPrimitives.WriteInt32LittleEndian(partAttrBytes.AsSpan(0), 501);
        Encoding.ASCII.GetBytes("CUSTOM_NANO200").CopyTo(partAttrBytes.AsSpan(116));

        var partBytes = new byte[PartRow.ExpectedRowSize];
        BinaryPrimitives.WriteInt32LittleEndian(partBytes.AsSpan(0), 101);
        BinaryPrimitives.WriteInt32LittleEndian(partBytes.AsSpan(4), 501);
        BinaryPrimitives.WriteInt32LittleEndian(partBytes.AsSpan(12), 201);
        BinaryPrimitives.WriteInt32LittleEndian(partBytes.AsSpan(16), 202);
        BinaryPrimitives.WriteDoubleLittleEndian(partBytes.AsSpan(56), 6000.0);

        byte[] unkeyedSec = Db1Section(null, 4, [1], (0x04, Counting(4), 1, 2));
        byte[] objSec = Db1Section(ObjectRow.TableKey, ObjectRow.ExpectedRowSize, [1], (0x04, objBytes, 1, 2));
        byte[] ptSec = Db1Section(PointRow.TableKey, PointRow.ExpectedRowSize, [1, 1],
            (0x04, pointBytes1, 1, 2),
            (0x04, pointBytes2, 2, 3));
        byte[] paSec = Db1Section(PartAttrRow.TableKey, PartAttrRow.ExpectedRowSize, [1], (0x04, partAttrBytes, 1, 2));
        byte[] partSec = Db1Section(PartRow.TableKey, PartRow.ExpectedRowSize, [1], (0x04, partBytes, 1, 2));

        string nanoFile = File("custom_nano.db1", Gzip(Db1TablesPayload(unkeyedSec, objSec, ptSec, paSec, partSec)));

        // 1. Plain object JSON export succeeds
        var (jsonExit, jsonOut, jsonErr) = Run("export", nanoFile);
        Assert.Equal(Cli.ExitOk, jsonExit);
        Assert.Empty(jsonErr);
        Assert.Contains("CUSTOM_NANO200", jsonOut);

        // 2. IFC export succeeds
        var (ifcExit, ifcOut, ifcErr) = Run("export", nanoFile, "--ifc");
        Assert.Equal(Cli.ExitOk, ifcExit);
        Assert.StartsWith("tdbio: warning: 1 of 1 part uses rectangular proxy boxes", Assert.Single(Lines(ifcErr)));
        Assert.DoesNotContain("tdbio: warning:", ifcOut, StringComparison.Ordinal);
        Assert.Contains("CUSTOM_NANO200", ifcOut);

        // 3. Scene JSON export succeeds: the proxy box of the recognized profile is a warning on standard error only
        var (sceneExit, sceneOut, sceneErr) = Run("export", nanoFile, "--scene-json");
        Assert.Equal(Cli.ExitOk, sceneExit);
        Assert.Equal(ifcErr, sceneErr);
        Assert.Contains("CUSTOM_NANO200", sceneOut);
        Assert.DoesNotContain("tdbio: warning:", sceneOut, StringComparison.Ordinal);

        // 4. HTML viewer export succeeds
        string htmlPath = Path.Combine(_folder, "custom_nano.html");
        var (htmlExit, _, htmlErr) = Run("export", nanoFile, htmlPath);
        Assert.Equal(Cli.ExitOk, htmlExit);
        Assert.Equal(sceneErr, htmlErr);
        Assert.True(System.IO.File.Exists(htmlPath));
        Assert.Contains("CUSTOM_NANO200", System.IO.File.ReadAllText(htmlPath));
    }

    [Fact]
    public void Export_IfcCountsNoProxyBoxForAPartWithCoincidentEndPoints()
    {
        byte[] ObjectBytes(int id)
        {
            var bytes = new byte[ObjectRow.ExpectedRowSize];
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(0), id);
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(28), 1);
            return bytes;
        }

        byte[] PointBytes(int id, double x)
        {
            var bytes = new byte[PointRow.ExpectedRowSize];
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(0), id);
            BinaryPrimitives.WriteDoubleLittleEndian(bytes.AsSpan(8), x);
            return bytes;
        }

        byte[] PartBytes(int id, int startPoint, int endPoint)
        {
            var bytes = new byte[PartRow.ExpectedRowSize];
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(0), id);
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(12), startPoint);
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(16), endPoint);
            return bytes;
        }

        string path = File("coincident.db1", Gzip(Db1TablesPayload(
            Db1Section(null, 4, [1], (0x04, Counting(4), 1, 2)),
            Db1Section(ObjectRow.TableKey, ObjectRow.ExpectedRowSize, [1, 1],
                (0x04, ObjectBytes(101), 1, 2), (0x04, ObjectBytes(102), 2, 3)),
            Db1Section(PointRow.TableKey, PointRow.ExpectedRowSize, [1, 1],
                (0x04, PointBytes(201, 0), 1, 2), (0x04, PointBytes(202, 6000), 2, 3)),
            Db1Section(PartRow.TableKey, PartRow.ExpectedRowSize, [1, 1],
                (0x04, PartBytes(101, 201, 202), 1, 2), (0x04, PartBytes(102, 201, 201), 2, 3)))));

        var (ifcExit, ifcOut, ifcErr) = Run("export", path, "--ifc");
        Assert.Equal(Cli.ExitOk, ifcExit);
        Assert.Collection(Lines(ifcErr),
            warning => Assert.StartsWith("tdbio: warning: 1 of 2 parts uses rectangular proxy boxes", warning),
            warning => Assert.Equal("tdbio: warning: 1 of 2 parts has no usable IFC geometry.", warning));
        Assert.Single(Lines(ifcOut), line => line.Contains("IFCFACETEDBREP(", StringComparison.Ordinal));
        // Both parts stay, each with its ID as the tag; only the first one refers to a shape.
        string[] elements = Lines(ifcOut).Where(line => line.Contains("=IFCMEMBER(", StringComparison.Ordinal)).ToArray();
        Assert.Equal(2, elements.Length);
        Assert.Matches(@",'Part_101',\$,\$,#\d+,#\d+,'101'\);$", elements[0]);
        Assert.Matches(@",'Part_102',\$,\$,#\d+,\$,'102'\);$", elements[1]);

        var (sceneExit, _, sceneErr) = Run("export", path, "--scene-json");
        Assert.Equal(Cli.ExitOk, sceneExit);
        Assert.Equal(Lines(ifcErr)[0], Lines(sceneErr)[0]);
    }

    private static void AssertInputError(params string[] args)
    {
        var (exit, stdout, stderr) = Run(args);
        Assert.Equal(Cli.ExitInput, exit);
        Assert.Equal("", stdout);
        string line = Assert.Single(Lines(stderr));
        Assert.StartsWith("tdbio: ", line);
        Assert.DoesNotContain("   at ", stderr);
    }
}
