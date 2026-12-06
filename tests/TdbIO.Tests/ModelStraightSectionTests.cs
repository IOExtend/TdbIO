using System.Globalization;
using System.Text.Json;
using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public sealed class ModelStraightSectionTests
{
    [Theory]
    [InlineData(60, 1, 0, 30, 0, true)]
    [InlineData(60, 1, 1, 30, 40, true)]
    [InlineData(60, 1, 1, 30, 0, false)]
    [InlineData(60, 0, 0, 30, 0, false)]
    [InlineData(60, 1, 2, 30, 0, false)]
    [InlineData(50, 1, 0, 30, 0, false)]
    public void ResolvesFixedForm60ProfileWhenTheSavedOriginMatchesThePositioning(
        int form, int plane, int depth, double originHeight, double originDepth, bool resolved)
    {
        var part = Assert.Single(Open("P", "12(60X80)", form, plane, depth, 0, 0, 0, startOffset: 0,
            endOffset: 0, frameHeight: originHeight, frameDepth: originDepth).ReadModel().Parts);
        using var stream = new MemoryStream(Gzip(CatalogOutlinePayload()));
        var catalog = Assert.IsType<ProfileCatalogDocument>(TdbFile.Open(stream));

        Assert.Equal(OutlineProfileName, part.Profile);
        Assert.Null(part.GetCatalogOutline(null));
        Assert.Equal(resolved, part.GetCatalogOutline(catalog) is not null);
        Assert.Null(part.ResolveCatalogOutlineMemberGeometry(null));
        var member = part.ResolveCatalogOutlineMemberGeometry(catalog);
        if (!resolved)
        {
            Assert.Null(member);
            return;
        }

        var geometry = Assert.IsType<ModelCatalogOutlineMemberGeometry>(member);
        Assert.Same(part.GetCatalogOutline(catalog), geometry.Outline);
        Assert.Equal(new ModelVector3D(0, originHeight, originDepth), geometry.StartOrigin);
        Assert.Equal(new ModelVector3D(1000, originHeight, originDepth), geometry.EndOrigin);
        Assert.Equal(new ModelVector3D(1, 0, 0), geometry.Axis);
        Assert.Equal(new ModelVector3D(0, 0, 1), geometry.SectionXAxis);
        Assert.Equal(new ModelVector3D(0, 1, 0), geometry.SectionYAxis);
    }

    [Theory]
    [InlineData(0, 0, true)]
    [InlineData(1, 0, false)]
    [InlineData(0, 1, false)]
    public void ResolvesCenteredNamedOutlinesWhenTheFrameStartsAtTheStoredReference(int plane, double frameHeight,
        bool supported)
    {
        var part = Assert.Single(Open("", CenteredOutlineProfileName, 10, plane, 0, 0, 0, 0, startOffset: 0,
            endOffset: 0, frameHeight: frameHeight).ReadModel().Parts);
        using var stream = new MemoryStream(Gzip(CenteredOutlinePayload()));
        var catalog = Assert.IsType<ProfileCatalogDocument>(TdbFile.Open(stream));

        var result = part.ResolveCatalogOutlineMemberGeometry(catalog);
        Assert.Equal(supported, result.HasValue);
        if (result is { } member)
        {
            Assert.Equal(default, member.StartOrigin);
            Assert.Equal(new ModelVector3D(1000, 0, 0), member.EndOrigin);
            Assert.Equal(new ProfileCatalogCircle(default, 20), member.Outline.OuterCircle);
        }
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1000, 1)]
    [InlineData(-1000, 0)]
    public void RejectsCatalogOutlineExtrusionWhenTheReferenceAxisDisagrees(double endX, double endY)
    {
        var part = Assert.Single(Open("P", "12(60X80)", 60, 1, 0, 0, 0, 0, startOffset: 0, endOffset: 0,
            frameHeight: 30, endX: endX, endY: endY).ReadModel().Parts);
        using var stream = new MemoryStream(Gzip(CatalogOutlinePayload()));
        var catalog = Assert.IsType<ProfileCatalogDocument>(TdbFile.Open(stream));

        Assert.NotNull(part.GetCatalogOutline(catalog));
        Assert.Null(part.ResolveCatalogOutlineMemberGeometry(catalog));
    }

    [Theory]
    [InlineData(50, 0, 0, 15f, 15d, true)]
    [InlineData(50, 0, 0, -15f, -15d, true)]
    [InlineData(50, 0, 0, 15f, 10d, false)]
    [InlineData(50, 0, 0, 15f, null, false)]
    [InlineData(50, 0, 0, float.PositiveInfinity, 15d, false)]
    [InlineData(50, 1, 0, 15f, 15d, false)]
    [InlineData(50, 0, 1, 15f, 15d, false)]
    [InlineData(10, 0, 0, 15f, 15d, false)]
    public void ReadsRoundDepthOffsetWhenTheStoredOriginConfirmsIt(int form, int plane, int depth,
        float shift, double? originZ, bool resolved)
    {
        var model = Open("D", "80", form, plane, depth, 0, 0, shift, startOffset: 0, endOffset: 0,
            frameHeight: originZ.HasValue ? 0 : null, frameDepth: originZ.GetValueOrDefault()).ReadModel();
        var part = Assert.Single(model.Parts);
        Assert.Equal(new ModelRoundSection(80, 0), part.RoundSection);
        Assert.Equal(resolved ? shift : (double?)null, part.RoundSectionDepthOffset);

        using var json = JsonDocument.Parse(model.ToJson());
        var section = json.RootElement.GetProperty("parts")[0].GetProperty("roundSection");
        Assert.Equal(resolved, section.TryGetProperty("depthOffset", out var offset));
        if (resolved) Assert.Equal(shift, offset.GetDouble());
    }

    [Theory]
    [InlineData("8*120", 10, 0, 2, 0, -7, 10, -7, -14, true)]
    [InlineData("120*8", 0, 0, 1, 0, -7, 0, -7, 4, true)]
    [InlineData("8*120", 10, 2, 1, 0, -12, 3, -48, 7, true)]
    [InlineData("8*120", 10, 2, 2, 0, -12, 3, -48, -7, true)]
    [InlineData("8*120", 10, 0, 1, 0, 10, 3, 10, 7, true)]
    [InlineData("8*120", 10, 1, 1, 0, -60, 0, 0, 4, true)]
    [InlineData("8*120", 10, 0, 0, 0, 0, 0, 0, 0, false)]
    [InlineData("8*120", 10, 2, 1, 1, 0, 0, 0, 0, false)]
    public void ReadsRectangleAndDecodesOnlySupportedPlacement(string parameters, int form, int plane, int depth,
        int rotation, float heightShift, float depthShift, double shiftY, double shiftZ, bool resolved)
    {
        var model = Open("PL", parameters, form, plane, depth, rotation, heightShift, depthShift).ReadModel();
        var part = Assert.Single(model.Parts);
        Assert.Equal(new ModelRectangularSection(120, 8), part.RectangularSection);
        Assert.Equal(resolved ? new ModelRectangularSectionPlacement(-25, 12, shiftY, shiftZ) : null,
            part.RectangularSectionPlacement);

        using var json = JsonDocument.Parse(model.ToJson());
        var item = json.RootElement.GetProperty("parts")[0];
        Assert.Equal(120, item.GetProperty("rectangularSection").GetProperty("height").GetDouble());
        Assert.Equal(resolved, item.TryGetProperty("rectangularSectionPlacement", out var placement));
        if (resolved) Assert.Equal(shiftZ, placement.GetProperty("widthOffset").GetDouble());
    }

    [Theory]
    [InlineData("", "PL8*120", 10)]
    [InlineData("PL", "8", 10)]
    [InlineData("PL", "8*120*2", 10)]
    [InlineData("PL", "8*0", 0)]
    [InlineData("PL", "8*120", 60)]
    public void UnsupportedProfileOmitsRectangleAndPlacement(string prefix, string parameters, int form)
    {
        var part = Assert.Single(Open(prefix, parameters, form, 0, 1, 0, 0, 0).ReadModel().Parts);
        Assert.Null(part.RectangularSection);
        Assert.Null(part.RectangularSectionPlacement);
    }

    [Theory]
    [InlineData("80.5X120", 0, 0, 0, 0, 80.5, 120, -10, 20, true, true)]
    [InlineData("80*120", 10, 0, 1, 0, 80, 120, -10, 80, true, true)]
    [InlineData("80*120", 30, 0, 0, 0, 80, 120, -10, 20, true, true)]
    [InlineData("80*120", 40, 2, 2, 0, 80, 120, -30, -80, true, true)]
    [InlineData("80*120", 50, 2, 0, 0, 80, 120, -30, 20, true, true)]
    [InlineData("80*120", 70, 1, 0, 0, 80, 120, 30, 20, true, true)]
    [InlineData("80*120", 50, 1, 0, -3, 80, 120, 0, 0, true, false)]
    [InlineData("80*120", 70, 1, 3, 0, 80, 120, 0, 0, true, false)]
    [InlineData("80X120", 50, 1, 0, 0, 0, 0, 0, 0, false, false)]
    [InlineData("80*120", 82, 0, 0, 0, 0, 0, 0, 0, false, false)]
    [InlineData("80X120*8", 0, 1, 0, 0, 0, 0, 0, 0, false, false)]
    public void NumericRectangleKeepsTheStoredAxisOrder(string parameters, int form, int plane, int depth,
        float start, double height, double width, double y, double z, bool hasSize, bool positioned)
    {
        var model = Open("", parameters, form, plane, depth, 0, -10, 20, start, endOffset: 0).ReadModel();
        var part = Assert.Single(model.Parts);
        Assert.Equal(hasSize ? new ModelRectangularSection(height, width) : null, part.RectangularSection);
        Assert.Equal(positioned ? new ModelRectangularSectionPlacement(0, 0, y, z) : null,
            part.RectangularSectionPlacement);

        using var json = JsonDocument.Parse(model.ToJson());
        var item = json.RootElement.GetProperty("parts")[0];
        Assert.Equal(hasSize, item.TryGetProperty("rectangularSection", out _));
        Assert.Equal(positioned, item.TryGetProperty("rectangularSectionPlacement", out _));
    }

    [Theory]
    [InlineData("90*12", 0, 0, 0, 0d, 0, true)]
    [InlineData("12X90", 10, 0, 0, 0d, 0, true)]
    [InlineData("12X90", 10, 1, 0, 0d, 6, true)]
    [InlineData("12X90", 10, 2, 0, 0d, -6, true)]
    [InlineData("90*12", 0, 0, 0, 0.002, 0, false)]
    [InlineData("90*12", 0, 0, -2, 0d, 0, false)]
    [InlineData("90*12", 0, 0, 0, null, 0, false)]
    public void ResolvesStraightPlMembersWithCenteredOrSideDepth(string parameters, int form, int depth,
        float startOffset, double? frameHeight, double frameDepth, bool supported)
    {
        var part = Assert.Single(Open("PL", parameters, form, 0, depth, 0, 0, 0, startOffset, endOffset: 0,
            frameHeight: frameHeight, frameDepth: frameDepth).ReadModel().Parts);

        Assert.Equal(new ModelRectangularSection(90, 12), part.RectangularSection);
        var geometry = part.ResolveRectangularMemberGeometry();
        Assert.Equal(supported, geometry.HasValue);
        if (geometry is { } member)
        {
            Assert.Equal(new ModelVector3D(0, 0, frameDepth), member.StartCenter);
            Assert.Equal(new ModelVector3D(1000, 0, frameDepth), member.EndCenter);
        }
        else
        {
            Assert.Null(part.RectangularSectionPlacement);
        }
    }

    [Theory]
    [InlineData(0, 0, 50, true)]
    [InlineData(1, 100, 50, true)]
    [InlineData(1, 100, 49.995, false)]
    [InlineData(1, 0, 50, false)]
    public void ResolvesPositiveISectionDepthWhenTheSavedOriginConfirmsThePlacement(
        int plane, double frameHeight, double frameDepth, bool supported)
    {
        var part = Assert.Single(Open("", "SECTION", 0, plane, 1, 0, 0, 0, startOffset: 0, endOffset: 0,
            frameHeight: frameHeight, frameDepth: frameDepth).ReadModel().Parts);
        using var stream = new MemoryStream(Gzip(ProfileCatalogPayload([CatalogName(5, Ascii("SECTION"))],
            [CatalogProperty(5, 2, 200), CatalogProperty(5, 3, 100), CatalogProperty(5, 4, 6), CatalogProperty(5, 5, 10),
                CatalogProperty(5, 6, 10), CatalogProperty(5, 7, 3166)],
            [CatalogDefinition("SECTION")])));
        var catalog = Assert.IsType<ProfileCatalogDocument>(TdbFile.Open(stream));

        var geometry = part.ResolveISectionMemberGeometry(catalog);
        Assert.Equal(supported, geometry.HasValue);
        if (geometry is { } member)
        {
            Assert.Equal(new ModelVector3D(0, frameHeight, 50), member.StartCenter);
            Assert.Equal(new ModelVector3D(1000, frameHeight, 50), member.EndCenter);
        }
    }

    [Theory]
    [InlineData("UPE", 0, 1, 0, 0, 0.0)]
    [InlineData("UPE", 1, 1, 0, 0, 0.5)]
    [InlineData("UPE", 2, 1, 0, 0, -0.5)]
    [InlineData("MC", 2, 1, 0, 0, -0.5)]
    [InlineData("MC", 0, 1, 0, 0, null)]
    [InlineData("MC", 2, 2, 0, 0, null)]
    [InlineData("UPE", 0, 2, 0, 0, null)]
    [InlineData("UPE", 2, 1, 1, 0, null)]
    [InlineData("UPE", 2, 1, 0, 3, null)]
    [InlineData("", 1, 1, 0, 0, null)]
    public void ReadsConfirmedChannelPositions(string prefix, int plane, int depth, int rotation,
        float startOffset, double? factor)
    {
        var model = Open(prefix, prefix == "MC" ? "5X11" : prefix.Length == 0 ? "UPE140" : "140", 0,
            plane, depth, rotation, 0, 0,
            startOffset, endOffset: 0).ReadModel();
        Assert.Equal(factor, Assert.Single(model.Parts).ChannelSectionPlacement?.HeightFactor);
        using var json = JsonDocument.Parse(model.ToJson());
        var item = json.RootElement.GetProperty("parts")[0];
        Assert.Equal(factor.HasValue, item.TryGetProperty("channelSectionPlacement", out var placement));
        if (factor is double height)
            Assert.Equal(height, placement.GetProperty("heightFactor").GetDouble());
    }

    [Fact]
    public void ReadsBothStoredPrmdSectionsInEndpointOrder()
    {
        var model = Open("PRMD", "14.5*24-16*27", 60, 0, 0, 0, 0, 0, type: 11).ReadModel();
        var part = Assert.Single(model.Parts);
        Assert.Null(part.RectangularSection);
        Assert.Equal(new ModelTaperedRectangularSection(new(14.5, 24), new(16, 27)),
            part.TaperedRectangularSection);

        using var json = JsonDocument.Parse(model.ToJson());
        var section = json.RootElement.GetProperty("parts")[0].GetProperty("taperedRectangularSection");
        Assert.Equal(14.5, section.GetProperty("start").GetProperty("height").GetDouble());
        Assert.Equal(24, section.GetProperty("start").GetProperty("width").GetDouble());
        Assert.Equal(16, section.GetProperty("end").GetProperty("height").GetDouble());
        Assert.Equal(27, section.GetProperty("end").GetProperty("width").GetDouble());
    }

    [Theory]
    [InlineData("20*75", 0, 0, 2, 0, true, true)]
    [InlineData("75*20", 0, 0, 2, 1, true, false)]
    [InlineData("75*20", 0, 0, 0, 0, true, false)]
    [InlineData("75*20", 0, 1, 2, 0, true, false)]
    [InlineData("75*20", 10, 0, 2, 0, false, false)]
    [InlineData("75X20", 0, 0, 2, 0, false, false)]
    public void ReadsNumericRectangularToolsInSavedAxisOrder(string parameters, int form, int plane,
        int depth, float shift, bool hasSection, bool placed)
    {
        var part = Assert.Single(Open("", parameters, form, plane, depth, 0, 0, shift, 0, 0, type: 11)
            .ReadModel().Parts);

        string[] dimensions = parameters.Split('*');
        ModelRectangularSection? section = hasSection
            ? new(double.Parse(dimensions[0], CultureInfo.InvariantCulture),
                double.Parse(dimensions[1], CultureInfo.InvariantCulture))
            : null;
        Assert.Equal(section, part.RectangularSection);
        Assert.Equal(placed ? new ModelRectangularSectionPlacement(0, 0, 0, -section!.Value.Width / 2) : null,
            part.RectangularSectionPlacement);
    }

    [Theory]
    [InlineData(100, -100, true)]
    [InlineData(100, 0, true)]
    [InlineData(-100, -100, false)]
    [InlineData(100, 100, false)]
    public void ReadsInwardEndOffsetsForNumericRectangularTools(float start, float end, bool supported)
    {
        var part = Assert.Single(Open("", "100*20", 0, 0, 2, 0, 0, 0, start, end, type: 11).ReadModel().Parts);
        Assert.Equal(supported ? new ModelRectangularSectionPlacement(start, end, 0, -10) : null,
            part.RectangularSectionPlacement);
    }

    [Theory]
    [InlineData(0, 0, 0, 0, 0, true)]
    [InlineData(10, 1, 1, 65, 7, true)]
    [InlineData(10, 2, 1, -65, 7, true)]
    [InlineData(10, 1, 0, 0, 0, false)]
    [InlineData(10, 0, 2, 0, 0, false)]
    public void ReadsStraightPlCuttersAndTheirConfirmedPositions(
        int form, int plane, int depth, double height, double width, bool positioned)
    {
        var model = Open("PL", "14*130", form, plane, depth, 0, 0, 0, 0, 0, type: 11).ReadModel();
        var part = Assert.Single(model.Parts);
        Assert.Equal(new ModelRectangularSection(130, 14), part.RectangularSection);
        Assert.Equal(positioned ? new ModelRectangularSectionPlacement(0, 0, height, width) : null,
            part.RectangularSectionPlacement);

        using var json = JsonDocument.Parse(model.ToJson());
        var item = json.RootElement.GetProperty("parts")[0];
        Assert.Equal(130, item.GetProperty("rectangularSection").GetProperty("height").GetDouble());
        Assert.Equal(positioned, item.TryGetProperty("rectangularSectionPlacement", out _));
    }

    [Theory]
    [InlineData("PRMD", "14*24-16*27", 60, 2)]
    [InlineData("PRMD", "14*24-16*27", 10, 11)]
    [InlineData("PL", "14*24-16*27", 60, 11)]
    [InlineData("PRMD", "14*24", 60, 11)]
    [InlineData("PRMD", "14*24-16*27*4", 60, 11)]
    [InlineData("PRMD", "14*24-16*0", 60, 11)]
    public void OmitsTaperedSectionWhenSignatureOrDimensionsAreUnsupported(
        string prefix, string parameters, int form, int type)
    {
        var model = Open(prefix, parameters, form, 0, 0, 0, 0, 0, type: type).ReadModel();
        Assert.Null(Assert.Single(model.Parts).TaperedRectangularSection);

        using var json = JsonDocument.Parse(model.ToJson());
        Assert.False(json.RootElement.GetProperty("parts")[0].TryGetProperty("taperedRectangularSection", out _));
    }

    [Theory]
    [InlineData("250-160-8-12*130-12*130", 60, true)]
    [InlineData("250-160-8-12*130-12*130", 61, false)]
    [InlineData("250-160-8-12*130-10*130", 60, false)]
    public void ReadsThePositionedTaperedISection(string parameters, double frameHeight, bool supported)
    {
        var model = Open("PHI", parameters, 0, 1, 0, 0, -65, 0, 0, 0, frameHeight: frameHeight).ReadModel();
        Assert.Equal(supported ? new ModelTaperedISection(250, 160, 8, 12, 130, -20) : null,
            Assert.Single(model.Parts).TaperedISection);
        using var json = JsonDocument.Parse(model.ToJson());
        var part = json.RootElement.GetProperty("parts")[0];
        Assert.Equal(supported, part.TryGetProperty("taperedISection", out var section));
        if (supported) Assert.Equal(-20, section.GetProperty("lowerFlangeOffset").GetDouble());
    }

    [Theory]
    [InlineData(105, 5, true)]
    [InlineData(105, 0, false)]
    [InlineData(0, 5, false)]
    public void ReadsTheCatalogShapeIdFromAnItemProfile(int form, int subtype, bool recognized)
    {
        const string shape = "d682c4b0-9364-47e7-8003-d65430ab4bfe";
        var model = Open("", shape, form, 0, 0, 0, 0, 0, startOffset: -0f, endOffset: 0,
            frameHeight: 27, subtype: subtype).ReadModel();
        var item = Assert.Single(model.Parts);
        Assert.Equal(shape, item.Profile);
        Assert.Equal(recognized ? Guid.Parse(shape) : null, item.CatalogShapeId);
        Assert.Equal(recognized ? item.LocalFrame : null, item.CatalogShapeFrame);
        using var json = JsonDocument.Parse(model.ToJson());
        Assert.Equal(recognized, json.RootElement.GetProperty("parts")[0].TryGetProperty("catalogShapeId", out var id));
        if (recognized) Assert.Equal(shape, id.GetString());
    }

    [Fact]
    public void UnresolvedItemDepthKeepsItsShapeId()
    {
        const string shape = "d682c4b0-9364-47e7-8003-d65430ab4bfe";
        var item = Assert.Single(Open("", shape, 105, 0, 2, 0, 0, 0, startOffset: 0, endOffset: 0,
            frameHeight: 27, subtype: 5).ReadModel().Parts);
        Assert.Equal(Guid.Parse(shape), item.CatalogShapeId);
        Assert.Null(item.CatalogShapeFrame);
    }

    [Theory]
    [InlineData(0, 2, 0f, -12d, -12d, 12d, true)]
    [InlineData(0, 2, 0f, -10d, -12d, 12d, false)]
    [InlineData(0, 2, 0f, -12d, -14d, 10d, false)]
    [InlineData(0, 2, 0f, 0d, 0d, 0d, false)]
    [InlineData(0, 2, 1f, -12d, -12d, 12d, false)]
    [InlineData(1, 2, 0f, -12d, -12d, 12d, false)]
    [InlineData(0, 1, 0f, -12d, -12d, 12d, false)]
    public void ResolvesDepthTwoItemsOnlyWhenTheShapeAndReferenceConfirmTheStoredOrigin(
        int plane, int depth, float depthOffset, double originZ, double shapeLower, double shapeUpper, bool resolved)
    {
        const string shapeId = "d682c4b0-9364-47e7-8003-d65430ab4bfe";
        var item = Assert.Single(Open("", shapeId, 105, plane, depth, 0, 0, depthOffset, startOffset: 0,
            endOffset: 0, frameHeight: 0, subtype: 5, frameDepth: originZ).ReadModel().Parts);
        var geometry = ShapeGeometryDocument.Create(Ascii(FormattableString.Invariant($"""
            <Polymesh><Points>
              <Point><X>0</X><Y>0</Y><Z>{shapeLower}</Z></Point>
              <Point><X>0</X><Y>0</Y><Z>{shapeUpper}</Z></Point>
            </Points><Faces/><Edges/></Polymesh>
            """)));

        Assert.Null(item.CatalogShapeFrame);
        Assert.Equal(resolved ? item.LocalFrame : null, ShapeCatalog.ResolveDepthTwo(item, geometry));
    }

    [Theory]
    [InlineData(0, 0, 0, true)]
    [InlineData(12.5, 12.5, 0, true)]
    [InlineData(-18, -18, 0, true)]
    [InlineData(-18, -17.9, 0, false)]
    [InlineData(0, 0, 1, false)]
    public void ResolvesCenteredForm30PileCapsOnlyWhenTheStoredOriginAgrees(
        float offset, double originY, int depthCode, bool resolved)
    {
        var part = Assert.Single(Open("PL", "80*120", 30, 0, depthCode, 0, offset, 0, startOffset: 0, endOffset: 0,
            frameHeight: originY).ReadModel().Parts);

        Assert.Equal(new ModelRectangularSection(120, 80), part.RectangularSection);
        var geometry = part.ResolveRectangularMemberGeometry();
        if (!resolved)
        {
            Assert.Null(part.RectangularSectionPlacement);
            Assert.Null(geometry);
            return;
        }

        Assert.Equal(new ModelRectangularSectionPlacement(0, 0, offset, 0), part.RectangularSectionPlacement);
        Assert.Equal(new ModelVector3D(0, offset, 0), geometry!.Value.StartCenter);
        Assert.Equal(new ModelVector3D(1000, offset, 0), geometry.Value.EndCenter);
    }

    [Theory]
    [InlineData(0, 7, 7, true)]
    [InlineData(0, -8, -8, true)]
    [InlineData(1, -16, 24, true)]
    [InlineData(2, -16, -24, true)]
    [InlineData(2, -16, -23.9, false)]
    public void ResolvesSquareForm40StripFootingsWithThePersistedDepthShift(int depthCode, float depthShift,
        double originZ, bool resolved)
    {
        var part = Assert.Single(Open("", "80X80", 40, 2, depthCode, 0, 0, depthShift, startOffset: 0, endOffset: 0,
            frameHeight: -40, frameDepth: originZ).ReadModel().Parts);

        Assert.Equal(new ModelRectangularSection(80, 80), part.RectangularSection);
        var geometry = part.ResolveRectangularMemberGeometry();
        if (!resolved)
        {
            Assert.Null(part.RectangularSectionPlacement);
            Assert.Null(geometry);
            return;
        }

        Assert.Equal(new ModelRectangularSectionPlacement(0, 0, -40, originZ), part.RectangularSectionPlacement);
        Assert.Equal(new ModelVector3D(0, -40, originZ), geometry!.Value.StartCenter);
        Assert.Equal(new ModelVector3D(1000, -40, originZ), geometry.Value.EndCenter);
    }

    [Theory]
    [InlineData("80*60", true)]
    [InlineData("80X60", false)]
    public void KeepsTheForm40AsteriskLayoutAndRequiresSquareDimensionsForX(string parameters, bool supported)
    {
        var part = Assert.Single(Open("", parameters, 40, 2, 0, 0, 0, 0, startOffset: 0, endOffset: 0,
            frameHeight: -40).ReadModel().Parts);

        Assert.Equal(supported ? new ModelRectangularSection(80, 60) : null, part.RectangularSection);
        Assert.Equal(supported, part.ResolveRectangularMemberGeometry().HasValue);
    }

    [Fact]
    public void ReadsFlaredFootingEndContoursAtTheStoredPlacement()
    {
        var model = Open("PCTRI", "800*600*200*150", 30, 0, 0, 0, 25, 0, startOffset: 0, endOffset: 0,
            frameHeight: 25, storedLength: 1000).ReadModel();

        var footing = Assert.IsType<ModelFlaredFootingGeometry>(Assert.Single(model.Parts).FlaredFootingGeometry);
        Assert.Equal(new ModelVector3D(1, 0, 0), footing.Axis);
        Assert.Equal([new(0, -275, -400), new(0, -75, -400), new(0, 325, -250),
            new(0, 325, 250), new(0, -75, 400), new(0, -275, 400)], footing.StartContour);
        Assert.Equal(footing.StartContour.Select(point => point with { X = 1000 }), footing.EndContour);

        using var json = JsonDocument.Parse(model.ToJson());
        var value = json.RootElement.GetProperty("parts")[0].GetProperty("flaredFootingGeometry");
        Assert.Equal(6, value.GetProperty("startContour").GetArrayLength());
        Assert.Equal(1000, value.GetProperty("endContour")[0].GetProperty("x").GetDouble());
    }

    [Theory]
    [InlineData("800*600*600*150", 30)]
    [InlineData("800*600*200*400", 30)]
    [InlineData("800*600*0*150", 30)]
    [InlineData("800*600*200*150*10", 30)]
    [InlineData("800*600*200*150", 10)]
    public void LeavesUnsupportedFlaredSectionsUnresolved(string parameters, int form)
    {
        var part = Assert.Single(Open("PCTRI", parameters, form, 0, 0, 0, 25, 0, startOffset: 0, endOffset: 0,
            frameHeight: 25, storedLength: 1000).ReadModel().Parts);

        Assert.Null(part.FlaredFootingGeometry);
    }

    [Theory]
    [InlineData(1, 0, 25, 1000)]
    [InlineData(0, 2, 25, 1000)]
    [InlineData(0, 0, 24, 1000)]
    [InlineData(0, 0, 25, 999)]
    public void RequiresFlaredFootingPlacementToAgreeWithTheStoredReferences(int plane, int depth, double originY, double length)
    {
        var part = Assert.Single(Open("PCTRI", "800*600*200*150", 30, plane, depth, 0, 25, 0, startOffset: 0, endOffset: 0,
            frameHeight: originY, storedLength: length).ReadModel().Parts);

        Assert.Null(part.FlaredFootingGeometry);
    }

    private static Db1Document Open(string prefix, string parameters, int form, int plane, int depth, int rotation,
        float heightShift, float depthShift, float startOffset = -25, float endOffset = 12, int type = 2,
        double? frameHeight = null, int subtype = 0, double frameDepth = 0, double endX = 1000, double endY = 0,
        double storedLength = 0)
    {
        var identity = new byte[72];
        Le32(15).CopyTo(identity, 0);
        Le32(type).CopyTo(identity, 28);
        Le32(subtype).CopyTo(identity, 32);
        var part = new byte[64];
        Le32(15).CopyTo(part, 0);
        Le32(33).CopyTo(part, 4);
        Le32(52).CopyTo(part, 8);
        Double(storedLength).CopyTo(part, 56);
        if (frameHeight is double originY)
        {
            Le32(71).CopyTo(part, 12);
            Le32(72).CopyTo(part, 16);
            Le32(61).CopyTo(part, 24);
            Double(originY).CopyTo(part, 40);
            Double(frameDepth).CopyTo(part, 48);
        }
        var attributes = new byte[372];
        Le32(33).CopyTo(attributes, 0);
        Le32(type).CopyTo(attributes, 4);
        Le32(form).CopyTo(attributes, 8);
        Ascii(prefix).CopyTo(attributes, 116);
        Le32(51).CopyTo(attributes, 180);
        var pool = ChainRows(51, 0, Ascii(parameters))
            .Select((row, index) => ((byte)4, row[1..46], index + 1, index + 2)).ToArray();
        var position = new byte[52];
        Le32(52).CopyTo(position, 0);
        Le32(BitConverter.SingleToInt32Bits(startOffset)).CopyTo(position, 4);
        Le32(BitConverter.SingleToInt32Bits(endOffset)).CopyTo(position, 16);
        Le32(plane).CopyTo(position, 28);
        Le32(BitConverter.SingleToInt32Bits(heightShift)).CopyTo(position, 32);
        Le32(rotation).CopyTo(position, 36);
        Le32(depth).CopyTo(position, 44);
        Le32(BitConverter.SingleToInt32Bits(depthShift)).CopyTo(position, 48);

        var sections = new List<byte[]>
        {
            Db1Section(null, 4, [1]),
            Db1Section(1, 72, [1], (4, identity, 1, 2)),
            Db1Section(10, 64, [1], (4, part, 1, 2)),
            Db1Section(44, 372, [1], (4, attributes, 1, 2)),
            Db1Section(50, 45, [1], pool),
            Db1Section(119, 52, [1], (4, position, 1, 2)),
        };
        if (frameHeight.HasValue)
        {
            byte[] axes = Concat(Double(1), Double(0), Double(0), Double(0), Double(1), Double(0), Le32(61));
            byte[] start = Concat(Le32(71), Le32(0), new byte[24]);
            byte[] end = Concat(Le32(72), Le32(0), Double(endX), Double(endY), new byte[8]);
            sections.Add(Db1Section(47, 52, [1], (4, axes, 1, 2)));
            sections.Add(Db1Section(13, 32, [1], (4, start, 1, 2), (4, end, 2, 3)));
        }
        byte[] data = Db1TablesPayload([.. sections]);
        using var stream = new MemoryStream(Gzip(data));
        return Assert.IsType<Db1Document>(TdbFile.Open(stream));
    }

    private static byte[] Double(double value) => Le64(BitConverter.DoubleToUInt64Bits(value));
}
