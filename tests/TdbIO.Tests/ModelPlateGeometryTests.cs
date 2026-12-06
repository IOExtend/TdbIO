using System.Buffers.Binary;
using System.Text.Json;
using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public sealed class ModelPlateGeometryTests
{
    [Theory]
    [InlineData(0, 0f)]
    [InlineData(1, 0f)]
    [InlineData(2, 0f)]
    [InlineData(2, 2.75f)]
    [InlineData(2, -4f)]
    public void ConvertsBothPlateFacesFromTheStoredMidplane(int depthMode, float depthOffset)
    {
        var model = Open(depthMode: depthMode, depthOffset: depthOffset).ReadModel();
        var part = Assert.Single(model.Parts);
        Assert.Equal(depthMode == 0 && depthOffset == 0, part.HasDefaultPositioning);
        var plate = Assert.IsType<ModelPlateGeometry>(part.CenteredPlateGeometry);
        Assert.Equal(12.5, plate.Thickness);
        Assert.Equal(new ModelVector3D(1, 0, 0), plate.Normal);
        Assert.Equal([new(3.75, 20, 30), new(3.75, 100, 30), new(3.75, 100, 60), new(3.75, 20, 60)], plate.NegativeFace);
        Assert.Equal([new(16.25, 20, 30), new(16.25, 100, 30), new(16.25, 100, 60), new(16.25, 20, 60)], plate.PositiveFace);

        using var json = JsonDocument.Parse(model.ToJson());
        var geometry = json.RootElement.GetProperty("parts")[0].GetProperty("centeredPlateGeometry");
        Assert.Equal(12.5, geometry.GetProperty("thickness").GetDouble());
        Assert.Equal(16.25, geometry.GetProperty("positiveFace")[3].GetProperty("x").GetDouble());
    }

    [Fact]
    public void ExpandsAStoredSymmetricChamferOnBothFaces()
    {
        var model = Open(pointCode: 10, corner: new(5, 5, 0, 0)).ReadModel();
        var part = Assert.Single(model.Parts);
        var plate = Assert.IsType<ModelPlateGeometry>(part.CenteredPlateGeometry);
        Assert.Equal(4, part.StoredGeometry?.Points?.Count);
        Assert.Equal([new(3.75, 20, 30), new(3.75, 95, 30), new(3.75, 100, 35),
            new(3.75, 100, 60), new(3.75, 20, 60)], plate.NegativeFace);
        Assert.Equal([new(16.25, 20, 30), new(16.25, 95, 30), new(16.25, 100, 35),
            new(16.25, 100, 60), new(16.25, 20, 60)], plate.PositiveFace);

        using var json = JsonDocument.Parse(model.ToJson());
        var value = json.RootElement.GetProperty("parts")[0].GetProperty("centeredPlateGeometry");
        Assert.Equal(95, value.GetProperty("positiveFace")[1].GetProperty("y").GetDouble());
        Assert.Equal(35, value.GetProperty("positiveFace")[2].GetProperty("z").GetDouble());
    }

    [Theory]
    [InlineData(20, 95, 35, Math.PI / 2)]
    [InlineData(30, 100, 30, -Math.PI / 2)]
    public void ReadsCircularCornersInModelCoordinates(int code, double centerY, double centerZ, double sweep)
    {
        var model = Open(pointCode: code, corner: new(5, 0, 0, 0)).ReadModel();
        var plate = Assert.IsType<ModelPlateGeometry>(Assert.Single(model.Parts).CenteredPlateGeometry);
        var arc = Assert.Single(plate.Arcs);
        Assert.Equal(5, arc.Radius);
        Assert.Equal(1, arc.StartVertexIndex);
        Assert.Equal(sweep, arc.SweepRadians, 12);
        Assert.Equal(10, arc.Center.X, 12);
        Assert.Equal(centerY, arc.Center.Y, 12);
        Assert.Equal(centerZ, arc.Center.Z, 12);
        Assert.Equal(95, plate.NegativeFace[1].Y, 12);
        Assert.Equal(30, plate.NegativeFace[1].Z, 12);
        Assert.Equal(100, plate.NegativeFace[2].Y, 12);
        Assert.Equal(35, plate.NegativeFace[2].Z, 12);

        using var json = JsonDocument.Parse(model.ToJson());
        var value = json.RootElement.GetProperty("parts")[0].GetProperty("centeredPlateGeometry")
            .GetProperty("arcs")[0];
        Assert.Equal(1, value.GetProperty("startVertexIndex").GetInt32());
        Assert.Equal(sweep, value.GetProperty("sweepRadians").GetDouble(), 12);
        Assert.Equal(centerY, value.GetProperty("center").GetProperty("y").GetDouble(), 12);
    }

    [Theory]
    [InlineData(20, 31f, 0f, 0f)]
    [InlineData(20, 5f, 0f, 2f)]
    [InlineData(30, 5f, 5f, 0f)]
    public void KeepsUnsupportedCircularParametersInStoredGeometry(int code, float radius, float other, float height)
    {
        var part = Assert.Single(Open(pointCode: code, corner: new(radius, other, height, 0)).ReadModel().Parts);
        Assert.Null(part.CenteredPlateGeometry);
        Assert.Equal(radius, part.StoredGeometry?.Points?[1].CornerRadius);
    }

    [Theory]
    [InlineData(5f, 4f, 0f)]
    [InlineData(-5f, -5f, 0f)]
    [InlineData(5f, 5f, 2f)]
    [InlineData(31f, 31f, 0f)]
    public void PreservesUnsupportedChamferParametersWithoutCreatingAFace(float first, float second, float height)
    {
        var parameters = new GeometryListPointParameters(first, second, height, 0);
        var part = Assert.Single(Open(pointCode: 10, corner: parameters).ReadModel().Parts);
        Assert.Equal(parameters, part.StoredGeometry?.Points?[1].Parameters);
        Assert.Null(part.CenteredPlateGeometry);
    }

    [Fact]
    public void ReadsTheSignedBoundaryOfAChamferPastOneSide()
    {
        var model = Open(objType: 2, form: 2, pointCode: 10, corner: new(40, 40, 0, 0),
            depthMode: 2, depthOffset: 5, referenceOffset: -11.25).ReadModel();
        var part = Assert.Single(model.Parts);
        var plate = Assert.IsType<ModelPlateGeometry>(part.CenteredPlateGeometry);
        Assert.Equal(new ModelPlateChamferCrossing(2, 0.75), plate.ChamferCrossing);
        Assert.Equal([new(16.25, 60, 30), new(16.25, 100, 70), new(16.25, 100, 60),
            new(16.25, 20, 60), new(16.25, 20, 30)], plate.PositiveFace);
        Assert.Null(plate.ResolveConvexPrismGeometry());
        using var json = JsonDocument.Parse(model.ToJson());
        var crossing = json.RootElement.GetProperty("parts")[0].GetProperty("centeredPlateGeometry")
            .GetProperty("chamferCrossing");
        Assert.Equal(2, crossing.GetProperty("otherEdgeStartVertexIndex").GetInt32());
        Assert.Equal(0.75, crossing.GetProperty("chamferFraction").GetDouble());

        var displaced = Assert.Single(Open(objType: 2, form: 2, pointCode: 10, corner: new(40, 40, 0, 0),
            depthMode: 2, depthOffset: 5, referenceOffset: -10.25).ReadModel().Parts);
        Assert.Null(displaced.CenteredPlateGeometry);
    }

    [Fact]
    public void RejectsAdjacentChamfersThatOverlapOnTheirSharedEdge()
    {
        var part = Assert.Single(Open(pointCode: 10, corner: new(20, 20, 0, 0),
            nextChamferDistance: 20).ReadModel().Parts);
        Assert.Null(part.CenteredPlateGeometry);
    }

    [Theory]
    [InlineData(30.0, true)]
    [InlineData(29.9999995, true)]
    [InlineData(29.99999, false)]
    public void SharesTheTangentPointOfAdjacentCircularCorners(double height, bool supported)
    {
        var part = Assert.Single(Open(pointCode: 20, corner: new(15, 0, 0, 0), nextChamferDistance: 15,
            nextCornerCode: 20, contourHeight: height).ReadModel().Parts);
        Assert.Equal(15, part.StoredGeometry?.Points?[1].CornerRadius);
        if (!supported)
        {
            Assert.Null(part.CenteredPlateGeometry);
            return;
        }

        var plate = Assert.IsType<ModelPlateGeometry>(part.CenteredPlateGeometry);
        Assert.Equal(5, plate.PositiveFace.Count);
        Assert.Equal(2, plate.Arcs.Count);
        Assert.Equal([1, 2], plate.Arcs.Select(arc => arc.StartVertexIndex));
        Assert.All(plate.Arcs, arc => Assert.Equal(height / 2, arc.Radius, 12));
        Assert.Equal(100, plate.PositiveFace[2].Y, 12);
        Assert.Equal(30 + height / 2, plate.PositiveFace[2].Z, 12);
    }

    [Theory]
    [InlineData(0, 1e-8, -1e-8)]
    [InlineData(10, -1e-8, 1e-8)]
    public void ProjectsSmallNormalResidualsAndPreservesRawPoints(int code, double pointZ, double closingZ)
    {
        GeometryListPointParameters corner = code == 0 ? default : new(5, 5, 0, 0);
        var expected = Assert.IsType<ModelPlateGeometry>(Assert.Single(
            Open(pointCode: code, corner: corner).ReadModel().Parts).CenteredPlateGeometry);

        var part = Assert.Single(Open(pointCode: code, pointZ: pointZ, corner: corner,
            closingPointZ: closingZ).ReadModel().Parts);
        var plate = Assert.IsType<ModelPlateGeometry>(part.CenteredPlateGeometry);
        Assert.Equal(expected.NegativeFace.ToArray(), plate.NegativeFace);
        Assert.Equal(expected.PositiveFace.ToArray(), plate.PositiveFace);
        var points = Assert.IsAssignableFrom<IReadOnlyList<GeometryListPoint>>(part.StoredGeometry?.Points);
        Assert.Equal(pointZ, points[1].Position.Z);
        Assert.Equal(closingZ, points[^1].Position.Z);
    }

    [Theory]
    [InlineData(2e-8, null)]
    [InlineData(-2e-8, null)]
    [InlineData(0, -2e-8)]
    public void KeepsPointsOutsideThePlanarToleranceInStoredGeometry(double pointZ, double? closingZ)
    {
        var part = Assert.Single(Open(pointZ: pointZ, closingPointZ: closingZ).ReadModel().Parts);
        Assert.Null(part.CenteredPlateGeometry);
        Assert.NotNull(part.StoredGeometry?.Points);
    }

    [Theory]
    [InlineData(2, 0f, 1e-7, -6.25, 0, true)]
    [InlineData(2, 0f, -6e-8, -6.25, 0, true)]
    [InlineData(2, 0f, 2e-7, -6.25, 0, false)]
    [InlineData(2, 0f, 6e-8, 6.25, 0, false)]
    [InlineData(2, 0f, 6e-8, null, 0, false)]
    [InlineData(2, 2f, 6e-8, -6.25, 0, false)]
    [InlineData(1, 0f, 6e-8, -6.25, 0, false)]
    [InlineData(2, 0f, 6e-8, -6.25, 10, false)]
    public void ProjectsRoundoffForNumericSlabsWithAConfirmedPositiveFace(
        int depthMode, float depthOffset, double pointZ, double? referenceOffset, int pointCode, bool resolved)
    {
        GeometryListPointParameters corner = pointCode == 0 ? default : new(5, 5, 0, 0);
        var part = Assert.Single(Open(prefix: "", objType: 2, form: 82, depthMode: depthMode, depthOffset: depthOffset,
            pointZ: pointZ, pointCode: pointCode, corner: corner, referenceOffset: referenceOffset).ReadModel().Parts);
        using var stream = new MemoryStream(Gzip(ProfileCatalogPayload([], [], definitions: [])));
        var catalog = Assert.IsType<ProfileCatalogDocument>(TdbFile.Open(stream));

        Assert.Null(part.GetCenteredPlateGeometry(null));
        var raw = Assert.IsType<ModelPartGeometry>(part.StoredGeometry);
        Assert.Equal(pointZ, raw.Points![1].Position.Z);
        var plate = part.GetCenteredPlateGeometry(catalog);
        if (!resolved)
        {
            Assert.Null(plate);
            return;
        }
        Assert.NotNull(plate);
        Assert.All(plate.NegativeFace, point => Assert.Equal(3.75, point.X));
        Assert.All(plate.PositiveFace, point => Assert.Equal(16.25, point.X));
    }

    [Theory]
    [InlineData("12.5", false, false, 0, 0)]
    [InlineData("12.5", true, true, 0, 0)]
    [InlineData("12.5", true, false, 10, 0)]
    [InlineData("12.5", true, false, 0, 5)]
    [InlineData("12.5*20", true, false, 0, 0)]
    public void PreservesStoredDataForUnsupportedBasePlates(string profile, bool positions,
        bool moved, int pointCode, double pointZ)
    {
        var model = Open(profile, positions, moved, pointCode, pointZ).ReadModel();
        var part = Assert.Single(model.Parts);
        Assert.Null(part.CenteredPlateGeometry);
        Assert.Equal(4, part.StoredGeometry?.Points?.Count);
        using var json = JsonDocument.Parse(model.ToJson());
        Assert.False(json.RootElement.GetProperty("parts")[0].TryGetProperty("centeredPlateGeometry", out _));
    }

    [Theory]
    [InlineData(-1, 0f)]
    [InlineData(3, 0f)]
    [InlineData(0, 1f)]
    [InlineData(1, 1f)]
    [InlineData(2, float.NaN)]
    [InlineData(2, float.PositiveInfinity)]
    public void RejectsUnsupportedDepthSettings(int depthMode, float depthOffset)
    {
        var part = Assert.Single(Open(depthMode: depthMode, depthOffset: depthOffset).ReadModel().Parts);
        Assert.Null(part.CenteredPlateGeometry);
    }

    [Theory]
    [InlineData(2f, 8.25, false, 0, true)]
    [InlineData(-2f, 4.25, false, 0, true)]
    [InlineData(2f, 6.25, false, 0, false)]
    [InlineData(2f, null, false, 0, false)]
    [InlineData(2f, 8.25, true, 0, false)]
    [InlineData(2f, 8.25, false, 10, false)]
    [InlineData(float.PositiveInfinity, 8.25, false, 0, false)]
    public void ResolvesShiftedDepthFromTheStoredPlateOrigin(
        float depthOffset, double? referenceOffset, bool moved, int pointCode, bool resolved)
    {
        var part = Assert.Single(Open(objType: 2, form: 2, depthMode: 1, depthOffset: depthOffset,
            moved: moved, pointCode: pointCode, referenceOffset: referenceOffset).ReadModel().Parts);
        if (!resolved)
        {
            Assert.Null(part.CenteredPlateGeometry);
            return;
        }

        var plate = Assert.IsType<ModelPlateGeometry>(part.CenteredPlateGeometry);
        Assert.All(plate.NegativeFace, point => Assert.Equal(3.75, point.X));
        Assert.All(plate.PositiveFace, point => Assert.Equal(16.25, point.X));
    }

    [Theory]
    [InlineData(0, -2, -2, 0, true)]
    [InlineData(0, 2, 2, 0, true)]
    [InlineData(0, -2, 2, 0, false)]
    [InlineData(0, 2, 2, 10, false)]
    [InlineData(1, 2, 8.25, 10, true)]
    [InlineData(1, 2, 6.25, 10, false)]
    public void ReadsTheAnchoredMidplaneForSupportedDepthAndCornerCodes(
        int depthMode, float depthOffset, double referenceOffset, int pointCode, bool resolved)
    {
        var corner = pointCode == 10 ? new GeometryListPointParameters(5, 5, 0, 0) : default;
        var part = Assert.Single(Open(objType: 2, form: 2, depthMode: depthMode, depthOffset: depthOffset,
            pointCode: pointCode, corner: corner, referenceOffset: referenceOffset).ReadModel().Parts);
        if (!resolved)
        {
            Assert.Null(part.CenteredPlateGeometry);
            return;
        }

        var plate = Assert.IsType<ModelPlateGeometry>(part.CenteredPlateGeometry);
        Assert.Equal(pointCode == 10 ? 5 : 4, plate.PositiveFace.Count);
        Assert.All(plate.NegativeFace, point => Assert.Equal(3.75, point.X));
        Assert.All(plate.PositiveFace, point => Assert.Equal(16.25, point.X));
    }

    [Theory]
    [InlineData(0.000088, 0d, 0d, 100, true)]
    [InlineData(-0.000088, 0d, 0d, 100, true)]
    [InlineData(0.00011, 0d, 0d, 100, false)]
    [InlineData(0.000088, null, 0d, 100, false)]
    [InlineData(0.000088, 0d, null, 100, false)]
    [InlineData(0.000088, 0d, 6.25, 100, false)]
    [InlineData(0.000088, 0d, 0d, 90, false)]
    public void ProjectsLargerNormalResidualsOnlyWhenBothReferencesAnchorTheMidplane(
        double pointZ, double? firstOffset, double? endOffset, double endY, bool resolved)
    {
        var part = Assert.Single(Open(objType: 2, form: 2, pointZ: pointZ, referenceOffset: firstOffset,
            endReferenceOffset: endOffset, referenceEndY: endY).ReadModel().Parts);
        var stored = Assert.IsType<ModelPartGeometry>(part.StoredGeometry);
        Assert.Equal(pointZ, stored.Points![1].Position.Z);
        if (!resolved)
        {
            Assert.Null(part.CenteredPlateGeometry);
            return;
        }

        var plate = Assert.IsType<ModelPlateGeometry>(part.CenteredPlateGeometry);
        Assert.Equal(new ModelVector3D(16.25, 100, 30), plate.PositiveFace[1]);
        Assert.All(plate.NegativeFace, point => Assert.Equal(3.75, point.X));
        Assert.All(plate.PositiveFace, point => Assert.Equal(16.25, point.X));
    }

    [Theory]
    [InlineData(-6.25, -6.25, 100, 2, -0f, true)]
    [InlineData(-6.25, null, 100, 2, 0f, false)]
    [InlineData(null, -6.25, 100, 2, 0f, false)]
    [InlineData(-6.25, -6.25, 90, 2, 0f, false)]
    [InlineData(6.25, 6.25, 100, 2, 0f, false)]
    [InlineData(-6.25, -6.25, 100, 2, 1f, false)]
    [InlineData(-6.25, -6.25, 100, 0, 0f, false)]
    public void ReadsPlaneOneDepthTwoOnlyWhenBothReferencesAnchorThePositiveEdge(
        double? startOffset, double? endOffset, double endY, int depthMode, float depthOffset, bool resolved)
    {
        var part = Assert.Single(Open(objType: 2, form: 2, moved: true, depthMode: depthMode, depthOffset: depthOffset,
            referenceOffset: startOffset, endReferenceOffset: endOffset, referenceEndY: endY).ReadModel().Parts);
        if (!resolved)
        {
            Assert.Null(part.CenteredPlateGeometry);
            Assert.NotNull(part.StoredGeometry);
            return;
        }

        var plate = Assert.IsType<ModelPlateGeometry>(part.CenteredPlateGeometry);
        Assert.Equal(new ModelVector3D(16.25, 20, 30), plate.PositiveFace[0]);
        Assert.Equal(new ModelVector3D(16.25, 100, 30), plate.PositiveFace[1]);
        Assert.All(plate.NegativeFace, point => Assert.Equal(3.75, point.X));
    }

    [Theory]
    [InlineData(2, 1, 82, 0, true)]
    [InlineData(2, 2, 82, 0, true)]
    [InlineData(2, 2, 82, 1, false)]
    [InlineData(2, 2, 82, 2, false)]
    [InlineData(2, 2, 2, 0, false)]
    [InlineData(11, 1, 82, 0, true)]
    [InlineData(11, 1, 82, 1, false)]
    [InlineData(11, 1, 82, 2, false)]
    [InlineData(11, 0, 2, 0, true)]
    [InlineData(11, 0, 2, 1, false)]
    [InlineData(11, 0, 2, 2, false)]
    [InlineData(11, 1, 2, 0, false)]
    public void ResolvesNumericSlabThicknessWithAnUnambiguousCatalog(
        int type, int mode, int form, int collision, bool resolved)
    {
        var part = Assert.Single(Open(depthMode: mode, prefix: "", objType: type, form: form, identityType: type).ReadModel().Parts);
        using var stream = new MemoryStream(Gzip(ProfileCatalogPayload(
            collision == 1 ? [CatalogName(7, Ascii("12.5"))] : [],
            [],
            collision == 2 ? [CatalogDefinition("12.5")] : [])));
        var catalog = Assert.IsType<ProfileCatalogDocument>(TdbFile.Open(stream));

        Assert.Null(part.CenteredPlateGeometry);
        Assert.Null(part.GetCenteredPlateGeometry(null));
        var plate = part.GetCenteredPlateGeometry(catalog);
        if (resolved)
        {
            Assert.NotNull(plate);
            Assert.Equal(12.5, plate.Thickness);
            Assert.All(plate.PositiveFace, point => Assert.Equal(16.25, point.X));
            Assert.All(plate.NegativeFace, point => Assert.Equal(3.75, point.X));
        }
        else
        {
            Assert.Null(plate);
        }
    }

    [Theory]
    [InlineData(-6.25, -6.25, 100, false, true)]
    [InlineData(-6.25, -6.25, 100, true, false)]
    [InlineData(-6.25, null, 100, false, false)]
    [InlineData(-6.25, -6.25, 99, false, false)]
    [InlineData(6.25, 6.25, 100, false, false)]
    public void ResolvesNumericPlateToolsWithBothPositiveEdgeReferences(
        double? startOffset, double? endOffset, double endY, bool catalogCollision, bool resolved)
    {
        var part = Assert.Single(Open(prefix: "", objType: 11, form: 2, identityType: 11, moved: true, depthMode: 2,
            referenceOffset: startOffset, endReferenceOffset: endOffset, referenceEndY: endY).ReadModel().Parts);
        using var stream = new MemoryStream(Gzip(ProfileCatalogPayload(
            catalogCollision ? [CatalogName(7, Ascii("12.5"))] : [])));
        var catalog = Assert.IsType<ProfileCatalogDocument>(TdbFile.Open(stream));

        Assert.Null(part.GetCenteredPlateGeometry(null));
        var plate = part.GetCenteredPlateGeometry(catalog);
        Assert.Equal(resolved, plate is not null);
        if (plate is not null)
        {
            Assert.Equal(new ModelVector3D(16.25, 20, 30), plate.PositiveFace[0]);
            Assert.Equal(new ModelVector3D(16.25, 100, 30), plate.PositiveFace[1]);
            Assert.All(plate.NegativeFace, point => Assert.Equal(3.75, point.X));
        }
    }

    [Theory]
    [InlineData(2, 0, 0, true)]
    [InlineData(2, 0, int.MinValue, true)]
    [InlineData(2, int.MinValue, 0, false)]
    [InlineData(11, 0, 0, true)]
    [InlineData(11, 0, int.MinValue, false)]
    public void PreservesTheStoredZeroSignatureForCenteredPlatesAndTools(
        int type, int planeOffsetBits, int depthOffsetBits, bool supported)
    {
        float depthOffset = BitConverter.Int32BitsToSingle(depthOffsetBits);
        var part = Assert.Single(Open(objType: type, form: 2, identityType: type, depthOffset: depthOffset,
            planeOffsetBits: planeOffsetBits).ReadModel().Parts);

        Assert.Equal(supported, part.CenteredPlateGeometry is not null);
    }

    [Theory]
    [InlineData(11, 2, 0, true)]
    [InlineData(11, 82, 0, false)]
    [InlineData(11, 2, 1, false)]
    [InlineData(2, 2, 0, false)]
    public void DecodesCenteredPlateCutOperands(int attributeType, int form, int depthMode, bool supported)
    {
        var model = Open(objType: attributeType, form: form, depthMode: depthMode, identityType: 11).ReadModel();
        var operand = Assert.Single(model.Parts);
        Assert.NotNull(operand.StoredGeometry);
        Assert.Equal(supported, operand.CenteredPlateGeometry is not null);
        if (operand.CenteredPlateGeometry is { } plate)
        {
            Assert.Equal(12.5, plate.Thickness);
            Assert.Equal(3.75, plate.NegativeFace[0].X);
            Assert.Equal(16.25, plate.PositiveFace[0].X);
        }
    }

    [Theory]
    [InlineData(2, 7, 7, 0, true)]
    [InlineData(2, -7, -7, 0, true)]
    [InlineData(62, -7, -7, 0, true)]
    [InlineData(62, 7, 8, 0, false)]
    [InlineData(62, 0, 0, 1, false)]
    [InlineData(82, 7, 7, 0, false)]
    public void ResolvesPolygonalCutAtItsAlreadyPositionedMidplane(int form, float offset, double referenceOffset,
        int mode, bool supported)
    {
        var model = Open(prefix: "BL", objType: 11, form: form, identityType: 11,
            depthMode: mode, depthOffset: offset, referenceOffset: referenceOffset).ReadModel();
        var cutter = Assert.Single(model.Parts).CenteredPlateGeometry;
        if (!supported)
        {
            Assert.Null(cutter);
            return;
        }
        Assert.NotNull(cutter);
        Assert.Equal(12.5, cutter.Thickness);
        Assert.All(cutter.NegativeFace, p => Assert.Equal(3.75, p.X));
        Assert.All(cutter.PositiveFace, p => Assert.Equal(16.25, p.X));
    }

    [Theory]
    [InlineData(true, 2, 0, true)]
    [InlineData(false, 2, 0, false)]
    [InlineData(true, 82, 0, false)]
    [InlineData(true, 2, 2, false)]
    public void ReadsOnlyTheConfirmedTriangularBevelSignature(bool triangular, int form, int depth, bool supported)
    {
        var model = Open(objType: 39, form: form, identityType: 39, depthMode: depth, triangular: triangular).ReadModel();
        var operand = Assert.Single(model.Parts);
        var link = new ModelPartGeometryOperation(new(1, 39, 99, operand.Id, "", 0), operand);
        Assert.Equal(supported, link.IsBevelCut);
        Assert.Equal(supported, link.IsCut);
        Assert.Equal(supported, link.ResolveFiniteCutPrismGeometry() is not null);
        if (!supported)
        {
            Assert.Null(operand.CenteredPlateGeometry);
            return;
        }
        var bevel = Assert.IsType<ModelPlateGeometry>(operand.CenteredPlateGeometry);
        Assert.Equal(3, bevel.NegativeFace.Count);
        Assert.Equal(12.5, bevel.Thickness);
        Assert.Equal(new ModelVector3D(1, 0, 0), bevel.Normal);
        Assert.All(bevel.NegativeFace, p => Assert.Equal(3.75, p.X));
        Assert.All(bevel.PositiveFace, p => Assert.Equal(16.25, p.X));
    }

    private static Db1Document Open(string thickness = "12.5", bool positions = true, bool moved = false,
        int pointCode = 0, double pointZ = 0, int depthMode = 0, float depthOffset = 0,
        GeometryListPointParameters corner = default, float nextChamferDistance = 0, double? closingPointZ = null,
        string prefix = "PL", int objType = 0, int form = 0, int identityType = 2, double? referenceOffset = null,
        int nextCornerCode = 10, double contourHeight = 30, bool triangular = false, double? endReferenceOffset = null,
        double referenceEndY = 100, int planeOffsetBits = 0)
    {
        var identity = new byte[72];
        Le32(15).CopyTo(identity, 0);
        Le32(identityType).CopyTo(identity, 28);
        Le32(1).CopyTo(identity, 32);
        var part = Concat(Le32(15), Le32(31), Le32(41), new byte[8], Le32(51), Le32(61), new byte[4],
            Double(10), Double(20), Double(30), Double(80));
        if (referenceOffset.HasValue) Le32(91).CopyTo(part, 12);
        if (endReferenceOffset.HasValue) Le32(92).CopyTo(part, 16);
        var attributes = new byte[372];
        Le32(31).CopyTo(attributes, 0);
        Le32(objType).CopyTo(attributes, 4);
        Le32(form).CopyTo(attributes, 8);
        Ascii(prefix).CopyTo(attributes, 116);
        Le32(71).CopyTo(attributes, 180);
        var axes = Concat(Double(0), Double(1), Double(0), Double(0), Double(0), Double(1), Le32(61));
        var parameters = new byte[45];
        Le32(71).CopyTo(parameters, 0);
        Ascii(thickness).CopyTo(parameters, 16);
        var node = Concat(Le32(51), Le32(0), Le32(1), Le32(0), Le32(81), Le32(0));
        var points = new byte[456];
        Le32(81).CopyTo(points, 0);
        Double(80).CopyTo(points, 24);
        Double(80).CopyTo(points, 32);
        Double(contourHeight).CopyTo(points, 112);
        Double(contourHeight).CopyTo(points, 120);
        Double(pointZ).CopyTo(points, 184);
        Le32(pointCode).CopyTo(points, 340);
        BinaryPrimitives.WriteSingleLittleEndian(points.AsSpan(260), corner.Field256);
        BinaryPrimitives.WriteSingleLittleEndian(points.AsSpan(300), corner.Field296);
        BinaryPrimitives.WriteSingleLittleEndian(points.AsSpan(380), corner.Field376);
        BinaryPrimitives.WriteSingleLittleEndian(points.AsSpan(420), corner.Field416);
        if (nextChamferDistance != 0)
        {
            Le32(nextCornerCode).CopyTo(points, 344);
            BinaryPrimitives.WriteSingleLittleEndian(points.AsSpan(264), nextChamferDistance);
            if (nextCornerCode == 10)
                BinaryPrimitives.WriteSingleLittleEndian(points.AsSpan(304), nextChamferDistance);
        }
        int endOffset = triangular ? 348 : 352;
        if (closingPointZ is { } closingZ)
        {
            Double(closingZ).CopyTo(points, 208);
            endOffset += 4;
        }
        Le32(int.MaxValue).CopyTo(points, endOffset);

        var sections = new List<byte[]>
        {
            Db1Section(null, 4, [1]),
            Section(1, identity),
            Section(10, part),
            Section(36, points),
            Section(44, attributes),
            Section(47, axes),
            Section(50, parameters),
            Section(127, node),
        };
        var references = new List<(byte Marker, byte[] Body, int A, int B)>();
        if (referenceOffset is double start)
            references.Add((4, Concat(Le32(91), Le32(0), Double(10 - start), Double(20), Double(30)), 1, 2));
        if (endReferenceOffset is double end)
            references.Add((4, Concat(Le32(92), Le32(0), Double(10 - end), Double(referenceEndY), Double(30)), 2, 3));
        if (references.Count != 0) sections.Add(Db1Section(13, 32, [1], references.ToArray()));
        if (positions)
        {
            var positioning = new byte[52];
            Le32(41).CopyTo(positioning, 0);
            positioning[28] = moved ? (byte)1 : (byte)0;
            Le32(planeOffsetBits).CopyTo(positioning, 32);
            Le32(depthMode).CopyTo(positioning, 44);
            BinaryPrimitives.WriteSingleLittleEndian(positioning.AsSpan(48), depthOffset);
            sections.Add(Section(119, positioning));
        }

        using var stream = new MemoryStream(Gzip(Db1TablesPayload([.. sections])));
        return Assert.IsType<Db1Document>(TdbFile.Open(stream));
    }

    private static byte[] Section(int key, byte[] body) => Db1Section(key, body.Length, [1], (4, body, 1, 2));

    private static byte[] Double(double value) => Le64(BitConverter.DoubleToUInt64Bits(value));
}
