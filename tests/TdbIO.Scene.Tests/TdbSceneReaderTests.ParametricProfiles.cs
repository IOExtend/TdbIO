using IOScene;
using TdbIO.Tests;
using Xunit;

namespace TdbIO.Scene.Tests;

public sealed partial class TdbSceneReaderTests
{
    [Theory]
    [InlineData("HI", "400-15-20*300", 0, 0, 0, 0, 17400, 0.4, 0.3)]
    [InlineData("HI", "500-12-25*250-15*350", 1, 0, 250, 0, 17020, 0.5, 0.35)]
    [InlineData("T", "200-10-15-150", 0, 1, 0, 75, 4100, 0.2, 0.15)]
    [InlineData("C", "200*60*3", 2, 0, -100, 0, 942, 0.2, 0.06)]
    [InlineData("Z", "200*60*3", 0, 0, 0, 0, 771, 0.2, 0.06)]
    [InlineData("Z", "200*60*3", 0, 1, 0, 30, 771, 0.2, 0.06)]
    public void ExtrudesParametricProfilesFromTheirNames(string prefix, string parameters, int plane, int depth,
        double frameY, double frameZ, double area, double height, double width)
    {
        using var stream = new MemoryStream(Synthetic.ParametricProfilePartDb1(prefix, parameters, plane, depth,
            frameY: frameY, frameZ: frameZ));
        var model = Assert.IsType<Db1Document>(TdbFile.Open(stream)).ReadModel();

        var result = TdbSceneReader.Read(model);
        var mesh = Assert.Single(result.Document.Geometries);

        Assert.Equal(1, result.ParametricProfileCount);
        Assert.Equal(0, result.ProxyBoxCount);
        Assert.Equal(area * 1000 * 1e-9, ClosedVolume(mesh, Vector3d.UnitX), 12);
        Assert.Equal(1, mesh.Vertices.Max(point => point.X) - mesh.Vertices.Min(point => point.X), 12);
        Assert.Equal(height, mesh.Vertices.Max(point => point.Y) - mesh.Vertices.Min(point => point.Y), 12);
        Assert.Equal(width, mesh.Vertices.Max(point => point.Z) - mesh.Vertices.Min(point => point.Z), 12);
        Assert.Equal(frameY / 1000, (mesh.Vertices.Max(point => point.Y) + mesh.Vertices.Min(point => point.Y)) / 2, 12);
        Assert.Equal(frameZ / 1000, (mesh.Vertices.Max(point => point.Z) + mesh.Vertices.Min(point => point.Z)) / 2, 12);
    }

    [Fact]
    public void OpensParametricChannelsTowardPositiveLocalZ()
    {
        using var stream = new MemoryStream(Synthetic.ParametricProfilePartDb1("C", "200*60*3"));
        var model = Assert.IsType<Db1Document>(TdbFile.Open(stream)).ReadModel();
        var mesh = Assert.Single(TdbSceneReader.Read(model).Document.Geometries);

        // The web lies on the negative Z side; the inner face of the web is 3 mm in from it.
        Assert.Contains(mesh.Vertices, point => Math.Abs(point.Z + 0.027) < 1e-12 && Math.Abs(Math.Abs(point.Y) - 0.097) < 1e-12);
        Assert.DoesNotContain(mesh.Vertices, point => Math.Abs(point.Z - 0.027) < 1e-12);
    }

    [Theory]
    [InlineData("HK", "400-15-20*300-100", 0)]
    [InlineData("HI", "400-15-20*300", 120)]
    public void KeepsAProxyBoxForUnsupportedOrUnconfirmedParametricProfiles(string prefix, string parameters, double frameY)
    {
        using var stream = new MemoryStream(Synthetic.ParametricProfilePartDb1(prefix, parameters, frameY: frameY));
        var model = Assert.IsType<Db1Document>(TdbFile.Open(stream)).ReadModel();

        var result = TdbSceneReader.Read(model);

        Assert.Equal(0, result.ParametricProfileCount);
        Assert.Equal(1, result.ProxyBoxCount);
    }
}
