using System.Text;
using System.Text.Json;
using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public sealed class ShapeDocumentTests
{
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

    [Theory]
    [InlineData("<Index>5</Index>", "<Index>6</Index>", "shape vertex index")]
    [InlineData("<Index>5</Index>", "", "at least three")]
    [InlineData("<X>2.5</X>", "<X>NaN</X>", "finite coordinate")]
    [InlineData("</Polymesh>", "</Polymesh><Other />", "invalid shape XML")]
    public void RejectsMalformedShapeGeometryWithAnOffset(string find, string replacement, string message)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(Geometry.Replace(find, replacement)));
        var error = Assert.Throws<InvalidDataException>(() => TdbFile.Open(stream));
        Assert.Contains(message, error.Message);
        Assert.True(Assert.IsType<long>(error.Data["Offset"]) > 0);
    }

    [Fact]
    public void ShapeDetectionRequiresTheWholeRootName()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("<PolymeshTable />"));
        Assert.Equal(TdbFileKind.Unknown, TdbFile.DetectKind(stream));
    }
}
