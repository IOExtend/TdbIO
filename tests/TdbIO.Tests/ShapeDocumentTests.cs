using System.Text;
using System.Text.Json;
using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public sealed class ShapeDocumentTests
{
    private const string ArchiveShapeId = "d682c4b0-9364-47e7-8003-d65430ab4bfe";
    private const string ArchiveGeometryId = "e2a016f7-c480-4c34-8db9-c89d8f9b2164";

    internal const string Geometry = """
        <?xml version="1.0" encoding="utf-8"?>
        <Polymesh Guid="e2a016f7-c480-4c34-8db9-c89d8f9b2164">
          <Points>
            <Point><X>0</X><Y>0</Y><Z>0</Z></Point>
            <Point><X>2.5</X><Y>0</Y><Z>0</Z></Point>
            <Point><X>0</X><Y>3</Y><Z>0</Z></Point>
            <Point><X>0.5</X><Y>0.5</Y><Z>0</Z></Point>
            <Point><X>1</X><Y>0.5</Y><Z>0</Z></Point>
            <Point><X>0.5</X><Y>1</Y><Z>0</Z></Point>
          </Points>
          <Faces><Face>
            <OuterLoop><Index>0</Index><Index>1</Index><Index>2</Index><Index>0</Index></OuterLoop>
            <InnerLoops><Loop><Index>3</Index><Index>5</Index><Index>4</Index></Loop></InnerLoops>
          </Face></Faces>
          <Edges><Edge><FirstVertexIndex>0</FirstVertexIndex><SecondVertexIndex>1</SecondVertexIndex><EdgeType>VisibleEdge</EdgeType></Edge></Edges>
        </Polymesh>
        """;

    internal const string LegacyDefinition = """
        <ImportPart><Info>
          <Name>Legacy shape</Name>
          <BrepStorageId>e2a016f7-c480-4c34-8db9-c89d8f9b2164</BrepStorageId>
          <Guid>d682c4b0-9364-47e7-8003-d65430ab4bfe</Guid>
          <CoordSys><Origin /><AxisX X="1000"/><AxisY Y="1000"/></CoordSys>
          <Extrema><MinPoint Y="-3"/><MaxPoint X="4" Y="6" Z="8"/></Extrema>
          <IsSolid>True</IsSolid>
        </Info></ImportPart>
        """;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReadsRawOrCompressedGeometryInFileOrder(bool compressed)
    {
        byte[] xml = Concat([0xEF, 0xBB, 0xBF], Encoding.UTF8.GetBytes(Geometry));
        using var stream = new MemoryStream(compressed ? Gzip(xml) : xml);
        Assert.Equal(TdbFileKind.ShapeGeometry, TdbFile.DetectKind(stream));
        Assert.Equal(0, stream.Position);
        var mesh = Assert.IsType<ShapeGeometryDocument>(TdbFile.Open(stream));

        Assert.Equal(new Guid("e2a016f7-c480-4c34-8db9-c89d8f9b2164"), mesh.GeometryId);
        Assert.Equal(new ModelVector3D(2.5, 0, 0), mesh.Points[1]);
        Assert.Equal([0, 1, 2, 0], Assert.Single(mesh.Faces).OuterLoop);
        Assert.Equal([3, 5, 4], Assert.Single(Assert.Single(mesh.Faces).InnerLoops));
        Assert.Equal(new ShapeGeometryEdge(0, 1, "VisibleEdge"), Assert.Single(mesh.Edges));
        Assert.Equal(xml, mesh.Payload.ToArray());
        using var json = JsonDocument.Parse(mesh.ToJson());
        Assert.Equal(5, json.RootElement.GetProperty("faces")[0].GetProperty("innerLoops")[0][1].GetInt32());
    }

    [Fact]
    public void ReadsShapeAndGeometryIdsAsSeparateValues()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("""
            <ImportPart version="1.0"><Info>
              <Name>Test &amp; sample</Name>
              <BrepStorageId>e2a016f7-c480-4c34-8db9-c89d8f9b2164</BrepStorageId>
              <Guid>d682c4b0-9364-47e7-8003-d65430ab4bfe</Guid>
              <Extrema><MinPoint X="-2" Y="1" Z="0"/><MaxPoint X="2" Y="3" Z="4"/></Extrema>
              <BrepGeomType>2</BrepGeomType><Fingerprint>ABC</Fingerprint>
            </Info></ImportPart>
            """));
        Assert.Equal(TdbFileKind.ShapeDefinition, TdbFile.DetectKind(stream));
        var shape = Assert.IsType<ShapeDefinitionDocument>(TdbFile.Open(stream));
        Assert.Equal("Test & sample", shape.Name);
        Assert.Equal(new Guid("d682c4b0-9364-47e7-8003-d65430ab4bfe"), shape.ShapeId);
        Assert.Equal(new Guid("e2a016f7-c480-4c34-8db9-c89d8f9b2164"), shape.GeometryId);
        Assert.Equal(new ModelVector3D(-2, 1, 0), shape.Minimum);
        Assert.Equal(new ModelVector3D(2, 3, 4), shape.Maximum);
        Assert.Equal(2, shape.GeometryTypeCode);
        Assert.Equal("ABC", shape.Fingerprint);
        Assert.Null(shape.BrepType);
    }

    [Fact]
    public void ReadsLegacyDefinitionWithSparseCoordinateAttributes()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(LegacyDefinition));
        var shape = Assert.IsType<ShapeDefinitionDocument>(TdbFile.Open(stream));

        Assert.Empty(shape.Version);
        Assert.Equal(new Guid(ArchiveGeometryId), shape.GeometryId);
        Assert.Equal(new ModelVector3D(0, -3, 0), shape.Minimum);
        Assert.Equal(new ModelVector3D(4, 6, 8), shape.Maximum);
        Assert.True(shape.IsSolid);
        Assert.Equal(new ShapeCoordinateSystem(default, new(1000, 0, 0), new(0, 1000, 0)), shape.CoordinateSystem);
        using var json = JsonDocument.Parse(shape.ToJson());
        Assert.True(json.RootElement.GetProperty("isSolid").GetBoolean());
        Assert.Equal(1000, json.RootElement.GetProperty("coordinateSystem").GetProperty("axisY").GetProperty("y").GetDouble());
        Assert.False(json.RootElement.TryGetProperty("geometryTypeCode", out _));
    }

    [Fact]
    public void ResolvesLegacyMeshByRootGuidAmongShapeDefinitions()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var folder = root.CreateSubdirectory("Shapes");
            File.WriteAllText(Path.Combine(folder.FullName, "definition.xml"), LegacyDefinition);
            string legacyMesh = Geometry.Replace("<Points>", "").Replace("</Points>", "");
            File.WriteAllText(Path.Combine(folder.FullName, "mesh.xml"), legacyMesh);
            var shapeId = new Guid(ArchiveShapeId);

            var catalog = ShapeCatalog.Open(root.FullName);
            Assert.True(catalog.TryGetGeometry(shapeId, out var geometry));
            Assert.Equal(6, geometry.Points.Count);
            Assert.Equal([0, 1, 2, 0], Assert.Single(geometry.Faces).OuterLoop);
            Assert.Equal([3, 5, 4], Assert.Single(Assert.Single(geometry.Faces).InnerLoops));

            var geometryFolder = root.CreateSubdirectory("ShapeGeometries");
            File.WriteAllText(Path.Combine(geometryFolder.FullName, $"{ArchiveGeometryId}.xml"), Geometry);
            Assert.False(ShapeCatalog.Open(root.FullName).TryGetGeometry(shapeId, out _));
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData(0, false, true)]
    [InlineData(2, false, true)]
    [InlineData(2, true, false)]
    [InlineData(1, false, false)]
    public void ResolvesPlacedGeometryFromNeutralAndConfirmedDepthTwoOrigins(int depth, bool wrongOrigin, bool resolved)
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var catalog = WritePlacementCatalog(folder);
            var origin = new ModelVector3D(10, 20, depth == 2 && !wrongOrigin ? 27 : 30);
            var frame = new ModelPartFrame(origin, new(1, new(0, 2, 0), new(-3, 0, 0)));
            var part = Item(frame, depth);
            Assert.Equal(resolved, catalog.TryGetGeometry(part, out _, out _));
            Assert.Equal(resolved, catalog.TryGetPlacedGeometry(part, out var geometry, out var placement));
            if (!resolved)
            {
                Assert.Null(geometry);
                Assert.Equal(default, placement);
                return;
            }

            Assert.True(catalog.TryGetGeometry(part.CatalogShapeId!.Value, out var stored));
            Assert.Same(stored, geometry);
            Assert.Equal(new ModelShapePlacement(origin, new(0, 1, 0), new(-1, 0, 0), new(0, 0, 1)), placement);
            Assert.Equal(new ModelVector3D(7, 22, origin.Z + 4), placement.ToModelPoint(new(2, 3, 4)));
            Assert.Equal(new ModelVector3D(-3, 2, 4), placement.ToModelDirection(new(2, 3, 4)));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData(0, 0, 0, 10)]
    [InlineData(1, 1, 0, 10)]
    [InlineData(0, 1, 0, double.NaN)]
    public void AStoredShapeFrameCanExistWithoutAValidPlacement(double x, double y, double z, double originX)
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var catalog = WritePlacementCatalog(folder);
            var frame = new ModelPartFrame(new(originX, 20, 30), new(1, new(1, 0, 0), new(x, y, z)));
            var part = Item(frame, 0);
            Assert.True(catalog.TryGetGeometry(part, out _, out var stored));
            Assert.Equal(frame, stored);
            Assert.False(catalog.TryGetPlacedGeometry(part, out var geometry, out var placement));
            Assert.Null(geometry);
            Assert.Equal(default, placement);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData("<Index>5</Index>", "<Index>6</Index>", "shape vertex index")]
    [InlineData("<Index>5</Index>", "", "at least three")]
    [InlineData("<X>2.5</X>", "<X>NaN</X>", "finite coordinate")]
    [InlineData("</Points>", "</Points><Point><X>0</X><Y>0</Y><Z>0</Z></Point>", "both wrapped and direct points")]
    [InlineData("</Polymesh>", "</Polymesh><Other />", "invalid shape XML")]
    public void RejectsMalformedShapeGeometryWithAnOffset(string find, string replacement, string message)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(Geometry.Replace(find, replacement)));
        var error = Assert.Throws<InvalidDataException>(() => TdbFile.Open(stream));
        Assert.Contains(message, error.Message);
        Assert.True(Assert.IsType<long>(error.Data["Offset"]) > 0);
    }

    [Fact]
    public void ResolvesTheFirstDefinitionAndGeometryIndependentlyAcrossFolders()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var model = root.CreateSubdirectory("model");
            var firm = root.CreateSubdirectory("firm");
            var system = root.CreateSubdirectory("system");
            WritePlacementCatalog(model);
            WritePlacementCatalog(firm);
            WritePlacementCatalog(system);
            string shapeFile = Path.Combine(model.FullName, "Shapes", "definition.xml");
            string definition = File.ReadAllText(shapeFile);
            File.WriteAllText(Path.Combine(firm.FullName, "Shapes", "definition.xml"),
                definition.Replace("e2a016f7-c480-4c34-8db9-c89d8f9b2164", "5cb98465-e075-4cba-b435-fd06fa60a43a"));

            // Only the firm and system folders have a file for the model's chosen geometry GUID.
            model.CreateSubdirectory("ShapeGeometries").Delete(recursive: true);
            string firmMesh = Path.Combine(firm.FullName, "ShapeGeometries", "e2a016f7-c480-4c34-8db9-c89d8f9b2164.xml");
            File.WriteAllText(firmMesh, Geometry.Replace("<X>2.5</X>", "<X>4.25</X>"));

            var shapeId = new Guid("d682c4b0-9364-47e7-8003-d65430ab4bfe");
            var catalog = ShapeCatalog.OpenSearchPath([model.FullName, firm.FullName, system.FullName]);
            Assert.True(catalog.TryGetGeometry(shapeId, out var mesh));
            Assert.Equal(new ModelVector3D(4.25, 0, 0), mesh.Points[1]);

            var fromSystem = ShapeCatalog.OpenSearchPath([model.FullName, system.FullName, firm.FullName]);
            Assert.True(fromSystem.TryGetGeometry(shapeId, out var systemMesh));
            Assert.Equal(new ModelVector3D(2.5, 0, 3), systemMesh.Points[1]);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnAmbiguousFirstEntryDoesNotSelectADifferentCatalog(bool duplicateDefinition)
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var first = root.CreateSubdirectory("first");
            var second = root.CreateSubdirectory("second");
            WritePlacementCatalog(first);
            WritePlacementCatalog(second);
            if (duplicateDefinition)
            {
                string folder = Path.Combine(first.FullName, "Shapes");
                string definition = File.ReadAllText(Path.Combine(folder, "definition.xml"));
                File.WriteAllText(Path.Combine(folder, "conflict.xml"),
                    definition.Replace("e2a016f7-c480-4c34-8db9-c89d8f9b2164", "5cb98465-e075-4cba-b435-fd06fa60a43a"));
            }
            else
            {
                string folder = Path.Combine(first.FullName, "ShapeGeometries");
                File.WriteAllBytes(Path.Combine(folder, "e2a016f7-c480-4c34-8db9-c89d8f9b2164.tez"), Gzip(Ascii(Geometry)));
            }

            var shapeId = new Guid("d682c4b0-9364-47e7-8003-d65430ab4bfe");
            Assert.False(ShapeCatalog.OpenSearchPath([first.FullName, second.FullName]).TryGetGeometry(shapeId, out _));
            Assert.True(ShapeCatalog.OpenSearchPath([second.FullName, first.FullName]).TryGetGeometry(shapeId, out _));
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Fact]
    public void ReadsACompositeSearchPathWithAnArchiveAndFolder()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            string archive = Path.Combine(root.FullName, "shape.TSC");
            var model = root.CreateSubdirectory("model.tsc");
            WritePlacementCatalog(model);
            File.WriteAllBytes(archive, Gzip(ShapeArchivePayload()));
            var shapeId = new Guid(ArchiveShapeId);
            var resolved = ShapeCatalog.Open(archive);
            Assert.True(resolved.TryGetGeometry(shapeId, out var geometry));
            Assert.False(resolved.TryGetGeometry(new Guid(ArchiveGeometryId), out _));
            Assert.Equal(Encoding.UTF8.GetBytes(Geometry), geometry.Payload.ToArray());
            Assert.Equal(new ModelVector3D(2.5, 0, 0), geometry.Points[1]);

            var folderFirst = ShapeCatalog.OpenSearchPath([model.FullName, archive]);
            Assert.True(folderFirst.TryGetGeometry(shapeId, out var folderGeometry));
            Assert.Equal(new ModelVector3D(2.5, 0, 3), folderGeometry.Points[1]);

            var archiveFirst = ShapeCatalog.OpenSearchPath([archive, model.FullName]);
            Assert.True(archiveFirst.TryGetGeometry(shapeId, out var archiveGeometry));
            Assert.Equal(new ModelVector3D(2.5, 0, 0), archiveGeometry.Points[1]);

            model.CreateSubdirectory("ShapeGeometries").Delete(recursive: true);
            Assert.True(ShapeCatalog.OpenSearchPath([model.FullName, archive]).TryGetGeometry(shapeId, out _));
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData("<Name>INFO</Name>", "<Name>../INFO</Name>", "expected shape archive entry")]
    [InlineData("<Compressed>0</Compressed>", "<Compressed>1</Compressed>", "compressed entries")]
    [InlineData("<Size>88</Size>", "<Size>-1</Size>", "outside the text limit")]
    [InlineData("<Size>88</Size>", "<Size>16777217</Size>", "outside the text limit")]
    [InlineData("<Guid>" + ArchiveShapeId, "<Guid>" + ArchiveGeometryId, "definition shape GUID")]
    [InlineData("<BrepStorageId>" + ArchiveGeometryId, "<BrepStorageId>" + ArchiveShapeId, "definition geometry GUID")]
    [InlineData("Polymesh Guid=\"" + ArchiveGeometryId, "Polymesh Guid=\"" + ArchiveShapeId, "geometry GUID disagrees")]
    [InlineData("</Polymesh>", "</Polymesh>surplus", "trailing data")]
    [InlineData("</Polymesh>", "", "runs past the end")]
    public void RejectsAMalformedShapeArchive(string find, string replacement, string message)
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            string archive = Path.Combine(folder.FullName, "shape.tsc");
            string payload = Encoding.UTF8.GetString(ShapeArchivePayload());
            Assert.Contains(find, payload);
            File.WriteAllBytes(archive, Gzip(Encoding.UTF8.GetBytes(payload.Replace(find, replacement))));
            var error = Assert.Throws<InvalidDataException>(() => ShapeCatalog.Open(archive));
            Assert.Contains(message, error.Message);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public void ShapeArchivesHonorTheUnpackedLengthLimit()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            string archive = Path.Combine(folder.FullName, "shape.tsc");
            byte[] payload = ShapeArchivePayload();
            File.WriteAllBytes(archive, Gzip(payload));
            var options = new TdbReadOptions { MaxUnpackedLength = payload.Length - 1 };
            var error = Assert.Throws<InvalidDataException>(() => ShapeCatalog.Open(archive, options));
            Assert.Contains("unpacked size", error.Message);

            byte[] forged = Gzip(payload);
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(forged.AsSpan(^4), 97 * 1024 * 1024);
            File.WriteAllBytes(archive, forged);
            var oversized = Assert.Throws<InvalidDataException>(() => ShapeCatalog.Open(archive));
            Assert.Contains("unpacked size", oversized.Message);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public void ShapeDetectionRequiresTheWholeRootName()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("<PolymeshTable />"));
        Assert.Equal(TdbFileKind.Unknown, TdbFile.DetectKind(stream));
    }

    internal static byte[] ShapeArchivePayload()
    {
        const string displayName = "Форма";
        return Concat(Entry("INFO", $"{displayName}\r\n{ArchiveShapeId}\r\n{ArchiveGeometryId}\r\n"),
            Entry($"{ArchiveShapeId}.xml", $"""
                <ImportPart><Info>
                  <Name>{displayName}</Name>
                  <BrepStorageId>{ArchiveGeometryId}</BrepStorageId>
                  <Guid>{ArchiveShapeId}</Guid>
                </Info></ImportPart>
                """),
            Entry($"{ArchiveGeometryId}.xml", Geometry));

        static byte[] Entry(string name, string text)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            byte[] header = Ascii(FormattableString.Invariant(
                $"<FileInfo><Name>{name}</Name><Size>{bytes.Length}</Size><Compressed>0</Compressed></FileInfo>\n"));
            return Concat(header, bytes);
        }
    }

    private static ModelPart Item(ModelPartFrame frame, int depth) =>
        new(1, Guid.Empty, 2, 5, 1, null, null, "", "", "", "", 1, 1, 1, "", new(2, 10, 20, 30), null, 0, null)
        {
            LocalFrame = frame,
            CatalogShapeId = new("d682c4b0-9364-47e7-8003-d65430ab4bfe"),
            CatalogShapeFrame = depth == 0 ? frame : null,
            HasCatalogShapeDepthTwo = depth == 2,
        };

    private static ShapeCatalog WritePlacementCatalog(DirectoryInfo folder)
    {
        var definitions = folder.CreateSubdirectory("Shapes");
        var geometries = folder.CreateSubdirectory("ShapeGeometries");
        File.WriteAllText(Path.Combine(definitions.FullName, "definition.xml"), """
            <ImportPart version="1.0"><Info>
              <Name>Test shape</Name>
              <BrepStorageId>e2a016f7-c480-4c34-8db9-c89d8f9b2164</BrepStorageId>
              <Guid>d682c4b0-9364-47e7-8003-d65430ab4bfe</Guid>
              <Extrema><MinPoint X="0" Y="0" Z="-3"/><MaxPoint X="2.5" Y="3" Z="3"/></Extrema>
              <BrepGeomType>2</BrepGeomType><Fingerprint>ABC</Fingerprint>
            </Info></ImportPart>
            """);
        File.WriteAllText(Path.Combine(geometries.FullName, "e2a016f7-c480-4c34-8db9-c89d8f9b2164.xml"),
            Geometry.Replace("<X>2.5</X><Y>0</Y><Z>0</Z>", "<X>2.5</X><Y>0</Y><Z>3</Z>")
                .Replace("<X>0</X><Y>3</Y><Z>0</Z>", "<X>0</X><Y>3</Y><Z>-3</Z>"));
        return ShapeCatalog.Open(folder.FullName);
    }
}
