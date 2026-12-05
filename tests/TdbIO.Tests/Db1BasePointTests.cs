using System.Buffers.Binary;
using System.Text;
using TdbIO.Internal;
using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public sealed class Db1BasePointTests
{
    private static readonly Guid ProjectGuid = new("516ecadd-1a0a-4b2c-aa28-90d6801fea4b");
    private static readonly Guid OtherGuid = new("274d1489-f5c8-4c92-b405-fa5db0004bd4");

    [Fact]
    public void ReadsActiveBasePointsAndResolvesTheProjectPoint()
    {
        var doc = Open(
            Db1Section(130, 928, [1],
                (4, Point(21, OtherGuid, "Other"), 4, 5),
                (12, Point(22, ProjectGuid, "Deleted"), 6, 7),
                (4, Point(23, ProjectGuid, "Référence"), 8, 9)),
            Db1Section(34, 1536, [1], (4, Project(ProjectGuid), 4, 8)));

        var points = doc.ReadBasePoints();
        Assert.Equal([21, 23], points.Select(point => point.Id));
        Assert.False(points[0].IsProjectBasePoint);
        var point = points[1];
        Assert.True(point.IsProjectBasePoint);
        Assert.Equal(ProjectGuid, point.Guid);
        Assert.Equal("imported-id", point.InitialGuid);
        Assert.Equal("Référence", point.Name);
        Assert.Equal("Survey point", point.Description);
        Assert.Equal("Site coordinates", point.CoordinateSystem);
        Assert.Equal(10123.625, point.NorthSouth);
        Assert.Equal(-9876.375, point.EastWest);
        Assert.Equal(512.5, point.Elevation);
        Assert.Equal(62.125, point.Latitude);
        Assert.Equal(12.625, point.Longitude);
        Assert.Equal(new ModelVector3D(1, 2, 3), point.ModelLocation);
        Assert.Equal(-0.75, point.AngleToNorthRadians);
        Assert.Equal(9L, point.Row.DeletionTimeId);
        Assert.Equal(ProjectGuid, doc.ReadProjectInfo()!.ProjectBasePointGuid);
    }

    [Fact]
    public void PreservesAnAmbiguousProjectPointReference()
    {
        var doc = Open(
            Db1Section(34, 1536, [1], (4, Project(ProjectGuid), 4, 8)),
            Db1Section(130, 928, [1],
                (4, Point(21, ProjectGuid, "First"), 4, 5),
                (4, Point(23, ProjectGuid, "Second"), 8, 9)));

        Assert.Equal(ProjectGuid, doc.ReadProjectInfo()!.ProjectBasePointGuid);
        Assert.All(doc.ReadBasePoints(), point => Assert.False(point.IsProjectBasePoint));
    }

    [Theory]
    [InlineData(0, 250, -120)]
    [InlineData(Math.PI / 2, -120, -250)]
    [InlineData(-Math.PI / 2, 120, 250)]
    public void ConvertsGlobalCoordinatesInBothDirections(double angle, double eastOffset, double northOffset)
    {
        var body = Point(21, OtherGuid, "Other");
        BinaryPrimitives.WriteDoubleLittleEndian(body.AsSpan(920), angle);
        var doc = Open(Db1Section(130, 928, [1], (4, body, 4, 5)));
        var point = Assert.Single(doc.ReadBasePoints());
        var origin = point.ModelLocation;
        var baseOrigin = new ModelVector3D(point.EastWest, point.NorthSouth, point.Elevation);
        var model = new ModelVector3D(origin.X + 250, origin.Y - 120, origin.Z + 11);
        var coordinates = new ModelVector3D(baseOrigin.X + eastOffset, baseOrigin.Y + northOffset, baseOrigin.Z + 11);

        Assert.Equal(baseOrigin, point.ToBasePointCoordinates(origin));
        Assert.Equal(origin, point.ToModelCoordinates(baseOrigin));
        AssertCoordinates(coordinates, point.ToBasePointCoordinates(model));
        AssertCoordinates(model, point.ToModelCoordinates(coordinates));

        static void AssertCoordinates(ModelVector3D expected, ModelVector3D actual)
        {
            Assert.Equal(expected.X, actual.X, 9);
            Assert.Equal(expected.Y, actual.Y, 9);
            Assert.Equal(expected.Z, actual.Z, 9);
        }
    }

    [Fact]
    public void ReportsTheFileOffsetOfAnInvalidBasePointGuid()
    {
        var body = Point(21, OtherGuid, "First");
        body[4] = (byte)'Z';
        var doc = Open(Db1Section(130, 928, [1], (4, body, 4, 5)));
        var row = Assert.Single(doc.ReadTables().Single(section => section.Key == 130).Rows);

        var error = Assert.Throws<InvalidDataException>(() => doc.ReadBasePoints());

        Assert.Equal(row.Offset + 5, error.Data[FormatError.OffsetKey]);
    }

    private static Db1Document Open(params byte[][] sections) =>
        Db1Document.Create(Db1TablesPayload([Db1Section(null, 4, [1]), .. sections]), Encoding.Latin1);

    private static byte[] Point(int id, Guid guid, string name)
    {
        var body = new byte[928];
        Le32(id).CopyTo(body, 0);
        Ascii(guid.ToString("D")).CopyTo(body, 4);
        Ascii("imported-id").CopyTo(body, 43);
        Encoding.Latin1.GetBytes(name).CopyTo(body, 82);
        Ascii("Survey point").CopyTo(body, 338);
        Ascii("Site coordinates").CopyTo(body, 594);
        double[] values = [10123.625, -9876.375, 512.5, 62.125, 12.625, 1, 2, 3, -0.75];
        for (int index = 0; index < values.Length; index++)
            BinaryPrimitives.WriteDoubleLittleEndian(body.AsSpan(856 + index * sizeof(double)), values[index]);
        return body;
    }

    private static byte[] Project(Guid pointGuid)
    {
        var body = new byte[1536];
        Ascii(pointGuid.ToString("D")).CopyTo(body, 1074);
        return body;
    }
}
