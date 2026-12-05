using System.Text.Json;
using IOViewer.Exporters;
using TdbIO.CommandLine;
using Xunit;

namespace TdbIO.Scene.Tests;

public sealed partial class TdbSceneReaderTests
{
    [Theory]
    [InlineData(250, 7, "B256")]
    [InlineData(1, 7, "B7")]
    [InlineData(250, 0, "B0")]
    [InlineData(0, 7, "B7")]
    [InlineData(int.MaxValue, int.MaxValue, "B4294967293")]
    public void PartMarkAgreesInTheSceneAndIfc(int startNumber, int storedPosition, string expectedMark)
    {
        var doc = Db1Document.Create(TdbIO.Tests.Synthetic.Db1Payload([]));
        var part = new ModelPart(1, Guid.Empty, 2, 0, 1, null, null, "BEAM", "HEA300", "S355", "B",
            startNumber, storedPosition, 1, "", new ModelPoint(1, 0, 0, 0), new ModelPoint(2, 1000, 0, 0), 1000, null);
        var model = new TeklaModel(doc, doc.ModelGuid, [], [part], [], [], [part]);

        var scene = TdbSceneReader.Read(model).Document;
        var properties = Assert.Single(scene.PropertySets, set => set.Key == "tekla:part").Properties;
        Assert.Equal(expectedMark, Assert.Single(properties, property => property.Key == "tekla:part:mark").Value.Text);
        Assert.Contains($"'Tekla_PartMark',$,IFCLABEL('{expectedMark}'),$", model.ToIfc(), StringComparison.Ordinal);
    }

    [Fact]
    public void IfcOmitsLinkedCutOperands()
    {
        var model = CreateModelWithSolidOperations();
        string ifc = model.ToIfc();
        Assert.DoesNotContain("'Part_102'", ifc);
        Assert.Contains("'Part_101'", ifc);
        Assert.Contains("'Part_103'", ifc);
        Assert.Contains("'Part_104'", ifc);
    }

    [Fact]
    public void HtmlViewerExporter_ExportsInteractiveViewer()
    {
        var model = CreateSyntheticModel();
        var result = TdbSceneReader.Read(model, new TdbSceneOptions { ModelKey = "building.db1" });

        string html = HtmlViewerExporter.ExportToString(result.Document);
        Assert.False(string.IsNullOrWhiteSpace(html));
        Assert.Contains("<!DOCTYPE html>", html);
        Assert.Contains("IOViewer", html);
        Assert.Contains("building.db1", html);

        string tempPath = Path.Combine(Path.GetTempPath(), $"viewer_{Guid.NewGuid():N}.html");
        try
        {
            HtmlViewerExporter.Save(result.Document, tempPath);
            Assert.True(File.Exists(tempPath));
            string fileContent = File.ReadAllText(tempPath);
            Assert.Contains("<!DOCTYPE html>", fileContent);
        }
        finally
        {
            if (File.Exists(tempPath)) File.Delete(tempPath);
        }
    }

    [Fact]
    public void HtmlViewerExporter_WritesBoltPassagesAsLineGeometry()
    {
        var scene = TdbSceneReader.Read(CreateModelWithBoltPassages()).Document;
        string html = HtmlViewerExporter.ExportToString(scene);
        const string startTag = "<script id=\"ioviewer-meta\" type=\"application/json\">";
        int start = html.IndexOf(startTag, StringComparison.Ordinal);
        Assert.True(start >= 0);
        start += startTag.Length;
        int end = html.IndexOf("</script>", start, StringComparison.Ordinal);
        using var meta = JsonDocument.Parse(html[start..end]);
        Assert.Equal(1, meta.RootElement.GetProperty("lines").GetProperty("count").GetInt32());
    }

    [Theory]
    [InlineData("PL12.5x200", 100, 6.25, "100.,6.25", false)]
    [InlineData("ipe200", 50, 100, "50.,100.", false)]
    [InlineData("PL12*invalid", 75, 75, "75.,75.", true)]
    [InlineData("12345678-1234-1234-1234-123456789abc", 75, 75, "75.,75.", true)]
    public void ProxyProfileDimensionsAgreeInSceneAndIfc(string profile, double halfWidth, double halfHeight,
        string ifcDimensions, bool fallback)
    {
        var model = SinglePartModel(profile, new ModelPoint(1, 0, 0, 0), new ModelPoint(2, 6000, 0, 0));
        var scene = TdbSceneReader.Read(model);
        var vertices = Assert.Single(scene.Document.Geometries).Vertices;

        Assert.Equal(halfWidth * 0.001, vertices.Max(point => point.Y), precision: 12);
        Assert.Equal(halfHeight * 0.001, vertices.Max(point => point.Z), precision: 12);
        Assert.Equal(fallback, scene.GeometryDiagnostics.Any(d => d.Kind == TdbGeometryDiagnosticKind.FallbackDimensions));

        string ifc = model.ToIfc(new TeklaIfcExportOptions { ConvertMmToMetres = false });
        Assert.Contains($"IFCCARTESIANPOINT((6000.,{ifcDimensions}))", ifc);
    }

    [Fact]
    public void SceneGeometryWarnings_SummarizeProxyBoxesAndListTheDetails()
    {
        var doc = Db1Document.Create(TdbIO.Tests.Synthetic.Db1Payload([]));
        var p0 = new ModelPoint(1, 0, 0, 0);
        var p1 = new ModelPoint(2, 6000, 0, 0);
        var known = SinglePartModel("HEA300", p0, p1);
        var fallback = SinglePartModel("ODD", p0, p1);
        var degenerate = SinglePartModel("HEA300", p0, new ModelPoint(2, 0, 0, 0));
        var missing = SinglePartModel("HEA300", null, null);

        var knownLines = Cli.SceneGeometryWarnings(TdbSceneReader.Read(known));
        var line = Assert.Single(knownLines);
        Assert.StartsWith("1 of 1 part uses rectangular proxy boxes", line);
        Assert.Contains("not for measurements", line);

        var fallbackLines = Cli.SceneGeometryWarnings(TdbSceneReader.Read(fallback));
        Assert.Equal(3, fallbackLines.Count);
        Assert.StartsWith("1 of 1 part uses rectangular proxy boxes", fallbackLines[0]);
        Assert.StartsWith("1 part uses the default dimensions", fallbackLines[1]);
        Assert.StartsWith("  Part ", fallbackLines[2]);

        var noneLines = Cli.SceneGeometryWarnings(TdbSceneReader.Read(degenerate));
        Assert.Equal(2, noneLines.Count);
        Assert.StartsWith("1 part has no usable geometry:", noneLines[0]);
        Assert.StartsWith("  Part ", noneLines[1]);

        var missingLines = Cli.SceneGeometryWarnings(TdbSceneReader.Read(missing));
        Assert.Equal(2, missingLines.Count);
        Assert.StartsWith("1 part has no usable geometry:", missingLines[0]);
        Assert.DoesNotContain("proxy boxes", missingLines[0], StringComparison.Ordinal);
    }

    [Fact]
    public void SceneGeometryWarnings_HoldNoTextFromTheModel()
    {
        // A name and a profile that would break the line, forge a warning and send an escape sequence to a terminal.
        const string hostile = "B1\ntdbio: warning: forged\u001b[2J";
        var p0 = new ModelPoint(1, 0, 0, 0);
        foreach (var end in new ModelPoint?[] { new ModelPoint(2, 6000, 0, 0), new ModelPoint(2, 0, 0, 0), null })
        {
            var result = TdbSceneReader.Read(SinglePartModel("ODD" + hostile, p0, end, hostile));

            var lines = Cli.SceneGeometryWarnings(result);

            Assert.All(lines, l => Assert.DoesNotContain(l, char.IsControl));
            Assert.All(lines, l => Assert.DoesNotContain("forged", l, StringComparison.Ordinal));
            string sourceId = Assert.Single(result.GeometryDiagnostics).SourceId;
            Assert.StartsWith($"  Part {sourceId}: ", lines[^1]);
        }
    }

    [Fact]
    public void SceneGeometryWarnings_CapsTheDetailLines()
    {
        var parts = new List<ModelPart>();
        for (int i = 0; i < 25; i++)
        {
            parts.Add(new ModelPart(
                id: 100 + i,
                guid: Guid.NewGuid(),
                type: 1,
                subtype: 0,
                phase: 1,
                parentId: null,
                assemblyId: null,
                name: $"PART_{i}",
                profile: "ODD",
                material: "S355J2",
                prefix: "B",
                startNumber: 1,
                positionNumber: 1,
                @class: 3,
                finish: "",
                startPoint: new ModelPoint(i * 10 + 1, 0, 0, 0),
                endPoint: new ModelPoint(i * 10 + 2, 6000, 0, 0),
                length: 6000,
                coordinateSystem: null));
        }
        var doc = Db1Document.Create(TdbIO.Tests.Synthetic.Db1Payload([]));
        var model = new TeklaModel(doc, Guid.NewGuid(), assemblies: [], parts: parts, bolts: [], welds: [], objects: parts);

        var lines = Cli.SceneGeometryWarnings(TdbSceneReader.Read(model));
        Assert.Equal(23, lines.Count); // the proxy summary, the fallback summary, 20 details and the tail
        Assert.StartsWith("25 of 25 parts use rectangular proxy boxes", lines[0]);
        Assert.StartsWith("25 parts use the default dimensions", lines[1]);
        Assert.Equal(20, lines.Skip(2).Take(20).Count(l => l.StartsWith("  Part ", StringComparison.Ordinal)));
        Assert.StartsWith("  and 5 more parts", lines[22]);
    }

    [Fact]
    public void CliRejectsUsingTheCatalogAsTheSceneOutput()
    {
        var output = new StringWriter();
        var errors = new StringWriter();
        int code = Cli.Run(["export", "model.db1", "catalog.bin", "--scene-json",
            "--profile-catalog", "catalog.bin"], output, errors);
        Assert.Equal(Cli.ExitUsage, code);
        Assert.Contains("same as the profile catalog", errors.ToString(), StringComparison.Ordinal);
        Assert.Empty(output.ToString());
    }

    [Fact]
    public void Cli_Export_CommandsWorkCorrectly()
    {
        // Test usage errors and options
        var err = new StringWriter();
        var @out = new StringWriter();

        // Mutually exclusive flags
        int code = Cli.Run(["export", "dummy.db1", "--ifc", "--html"], @out, err);
        Assert.Equal(Cli.ExitUsage, code);
        Assert.Contains("mutually exclusive", err.ToString());
    }
}
