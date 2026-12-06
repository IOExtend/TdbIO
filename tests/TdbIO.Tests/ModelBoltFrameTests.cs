using TdbIO.Internal;
using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public class ModelBoltFrameTests
{
    [Fact]
    public void ResolvesTheFrameAndAppliesPlanarOffsets()
    {
        var positioning = default(PositioningRow) with { Field4 = 4, PlaneOffset = -2 };
        var bolt = Bolt(positioning, -6, -2, left: 5, right: 7, bottom: -2, top: 0, localX: 2, localY: 1);

        var frame = Assert.IsType<ModelBoltFrame>(bolt.ResolveLocalFrame());

        Assert.Equal(new ModelVector3D(4, -2, 0), frame.Origin);
        Assert.Equal(new ModelVector3D(1, 0, 0), frame.AxisX);
        Assert.Equal(new ModelVector3D(0, 1, 0), frame.AxisY);
        Assert.Equal(new ModelVector3D(0, 0, 1), frame.AxisZ);
        var pass = Assert.Single(bolt.Penetrations);
        Assert.Equal(new ModelVector3D(6, -1, -2), frame.ToModelPoint(pass.FirstLocalPoint!.Value));
        Assert.Equal(new ModelVector3D(6, -1, -6), frame.ToModelPoint(pass.SecondLocalPoint!.Value));
    }

    [Fact]
    public void UsesTheContourToDistinguishTwoOrientationsOnTheSamePlanes()
    {
        var bolt = Bolt(default, -2, 2, left: 1, right: 3, bottom: -2, top: 0, localX: 2, localY: 1);

        var frame = Assert.IsType<ModelBoltFrame>(bolt.ResolveLocalFrame());

        Assert.Equal(new ModelVector3D(0, 0, -1), frame.AxisZ);
        Assert.Equal(new ModelVector3D(2, -1, -2), frame.ToModelPoint(new(2, 1, 2)));
        var passage = Assert.Single(bolt.ResolvePlatePassages());
        Assert.Equal(new ModelVector3D(2, -1, -2), passage.First);
        Assert.Equal(new ModelVector3D(2, -1, 2), passage.Second);
    }

    [Fact]
    public void LeavesAmbiguousUnsupportedAndOutsidePlacementsUnresolved()
    {
        var ambiguous = Bolt(default, -2, 2, -5, 5, -5, 5, 0, 0);
        Assert.Null(ambiguous.ResolveLocalFrame());
        Assert.Empty(ambiguous.ResolvePlatePassages());
        Assert.Null(Bolt(default, -6, -2, 10, 20, -5, 5, 0, 0).ResolveLocalFrame());
        var depthShift = default(PositioningRow) with { DepthOffset = 1 };
        Assert.Null(Bolt(depthShift, -6, -2, -5, 5, -5, 5, 0, 0).ResolveLocalFrame());
    }

    [Fact]
    public void ExcludesPlateShapedCuttingOperands()
    {
        var bolt = Bolt(default, -6, -2, -5, 5, -5, 5, 0, 0);
        bolt.Penetrations[0].First.Part!.IsCuttingOperand = true;

        Assert.Empty(bolt.ResolvePlatePassages());
    }

    [Fact]
    public void ResolvesTheFrameFromAPlacedRectangularMember()
    {
        var position = default(PositioningRow) with { Field4 = 4, PlaneOffset = -2 };
        var member = RectangularMember(widthOffset: -4);
        var bolt = Bolt(member, position, -6, -2, localX: 2, localY: 1);

        var frame = Assert.IsType<ModelBoltFrame>(bolt.ResolveLocalFrame());

        Assert.Equal(new ModelVector3D(4, -2, 0), frame.Origin);
        Assert.Equal(new ModelVector3D(0, 0, 1), frame.AxisZ);
        Assert.Equal(new ModelVector3D(6, -1, -2), frame.ToModelPoint(bolt.Penetrations[0].FirstLocalPoint!.Value));
        Assert.Empty(bolt.ResolvePlatePassages());
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(0.0000005, false)]
    public void AnExactSectionWidthSelectsThePerpendicularAxis(double widthResidual, bool resolves)
    {
        var (sine, cosine) = Math.SinCos(0.004);
        var plate = new ModelPart(14, Guid.Empty, 2, 1, 1, null, null, "", "", "", "", 1, 0, 0, "",
            null, null, 0, null)
        {
            CenteredPlateGeometry = new ModelPlateGeometry(4, new(0, sine, cosine), Face(20), Face(24))
        };
        var member = new ModelPart(15, Guid.Empty, 2, 0, 1, null, null, "", "", "", "", 1, 0, 0, "",
            new(1, 1, 0, 0), new(2, 9, 0, 0), 0, null)
        {
            LocalFrame = new(new(1, 0, 0), new(1, new(1, 0, 0), new(0, 1, 0))),
            RectangularSection = new(30, 0.2),
            RectangularSectionPlacement = default(ModelRectangularSectionPlacement)
        };
        var bolt = new ModelBolt(20, Guid.Empty, 10, 1, 0, null, null, new(0, 0, 0, 0), new(0, 10, 0, 0), [], [])
        {
            StoredPositioning = default(PositioningRow),
            StoredPointList = new ModelBoltPointList(30, [new(new(5, 0, 0), 0)]),
            Penetrations =
            [
                Bolt(plate, default, 20 / cosine, 24 / cosine, 5, 0).Penetrations[0],
                Bolt(member, default, -0.1, 0.1 + widthResidual, 5, 0).Penetrations[0]
            ]
        };

        var frame = bolt.ResolveLocalFrame();
        if (resolves)
            Assert.Equal(new ModelVector3D(0, 0, 1), Assert.IsType<ModelBoltFrame>(frame).AxisZ);
        else
            Assert.Null(frame);

        ModelVector3D[] Face(double depth) => [Point(1, -12, depth), Point(8, -12, depth),
            Point(8, 12, depth), Point(1, 12, depth)];
        ModelVector3D Point(double x, double y, double depth) => new(x, y * cosine + depth * sine,
            depth * cosine - y * sine);
    }

    [Theory]
    [InlineData(2, true)]
    [InlineData(-12, false)]
    public void ResolvesASlantedAxisOnlyWhenAllLinkedFacesSelectOneOrientation(double plateBottom, bool resolved)
    {
        var plate = new ModelPart(14, Guid.Empty, 2, 1, 1, null, null, "", "", "", "", 1, 0, 0, "",
            null, null, 0, null)
        {
            CenteredPlateGeometry = new ModelPlateGeometry(4, new(0, 0, 1), Face(4), Face(8))
        };
        var member = new ModelPart(15, Guid.Empty, 2, 0, 1, null, null, "", "", "", "", 1, 0, 0, "",
            new(1, 1, 0, 0), new(2, 9, 0, 0), 0, null)
        {
            LocalFrame = new(new(1, 0, 0), new(1, new(1, 0, 0), new(0, 1, 0))),
            RectangularSection = new(30, 4),
            RectangularSectionPlacement = new(0, 0, 0, 12)
        };
        var platePassage = Bolt(plate, default, 5, 10, 2, 0).Penetrations[0];
        var memberPassage = Bolt(member, default, 12.5, 17.5, 2, 0).Penetrations[0];
        var bolt = new ModelBolt(20, Guid.Empty, 10, 1, 0, null, null, new(0, 0, 0, 0), new(0, 10, 0, 0), [], [])
        {
            StoredPositioning = default(PositioningRow),
            StoredPointList = new ModelBoltPointList(30, [new(new(2, 0, 0), 0)]),
            Penetrations = [platePassage, memberPassage]
        };

        if (!resolved)
        {
            Assert.Null(bolt.ResolveLocalFrame());
            Assert.Empty(bolt.ResolveBasePassages());
            return;
        }

        var frame = Assert.IsType<ModelBoltFrame>(bolt.ResolveLocalFrame());
        Assert.Equal(0.6, frame.AxisZ.Y, 12);
        Assert.Equal(0.8, frame.AxisZ.Z, 12);
        Assert.Collection(bolt.ResolveBasePassages(),
            passage => Check(passage, plate, 6, 8, 3, 4),
            passage => Check(passage, member, 10.5, 14, 7.5, 10));

        ModelVector3D[] Face(double z) => [new(1, plateBottom, z), new(8, plateBottom, z),
            new(8, 12, z), new(1, 12, z)];

        static void Check(ModelBoltBasePassage passage, ModelPart part, double y1, double z1, double y2, double z2)
        {
            Assert.Same(part, passage.Part);
            Assert.Equal(2, passage.First.X, 12);
            Assert.Equal(y1, passage.First.Y, 12);
            Assert.Equal(z1, passage.First.Z, 12);
            Assert.Equal(2, passage.Second.X, 12);
            Assert.Equal(y2, passage.Second.Y, 12);
            Assert.Equal(z2, passage.Second.Z, 12);
        }
    }

    [Theory]
    [InlineData(3)]
    [InlineData(-3)]
    public void AppliesSignedDepthOnlyWhenTheShiftedReferenceStillMatches(float depth)
    {
        var position = default(PositioningRow) with { Field4 = 4, PlaneOffset = -2, DepthOffset = depth };
        var member = RectangularMember(widthOffset: -4);
        var bolt = Bolt(member, position, -6 - depth, -2 - depth, localX: 2, localY: 1);

        var frame = Assert.IsType<ModelBoltFrame>(bolt.ResolveLocalFrame());
        Assert.Equal(new ModelVector3D(4, -2, depth), frame.Origin);
        Assert.Equal(new ModelVector3D(0, 0, 1), frame.AxisZ);
        var passage = Assert.Single(bolt.ResolveBasePassages());
        Assert.Equal(new ModelVector3D(6, -1, -2), passage.First);
        Assert.Equal(new ModelVector3D(6, -1, -6), passage.Second);

        Assert.Null(Bolt(member, position with { DepthOffset = -depth }, -6 - depth, -2 - depth, 2, 1).ResolveLocalFrame());
        Assert.Null(Bolt(member, position with { DepthOffset = float.NaN }, -6 - depth, -2 - depth, 2, 1).ResolveLocalFrame());
    }

    [Fact]
    public void ChecksTheOtherTransverseAxisOfARectangularMember()
    {
        var bolt = Bolt(RectangularMember(widthOffset: -4), default, -2, 4, localX: 6, localY: 4);

        var frame = Assert.IsType<ModelBoltFrame>(bolt.ResolveLocalFrame());

        Assert.Equal(new ModelVector3D(0, 1, 0), frame.AxisZ);
        Assert.Equal(new ModelVector3D(6, 4, -4), frame.ToModelPoint(bolt.Penetrations[0].FirstLocalPoint!.Value));
    }

    [Fact]
    public void LeavesAmbiguousOrMismatchedRectangularMemberFramesUnresolved()
    {
        Assert.Null(Bolt(RectangularMember(widthOffset: 0), default, -2, 2, localX: 5, localY: 0).ResolveLocalFrame());
        var member = RectangularMember(widthOffset: -4);
        Assert.Null(Bolt(member, default, -6, -2, localX: 20, localY: 0).ResolveLocalFrame());
        Assert.Null(Bolt(member, default, -5, -2, localX: 5, localY: 0).ResolveLocalFrame());
    }

    [Fact]
    public void ResolvesTheFrameAgainstEitherFlatLegOfThePlacedAngle()
    {
        var part = AngleMember();
        var angle = Assert.IsType<ModelAngleMemberGeometry>(part.ResolveAngleMemberGeometry());
        Assert.Equal(new ModelVector3D(1.5, 1, -4), angle.StartCorner);
        Assert.Equal(new ModelVector3D(8.5, 1, -4), angle.EndCorner);
        Assert.Equal(15d, angle.ParametricRootRadius);

        var heightLeg = Bolt(part, default, -4, 6, localX: 5, localY: 50);
        var heightFrame = Assert.IsType<ModelBoltFrame>(heightLeg.ResolveLocalFrame());
        Assert.Equal(new ModelVector3D(0, 0, 1), heightFrame.AxisZ);
        Assert.Equal(new ModelVector3D(5, 50, 6), heightFrame.ToModelPoint(heightLeg.Penetrations[0].FirstLocalPoint!.Value));

        var widthLeg = Bolt(part, default, 1, 11, localX: 5, localY: -40);
        var widthFrame = Assert.IsType<ModelBoltFrame>(widthLeg.ResolveLocalFrame());
        Assert.Equal(new ModelVector3D(0, 1, 0), widthFrame.AxisZ);
        Assert.Equal(new ModelVector3D(5, 11, 40), widthFrame.ToModelPoint(widthLeg.Penetrations[0].FirstLocalPoint!.Value));
    }

    [Fact]
    public void LeavesAnAngleReferenceUnresolvedAtTheRootOrBeyondAnEnd()
    {
        var part = AngleMember();
        Assert.Null(Bolt(part, default, -4, 6, localX: 5, localY: 20).ResolveLocalFrame());
        Assert.Null(Bolt(part, default, -4, 6, localX: 9, localY: 50).ResolveLocalFrame());
    }

    [Fact]
    public void IntersectsIndividualAxesWithTheFlatLegsAndRoundedRootOfAnAngle()
    {
        var part = AngleMember();
        var bolt = Bolt(part, default, -4, 6, localX: 5, localY: 50,
            extraPoints: [new(new(5, 16, 0), 0), new(new(5, 5, 0), 0), new(new(5, 11, 0), 0),
                new(new(5, 1, 0), 0), new(new(5, 137, 0), 0), new(new(1.5, 50, 0), 0)],
            attributes: new BoltAttrRow(20, 1, "", "", "", 3) { HoleTolerance = 1 });

        Assert.Collection(bolt.ResolveBasePassages(),
            flat => Check(flat, 0, 50, 6),
            root => Check(root, 1, 16, 21 - Math.Sqrt(125)),
            toOppositeToe => Check(toOppositeToe, 2, 5, 81),
            tangent => Check(tangent, 3, 11, 21));
        Assert.Empty(bolt.ResolvePlatePassages());
        var holes = bolt.ResolveHoleGeometry();
        Assert.DoesNotContain(holes.RoundHoleRims, rim => rim.Passage.PatternPointIndex == 1);
        var rootExit = Assert.Single(holes.RoundHoleExitRims, rim => rim.Passage.PatternPointIndex == 1);
        Assert.Equal(new ModelVector3D(5, 16, -4), rootExit.Center);
        Assert.Equal(0, rootExit.RadiusX.Z);
        Assert.Equal(0, rootExit.RadiusY.Z);

        void Check(ModelBoltBasePassage passage, int index, double y, double z)
        {
            Assert.Equal(index, passage.PatternPointIndex);
            Assert.Same(part, passage.Part);
            Assert.Equal(new ModelVector3D(5, y, -4), passage.Second);
            Assert.Equal(5, passage.First.X, 12);
            Assert.Equal(y, passage.First.Y, 12);
            Assert.Equal(z, passage.First.Z, 12);
        }
    }

    [Fact]
    public void KeepsBothMaterialSegmentsWhenAnObliqueAxisCrossesTheRootOpening()
    {
        var bolt = Bolt(AngleMember(), default, -4, 6, localX: 5, localY: 50);
        var reference = Assert.IsType<AngleBoltReference>(AngleBoltReference.Read(bolt.Penetrations[0]));
        double d = Math.Sqrt(0.5);
        var frame = new ModelBoltFrame(new(5, 31, -4), new(1, 0, 0), new(0, d, d), new(0, -d, d));
        double halfGap = 5 * d;

        Assert.Collection(reference.Intersect(frame, default, 1e-5),
            upper =>
            {
                Assert.Equal(26, upper.First.Z, 12);
                Assert.Equal(11 + halfGap, upper.Second.Z, 12);
            },
            lower =>
            {
                Assert.Equal(11 - halfGap, lower.First.Z, 12);
                Assert.Equal(-4, lower.Second.Z, 12);
            });
    }

    [Fact]
    public void ResolvesCatalogAndParametricAngleBoundariesInSectionCoordinates()
    {
        var catalog = AngleCatalog();
        var catalogPart = AngleMember(new(100, 80, 8), "ANGLE");
        Assert.Null(catalogPart.ResolveAngleProfileGeometry());
        Assert.Null(AngleMember(new(100, 80, 8), "angle").ResolveAngleProfileGeometry(catalog));
        Assert.Null(AngleMember(new(100, 81, 8), "ANGLE").ResolveAngleProfileGeometry(catalog));

        var exact = Assert.IsType<ModelAngleProfileGeometry>(catalogPart.ResolveAngleProfileGeometry(catalog));
        Assert.True(exact.UsesCatalog);
        Assert.Equal(new ModelAngleBoundaryArc(3, 95, 5, 0, 1, -1), exact.HeightToe);
        Assert.Equal(new ModelAngleBoundaryArc(20, 20, 12, -1, 0, 1), exact.Root);
        Assert.Equal(new ModelAngleBoundaryArc(75, 3, 5, 0, 1, -1), exact.WidthToe);
        Assert.Equal(catalogPart.ResolveAngleMemberGeometry(), exact.Member);

        var parametric = Assert.IsType<ModelAngleProfileGeometry>(AngleMember(profile: "ANGLE").ResolveAngleProfileGeometry(catalog));
        Assert.False(parametric.UsesCatalog);
        Assert.Equal(new ModelAngleBoundaryArc(10, 135, 0, 0, 1, -1), parametric.HeightToe);
        Assert.Equal(new ModelAngleBoundaryArc(25, 25, 15, -1, 0, 1), parametric.Root);
        Assert.Equal(new ModelAngleBoundaryArc(85, 10, 0, 0, 1, -1), parametric.WidthToe);
    }

    [Fact]
    public void UsesExactCatalogAngleRadiiAtTheRootAndBothToes()
    {
        var part = AngleMember(new(100, 80, 8), "ANGLE");
        var catalog = AngleCatalog();
        var heightLeg = Bolt(part, default, -4, 4, localX: 5, localY: 35,
            extraPoints: [new(new(5, 16, 0), 0), new(new(5, 99, 0), 0), new(new(5, 101, 0), 0)]);

        Assert.Null(heightLeg.ResolveLocalFrame());
        Assert.Null(Bolt(AngleMember(new(100, 81, 8), "ANGLE"), default, -4, 4, 5, 35).ResolveLocalFrame(catalog));
        Assert.IsType<ModelBoltFrame>(heightLeg.ResolveLocalFrame(catalog));
        Assert.Collection(heightLeg.ResolveBasePassages(catalog),
            flat => Assert.Equal(new ModelBoltBasePassage(0, part, new(5, 35, 4), new(5, 35, -4)), flat),
            root =>
            {
                Assert.Equal(1, root.PatternPointIndex);
                Assert.Equal(16 - Math.Sqrt(119), root.First.Z, 12);
                Assert.Equal(-4, root.Second.Z, 12);
            },
            toe => Assert.Equal(new ModelBoltBasePassage(2, part, new(5, 99, 3), new(5, 99, -4)), toe));

        var widthLeg = Bolt(part, default, 1, 9, localX: 5, localY: -40, extraPoints: [new(new(5, -74, 0), 0)]);
        Assert.Collection(widthLeg.ResolveBasePassages(catalog),
            flat => Assert.Equal(new ModelBoltBasePassage(0, part, new(5, 9, 40), new(5, 1, 40)), flat),
            toe => Assert.Equal(new ModelBoltBasePassage(1, part, new(5, 8, 74), new(5, 1, 74)), toe));
    }

    [Fact]
    public void UsesAnExactCatalogSectionForTheFrameAndIndividualPassages()
    {
        var part = CatalogMember();
        var catalog = ISectionCatalog();
        var bolt = Bolt(part, default, 47, 53, localX: 5, localY: 20,
            extraPoints: [new(new(5, 85, 0), 0), new(new(5, 95, 0), 0), new(new(5, 101, 0), 0)]);
        Assert.Null(bolt.ResolveLocalFrame());
        Assert.Empty(bolt.ResolveBasePassages());
        Assert.Empty(bolt.ResolvePassages());
        Assert.Null(CatalogMember("section").ResolveISectionMemberGeometry(catalog));

        var member = Assert.IsType<ModelISectionMemberGeometry>(part.ResolveISectionMemberGeometry(catalog));
        Assert.Equal(new ModelVector3D(1, 0, 50), member.StartCenter);
        Assert.Equal(new ModelVector3D(9, 0, 50), member.EndCenter);
        var frame = Assert.IsType<ModelBoltFrame>(bolt.ResolveLocalFrame(catalog));
        Assert.Equal(new ModelVector3D(0, 0, 1), frame.AxisZ);

        double halfRoot = 13 - Math.Sqrt(75);
        var basePassages = bolt.ResolveBasePassages(catalog);
        Assert.Collection(basePassages,
            web => Check(web, 0, 20, 53, 47),
            root => Check(root, 1, 85, 50 + halfRoot, 50 - halfRoot),
            flange => Check(flange, 2, 95, 100, 0));
        Assert.Equal(basePassages.Select(passage => new ModelBoltPassage(passage.PatternPointIndex, passage.Part,
            passage.First, passage.Second, ModelBoltPassageSource.BaseGeometry)), bolt.ResolvePassages(catalog));

        void Check(ModelBoltBasePassage passage, int index, double y, double firstZ, double secondZ)
        {
            Assert.Equal(index, passage.PatternPointIndex);
            Assert.Same(part, passage.Part);
            Assert.Equal(new ModelVector3D(5, y, firstZ), passage.First);
            Assert.Equal(new ModelVector3D(5, y, secondZ), passage.Second);
        }
    }

    [Theory]
    [InlineData(89.0, 0, true)]
    [InlineData(90.25, 0.0004, true)]
    [InlineData(92.25, 0, false)]
    [InlineData(89.0, 0.002, false)]
    public void AWebFilletBoreKeepsTheNominalDrillInterval(double height, double shift, bool resolved)
    {
        var part = CatalogMember();
        var bolt = Bolt(part, default, 47 + shift, 53 + shift, 5, height,
            attributes: new BoltAttrRow(2, 1, "", "", "", 4));
        var catalog = ISectionCatalog();
        var holes = bolt.ResolveHoleGeometry(catalog);
        if (!resolved)
        {
            Assert.Null(bolt.ResolveLocalFrame(catalog));
            Assert.Empty(holes.RoundHoleRims);
            return;
        }

        var rim = Assert.Single(holes.RoundHoleRims);
        Assert.Equal(ModelBoltPassageSource.ISectionWebFillet, rim.Passage.Source);
        Assert.Equal(new ModelVector3D(5, height, 53), rim.Passage.First);
        Assert.Equal(new ModelVector3D(5, height, 47), rim.Passage.Second);
        var physical = Assert.Single(bolt.ResolveBasePassages(catalog));
        Assert.True(physical.First.Z > rim.Passage.First.Z && physical.Second.Z < rim.Passage.Second.Z);
    }

    [Theory]
    [InlineData(false, 0, true)]
    [InlineData(true, 0, true)]
    [InlineData(true, 1, false)]
    public void UsesTheOpposingFlangeFacesForAConfirmedFullWidthSlot(bool split, double extraGap, bool matches)
    {
        var part = CatalogMember();
        var high = Assert.Single(Bolt(part, default, split ? 53 + extraGap : 0, 100, 5, 90).Penetrations);
        var low = Assert.Single(Bolt(part, default, 0, 47, 5, 90).Penetrations);
        var reference = Assert.IsType<ISectionBoltReference>(ISectionBoltReference.Read(high, ISectionCatalog(), 16))
            .WithFullWidthSlot(split ? [high, low] : [high]);
        var frame = new ModelBoltFrame(default, new(1, 0, 0), new(0, 1, 0), new(0, 0, 1));

        Assert.Equal(matches, reference.FullWidthSlot);
        Assert.Equal(matches, reference.Matches(frame, 0.00001, 0.000001));
        if (!matches) return;

        var cut = Assert.Single(reference.Intersect(frame, new(5, 90, 0), 0.00001, includeNominalPassages: true));
        Assert.Equal(ModelBoltPassageSource.ISectionFlangeWidth, cut.Source);
        Assert.Equal(new ModelVector3D(5, 90, 100), cut.First);
        Assert.Equal(new ModelVector3D(5, 90, 0), cut.Second);
        Assert.All(reference.Intersect(frame, new(5, 90, 0), 0.00001),
            passage => Assert.Equal(ModelBoltPassageSource.BaseGeometry, passage.Source));
    }

    [Fact]
    public void AppliesSlotSettingsInDistinctPartOrderWhenAnISectionHasTwoPairs()
    {
        var part = CatalogMember();
        var upper = Assert.Single(Bolt(part, default, 53, 100, 5, 90).Penetrations);
        var lower = Assert.Single(Bolt(part, default, 0, 47, 5, 90).Penetrations);
        var plate = Assert.Single(Bolt(default, 105, 110, 2, 8, 87, 93, 5, 90).Penetrations);
        var bolt = new ModelBolt(20, Guid.Empty, 10, 1, 0, null, null, new(0, 0, 0, 0), new(0, 10, 0, 0), [], [])
        {
            StoredPositioning = default(PositioningRow),
            StoredPointList = new ModelBoltPointList(30, [new(new(5, 90, 0), 0)]),
            StoredAttributes = new BoltAttrRow(2, 1, "", "", "", 4),
            HoleSettings = [new(true, 1, new(1, 0, 0, 5, 0, 0, 0)), new(true, 2, new(2, 0, 0, 7, 0, 0, 0))],
            Penetrations = [upper, lower, plate],
        };

        var holes = bolt.ResolveHoleGeometry(ISectionCatalog());
        Assert.Empty(holes.RoundHoleRims);
        Assert.Collection(holes.SlotRims,
            section =>
            {
                Assert.Equal(part, section.Passage.Part);
                Assert.Equal(ModelBoltPassageSource.ISectionFlangeWidth, section.Passage.Source);
                Assert.Equal(new ModelVector3D(0, 2.5, 0), section.HalfExtension);
            },
            adjacent =>
            {
                Assert.Equal(plate.First.Part, adjacent.Passage.Part);
                Assert.Equal(new ModelVector3D(0, 3.5, 0), adjacent.HalfExtension);
            });
    }

    [Fact]
    public void AppliesACenteredSlotOnlyToTheReferencedFlange()
    {
        var part = CatalogMember();
        var bolt = Bolt(part, default, 90, 100, 5, -75,
            attributes: new BoltAttrRow(2, 1, "", "", "", 4),
            holeSettings: [new(true, 1, new(1, 0, 0, 5, 0, 0, 0))]);
        var catalog = ISectionCatalog();

        Assert.Equal(2, bolt.ResolveBasePassages(catalog).Count);
        var geometry = bolt.ResolveHoleGeometry(catalog);
        var slot = Assert.Single(geometry.SlotRims);
        Assert.Equal(new ModelVector3D(5, 100, 75), slot.Passage.First);
        Assert.Equal(new ModelVector3D(5, 90, 75), slot.Passage.Second);
        Assert.Equal(slot.Passage, Assert.Single(geometry.SlotExitRims).Passage);
    }

    [Theory]
    [InlineData(0.001, 0, 0, true)]
    [InlineData(0.001, 0.02, 0, false)]
    [InlineData(0.002, 0, 0, false)]
    [InlineData(0.001, 0, 1, false)]
    public void UsesTheStoredAngleCenterOnlyWhenAllPartReferencesAgree(
        double widthShift, double webShift, double heightError, bool resolved)
    {
        var angle = AngleMember(storedOrigin: new(1.5, 68.5 + heightError, 38.5 + widthShift));
        var iSection = CatalogMember();
        var corner = angle.ResolveAngleMemberGeometry()!.Value.StartCorner;
        Assert.Equal(new ModelVector3D(1.5, 1, -4), corner);

        var anglePassage = Bolt(angle, default, -4 + widthShift, 6 + widthShift, 5, 50).Penetrations[0];
        var webPassage = Bolt(iSection, default, 47 + webShift, 53 + webShift, 5, 50).Penetrations[0];
        var bolt = new ModelBolt(20, Guid.Empty, 10, 1, 0, null, null, new(0, 0, 0, 0), new(0, 10, 0, 0), [], [])
        {
            StoredPositioning = default(PositioningRow),
            StoredPointList = new ModelBoltPointList(30, [new(new(5, 50, 0), 0)]),
            Penetrations = [anglePassage, webPassage]
        };
        Assert.Null(bolt.ResolveLocalFrame());
        var catalog = ISectionCatalog();
        if (!resolved)
        {
            Assert.Null(bolt.ResolveLocalFrame(catalog));
            Assert.Empty(bolt.ResolveBasePassages(catalog));
            return;
        }

        var frame = Assert.IsType<ModelBoltFrame>(bolt.ResolveLocalFrame(catalog));
        Assert.Equal(new ModelVector3D(0, 0, 1), frame.AxisZ);
        Assert.Collection(bolt.ResolveBasePassages(catalog),
            passage =>
            {
                Assert.Same(angle, passage.Part);
                Assert.Equal(6 + widthShift, passage.First.Z, 12);
                Assert.Equal(-4 + widthShift, passage.Second.Z, 12);
            },
            passage => Assert.Equal(new ModelBoltBasePassage(0, iSection, new(5, 50, 53), new(5, 50, 47)), passage));
    }

    [Fact]
    public void PreservesTheGapBetweenTheFlangesOfACatalogSection()
    {
        var part = CatalogMember();
        var bolt = Bolt(part, default, 90, 100, localX: 5, localY: -75);
        var catalog = ISectionCatalog();

        Assert.Collection(bolt.ResolveBasePassages(catalog),
            first => Assert.Equal(new ModelBoltBasePassage(0, part, new(5, 100, 75), new(5, 90, 75)), first),
            second => Assert.Equal(new ModelBoltBasePassage(0, part, new(5, -90, 75), new(5, -100, 75)), second));
    }

    [Fact]
    public void TheCatalogCannotOverrideAnIncompatibleReferenceFromAnotherPart()
    {
        var i = Bolt(CatalogMember(), default, 47, 53, localX: 5, localY: 20).Penetrations[0];
        var angle = Bolt(AngleMember(), default, 47, 53, localX: 5, localY: 20).Penetrations[0];
        var bolt = new ModelBolt(20, Guid.Empty, 10, 1, 0, null, null, new(0, 0, 0, 0), new(0, 10, 0, 0),
            [i.First, i.Second, angle.First, angle.Second], [])
        {
            StoredPositioning = default(PositioningRow),
            StoredPointList = new ModelBoltPointList(30, [new(new(5, 20, 0), 0)]),
            Penetrations = [i, angle]
        };

        Assert.Null(bolt.ResolveLocalFrame(ISectionCatalog()));
    }

    [Fact]
    public void IntersectsEachSupportedPointWithThePlateContourInStoredOrder()
    {
        var position = default(PositioningRow) with { Field4 = 4, PlaneOffset = -2 };
        var bolt = Bolt(position, -6, -2, left: 5, right: 8, bottom: -2, top: 0, localX: 2, localY: 1,
            extraPoints: [new(new(6, 1, 0), 0), new(new(3, 2, 0), 0), new(new(3, 1, 0), 1),
                new(new(3, 1, 1), 0), new(new(double.NaN, 1, 0), 0), new(new(3, 1, 0), 0)]);

        var passages = bolt.ResolvePlatePassages();

        Assert.Collection(passages,
            reference => Check(reference, 0, 6),
            additional => Check(additional, 6, 7));

        void Check(ModelBoltPlatePassage passage, int index, double modelX)
        {
            Assert.Equal(index, passage.PatternPointIndex);
            Assert.Same(bolt.Penetrations[0].First.Part, passage.Part);
            Assert.Equal(new ModelVector3D(modelX, -1, -2), passage.First);
            Assert.Equal(new ModelVector3D(modelX, -1, -6), passage.Second);
        }
    }

    [Fact]
    public void IntersectsThePositionedRectangularMemberAndOmitsBoundaryContacts()
    {
        var part = RectangularMember(widthOffset: -4);
        var member = Assert.IsType<ModelRectangularMemberGeometry>(part.ResolveRectangularMemberGeometry());
        Assert.Equal(new ModelVector3D(1.5, 1, -4), member.StartCenter);
        Assert.Equal(new ModelVector3D(8.5, 1, -4), member.EndCenter);

        var bolt = Bolt(part, default, -6, -2, 6, 1,
            extraPoints: [new(new(1.5, 1, 0), 0), new(new(9, 1, 0), 0), new(new(7, 1, 0), 1), new(new(7, 1, 0), 0)]);

        Assert.Collection(bolt.ResolveBasePassages(),
            passage => Assert.Equal(new ModelBoltBasePassage(0, part, new(6, 1, -2), new(6, 1, -6)), passage),
            passage => Assert.Equal(new ModelBoltBasePassage(4, part, new(7, 1, -2), new(7, 1, -6)), passage));
    }

    [Fact]
    public void IntersectsBothPartKindsWhenAPlateDeterminesTheFrame()
    {
        var plate = Bolt(default, -9, -7, left: 4, right: 10, bottom: -2, top: 2, localX: 5, localY: 0).Penetrations[0];
        var member = Bolt(RectangularMember(widthOffset: -4, id: 15), default, -6, -2, 5, 0).Penetrations[0];
        var bolt = new ModelBolt(20, Guid.Empty, 10, 1, 0, null, null, new(0, 0, 0, 0), new(0, 10, 0, 0),
            [member.First, member.Second, plate.First, plate.Second], [])
        {
            StoredPositioning = default(PositioningRow),
            StoredPointList = new ModelBoltPointList(30, [new(new(5, 0, 0), 0), new(new(9, 0, 0), 0)]),
            Penetrations = [member, plate]
        };

        Assert.Collection(bolt.ResolveBasePassages(),
            passage => Assert.Equal(new ModelBoltBasePassage(0, member.First.Part!, new(5, 0, -2), new(5, 0, -6)), passage),
            passage => Assert.Equal(new ModelBoltBasePassage(0, plate.First.Part!, new(5, 0, -7), new(5, 0, -9)), passage),
            passage => Assert.Equal(new ModelBoltBasePassage(1, plate.First.Part!, new(9, 0, -7), new(9, 0, -9)), passage));
        Assert.All(bolt.ResolvePlatePassages(), passage => Assert.Same(plate.First.Part, passage.Part));
    }

    [Theory]
    [InlineData(0, 25, 2, true)]
    [InlineData(1, 25, 2, false)]
    [InlineData(0, 24, 2, false)]
    [InlineData(0, 25, 12, false)]
    public void ResolvesOnlyCommonMaterialIntervalsOfMirroredSplitPlateFrames(
        double patternY, double neighbourHalfThickness, double patternX, bool resolved)
    {
        var bolt = SplitPlateBolt(patternX, patternY, neighbourHalfThickness);
        var stock = bolt.Penetrations[0].First.Part!;
        var neighbour = bolt.Penetrations[1].First.Part!;
        Assert.Null(bolt.ResolveLocalFrame());
        Assert.Empty(bolt.ResolveBasePassages());
        var passages = bolt.ResolveSplitPlatePassages();
        if (!resolved)
        {
            Assert.Empty(passages);
            Assert.Empty(bolt.ResolvePassages());
            return;
        }
        Assert.Equal(
        [
            new ModelBoltSplitPlatePassage(0, stock, new(2, 0, -15), new(2, 0, -7)),
            new ModelBoltSplitPlatePassage(0, stock, new(2, 0, 7), new(2, 0, 15)),
            new ModelBoltSplitPlatePassage(0, neighbour, new(2, 0, -25), new(2, 0, 25)),
        ], passages);
        Assert.Equal(passages.Select(passage => new ModelBoltPassage(passage.PatternPointIndex, passage.Part,
            passage.Start, passage.End, ModelBoltPassageSource.SplitPlate)), bolt.ResolvePassages());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DrawsSplitPlateRoundHoleRimsOnTheStockCutAndNeighbourFaces(bool slottedStock)
    {
        var bolt = SplitPlateBolt(2, 0, 25,
            attributes: new BoltAttrRow(20, 1, "", "", "", 3) { HoleTolerance = 1 }, slottedStock: slottedStock);

        var geometry = bolt.ResolveHoleGeometry();

        Assert.Equal(bolt.ResolvePassages(), geometry.Passages);
        Assert.Equal(slottedStock ? [-25d] : [-15d, 7d, -25d],
            geometry.RoundHoleRims.Select(rim => rim.Center.Z).ToArray());
        Assert.Equal(slottedStock ? [25d] : [-7d, 15d, 25d],
            geometry.RoundHoleExitRims.Select(rim => rim.Center.Z).ToArray());
        Assert.All(geometry.RoundHoleRims.Concat(geometry.RoundHoleExitRims), rim =>
        {
            Assert.Equal(ModelBoltPassageSource.SplitPlate, rim.Passage.Source);
            Assert.Equal(new ModelVector3D(2, 0, 0), rim.RadiusX);
            Assert.Equal(new ModelVector3D(0, 2, 0), rim.RadiusY);
        });
    }

    [Theory]
    [InlineData(0, 1, 0, true)]
    [InlineData(1, 1, 0, false)]
    [InlineData(0, 2, 0, false)]
    [InlineData(0, 1, 2, false)]
    public void DrawsCircularOversizedRimsOnlyForAUniformLegacyGroup(int direction, int type,
        double shortening, bool drawsRims)
    {
        var template = SplitPlateBolt(2, 0, 25,
            attributes: new BoltAttrRow(20, 1, "", "", "", 3) { HoleTolerance = 2 });
        var penetrations = template.Penetrations.Select((passage, index) => passage with
        {
            First = passage.First with { LongHoleDir = direction, LongHoleType = type, ShorteningLength = shortening },
            Second = passage.Second with { LongHoleType = index == 0 ? 1 : type }
        }).ToArray();
        var holes = penetrations.SelectMany(p => new[] { p.First, p.Second }).ToArray();
        var bolt = new ModelBolt(template.Id, template.Guid, 10, 1, 0, null, null, template.FirstPoint,
            template.SecondPoint, holes, [])
        {
            StoredAttributes = template.StoredAttributes,
            StoredPositioning = template.StoredPositioning,
            HoleCreationTimeIds = template.HoleCreationTimeIds,
            StoredPointList = template.StoredPointList,
            Penetrations = penetrations
        };

        var geometry = bolt.ResolveHoleGeometry();

        Assert.Equal(3, geometry.Passages.Count);
        Assert.Equal(drawsRims ? 3 : 0, geometry.RoundHoleRims.Count);
        Assert.Equal(drawsRims ? 3 : 0, geometry.RoundHoleExitRims.Count);
        Assert.All(geometry.RoundHoleRims.Concat(geometry.RoundHoleExitRims), rim =>
        {
            Assert.Equal(new ModelVector3D(2.5, 0, 0), rim.RadiusX);
            Assert.Equal(new ModelVector3D(0, 2.5, 0), rim.RadiusY);
        });
    }

    [Theory]
    [InlineData(41, 42, 10, 7, 25, true)]
    [InlineData(40, 42, 10, 7, 25, false)]
    [InlineData(41, 40, 10, 7, 25, false)]
    [InlineData(41, 42, 11, 7, 25, false)]
    [InlineData(41, 42, 10, 6.5, 25, false)]
    [InlineData(41, 42, 10, 7, 24, false)]
    public void TheOlderCutterConfirmsThePassageAfterPlateRecordsAreUpdated(long stockTime, long neighbourTime,
        long cutterTime, double storedHalfGap, double neighbourHalfThickness, bool resolves)
    {
        var bolt = SplitPlateBolt(2, 0, neighbourHalfThickness, (stockTime, neighbourTime, cutterTime),
            (0.125, -0.25, 0.125), storedHalfGap);
        var result = bolt.ResolveSplitPlatePassages();
        if (!resolves)
        {
            Assert.Empty(result);
            return;
        }

        var stock = bolt.Penetrations[0].First.Part!;
        var neighbour = bolt.Penetrations[1].First.Part!;
        Assert.Equal(
        [
            new ModelBoltSplitPlatePassage(0, stock, new(2, 0, -14.875), new(2, 0, -6.875)),
            new ModelBoltSplitPlatePassage(0, stock, new(2, 0, 7.125), new(2, 0, 15.125)),
            new ModelBoltSplitPlatePassage(0, neighbour, new(2, 0, -25.25), new(2, 0, 24.75)),
        ], result);
    }

    private static ModelBolt SplitPlateBolt(double patternX, double patternY, double neighbourHalfThickness,
        (long Stock, long Neighbour, long Cutter) times = default,
        (double Stock, double Neighbour, double Cutter) shifts = default, double storedHalfGap = 7,
        BoltAttrRow? attributes = null, bool slottedStock = false)
    {
        var stock = new ModelPart(14, Guid.Empty, 2, 1, 1, null, null, "", "", "", "", 1, 0, 0, "",
            null, null, 0, null)
        {
            LocalAxesCreationTimeId = times.Stock,
            CenteredPlateGeometry = new(30, new(0, 0, 1), Face(-15 + shifts.Stock), Face(15 + shifts.Stock),
                [new(1, new(18, -8, shifts.Stock), 2, Math.PI / 2)])
        };
        var cutter = new ModelPart(15, Guid.Empty, 11, 0, 1, null, null, "", "", "", "", 1, 0, 0, "",
            new(1, -10, 0, shifts.Cutter), new(2, 10, 0, shifts.Cutter), 0, null)
        {
            IsCuttingOperand = true,
            PartRecordTimeId = times.Cutter,
            LocalFrame = new(new(-10, 0, shifts.Cutter), new(1, new(1, 0, 0), new(0, 1, 0))),
            RectangularSection = new(16, 14),
            RectangularSectionPlacement = default(ModelRectangularSectionPlacement)
        };
        stock.GeometryOperations = [new(new(1, 11, stock.Id, cutter.Id, "", 0), cutter)];
        var neighbour = new ModelPart(16, Guid.Empty, 2, 1, 1, null, null, "", "", "", "", 1, 0, 0, "",
            null, null, 0, null)
        {
            PartRecordTimeId = times.Neighbour,
            CenteredPlateGeometry = new(2 * neighbourHalfThickness, new(0, 0, 1),
                Face(-neighbourHalfThickness + shifts.Neighbour), Face(neighbourHalfThickness + shifts.Neighbour))
        };
        var lowerStock = Bolt(stock, default, -15, shifts.Cutter - storedHalfGap, 2, 0).Penetrations[0];
        if (slottedStock)
            lowerStock = lowerStock with { First = lowerStock.First with { LongHoleType = 1 } };
        return new ModelBolt(20, Guid.Empty, 10, 1, 0, null, null, new(0, 0, 0, 0), new(0, 10, 0, 0), [], [])
        {
            StoredAttributes = attributes,
            StoredPositioning = default(PositioningRow),
            HoleCreationTimeIds = (11, 40),
            StoredPointList = new ModelBoltPointList(30, [new(new(patternX, patternY, 0), 0)]),
            Penetrations =
            [
                lowerStock,
                Bolt(neighbour, default, -25, 25, 2, 0).Penetrations[0],
                Bolt(stock, default, shifts.Cutter + storedHalfGap, 15, 2, 0).Penetrations[0],
            ]
        };

        static ModelVector3D[] Face(double z) =>
            [new(-20, -10, z), new(18, -10, z), new(20, -8, z), new(20, 10, z), new(-20, 10, z)];
    }

    [Theory]
    [InlineData(0.000005, true)]
    [InlineData(0.002, false)]
    public void UsesAbsoluteBoundaryPlanesWhenSmallSpanResidualsAmplifyIntoAnAxisError(double residual, bool resolved)
    {
        const double localY = 500, localX = 2, tilt = 0.004;
        var (sin, cos) = Math.SinCos(tilt);
        var plate = Bolt(default, -2, 2, -5, 10, 485, 515, localX, localY).Penetrations[0].First.Part!;
        var member = new ModelPart(15, Guid.Empty, 2, 0, 1, null, null, "", "", "", "", 1, 0, 0, "",
            new(1, -5, 500, 0), new(2, 10, 500, 0), 0, null)
        {
            LocalFrame = new(new(-5, 500, 0), new(1, new(1, 0, 0), new(0, 1, 0))),
            RectangularSection = new(30, 6),
            RectangularSectionPlacement = default(ModelRectangularSectionPlacement)
        };
        var bolt = new ModelBolt(20, Guid.Empty, 10, 1, 0, null, null, new(0, 0, 0, 0), new(0, 10, 0, 0), [], [])
        {
            StoredPositioning = default(PositioningRow),
            StoredPointList = new ModelBoltPointList(30, [new(new(localX, localY, 0), 0)]),
            Penetrations = [Reference(plate, 2), Reference(member, 3)]
        };

        var frame = bolt.ResolveLocalFrame();
        Assert.Equal(resolved, frame.HasValue);
        var passages = bolt.ResolveBasePassages();
        if (frame is not { } matched)
        {
            Assert.Empty(passages);
            return;
        }
        Assert.InRange(Math.Abs(sin - matched.AxisZ.Y), 0, 1e-7);
        Assert.InRange(Math.Abs(cos - matched.AxisZ.Z), 0, 1e-7);
        Assert.Collection(passages,
            passage => Check(passage, plate, 2),
            passage => Check(passage, member, 3));

        ModelBoltPenetration Reference(ModelPart part, double halfThickness) => Bolt(part, default,
            (-halfThickness + localY * sin) / cos, (halfThickness + localY * sin) / cos + residual,
            localX, localY).Penetrations[0];

        static void Check(ModelBoltBasePassage passage, ModelPart part, double halfThickness)
        {
            Assert.Same(part, passage.Part);
            Assert.Equal(halfThickness, passage.First.Z, 10);
            Assert.Equal(-halfThickness, passage.Second.Z, 10);
        }
    }

    [Theory]
    [InlineData(1, 0, 0, true)]
    [InlineData(0, 0, 0, false)]
    [InlineData(1, 1, 0, false)]
    [InlineData(1, 0, 2, false)]
    [InlineData(1, 0, -12, false)]
    public void ResolvesAnObliqueRoundHoleAndReturnsCenterlinePassages(float tolerance, int holeType,
        double plateBottom, bool resolves)
    {
        var plate = Bolt(default, 4, 8, -5, 8, plateBottom, 12, 2, 0).Penetrations[0].First.Part!;
        var member = new ModelPart(15, Guid.Empty, 2, 0, 1, null, null, "", "", "", "", 1, 0, 0, "",
            new(1, 1, 0, 0), new(2, 9, 0, 0), 0, null)
        {
            LocalFrame = new(new(1, 0, 0), new(1, new(1, 0, 0), new(0, 1, 0))),
            RectangularSection = new(30, 4),
            RectangularSectionPlacement = new(0, 0, 0, 12)
        };
        var platePassage = Bolt(plate, default, 3.5, 11.5, 2, 0).Penetrations[0];
        platePassage = platePassage with { First = platePassage.First with { LongHoleType = holeType } };
        var memberPassage = Bolt(member, default, 12.5, 17.5, 2, 0).Penetrations[0];
        var bolt = new ModelBolt(20, Guid.Empty, 10, 1, 0, null, null, new(0, 0, 0, 0), new(0, 10, 0, 0), [], [])
        {
            StoredAttributes = new BoltAttrRow(1, 1, "", "", "", 3) { HoleTolerance = tolerance },
            StoredPositioning = default(PositioningRow),
            StoredPointList = new ModelBoltPointList(30, [new(new(2, 0, 0), 0)]),
            Penetrations = [platePassage, memberPassage]
        };

        var frame = bolt.ResolveLocalFrame();
        var passages = bolt.ResolveBasePassages();
        var holeGeometry = bolt.ResolveHoleGeometry();
        if (!resolves)
        {
            Assert.Null(frame);
            Assert.Empty(passages);
            Assert.Empty(holeGeometry.RoundHoleRims);
            Assert.Empty(holeGeometry.RoundHoleExitRims);
            return;
        }

        var matched = Assert.IsType<ModelBoltFrame>(frame);
        Assert.Equal(0.6, matched.AxisZ.Y, 12);
        Assert.Equal(0.8, matched.AxisZ.Z, 12);
        Assert.Equal(2, passages.Count);
        var result = Assert.Single(passages, passage => ReferenceEquals(plate, passage.Part));
        Assert.Equal(6, result.First.Y, 12);
        Assert.Equal(8, result.First.Z, 12);
        Assert.Equal(3, result.Second.Y, 12);
        Assert.Equal(4, result.Second.Z, 12);
        Assert.Equal(bolt.ResolvePassages(), holeGeometry.Passages);
        var rim = Assert.Single(holeGeometry.RoundHoleRims, rim => ReferenceEquals(plate, rim.Passage.Part));
        Assert.Equal(result.First, rim.Center);
        Assert.Equal(2, rim.RadiusX.X, 12);
        Assert.Equal(2.5, Math.Abs(rim.RadiusY.Y), 12);
        Assert.Equal(0, rim.RadiusX.Z, 12);
        Assert.Equal(0, rim.RadiusY.Z, 12);
        var exitRim = Assert.Single(holeGeometry.RoundHoleExitRims, rim => ReferenceEquals(plate, rim.Passage.Part));
        Assert.Equal(result.Second, exitRim.Center);
        Assert.Equal(rim.RadiusX, exitRim.RadiusX);
        Assert.Equal(rim.RadiusY, exitRim.RadiusY);
    }

    [Theory]
    [InlineData(41, 5, 0, 14, true)]
    [InlineData(40, 5, 0, 14, false)]
    [InlineData(41, 11, 0, 14, false)]
    [InlineData(41, 5, 9, 14, false)]
    [InlineData(41, 5, 0, 14.1, false)]
    public void ASectionCanFixTheBoltAxisAfterTheOtherPartIsReoriented(long plateTime, long sectionTime,
        double plateBottom, double sectionHigh, bool resolves)
    {
        var plate = new ModelPart(14, Guid.Empty, 2, 1, 1, null, null, "", "", "", "", 1, 0, 0, "",
            null, null, 0, null)
        {
            LocalAxesCreationTimeId = plateTime,
            CenteredPlateGeometry = new ModelPlateGeometry(4, new(0, 0, 1), Face(20), Face(24))
        };
        var member = new ModelPart(15, Guid.Empty, 2, 0, 1, null, null, "", "", "", "", 1, 0, 0, "",
            new(1, 1, 0, 0), new(2, 9, 0, 0), 0, null)
        {
            LocalFrame = new(new(1, 0, 0), new(1, new(1, 0, 0), new(0, 1, 0))),
            LocalAxesCreationTimeId = sectionTime,
            RectangularSection = new(6, 4),
            RectangularSectionPlacement = new(0, 0, 0, 12)
        };
        var bolt = new ModelBolt(20, Guid.Empty, 10, 1, 0, null, null, new(0, 0, 0, 0), new(0, 10, 0, 0), [], [])
        {
            StoredPositioning = default(PositioningRow),
            HoleCreationTimeIds = (11, 40),
            StoredPointList = new ModelBoltPointList(30, [new(new(5, 1, 0), 0)]),
            Penetrations =
            [
                Bolt(plate, default, 20.5, 24.5, 5, 1).Penetrations[0],
                Bolt(member, default, 10, sectionHigh, 5, 1).Penetrations[0]
            ]
        };

        var frame = bolt.ResolveLocalFrame();
        var passages = bolt.ResolveBasePassages();
        if (!resolves)
        {
            Assert.Null(frame);
            Assert.Empty(passages);
            return;
        }

        Assert.Equal(new ModelVector3D(0, 0, 1), Assert.IsType<ModelBoltFrame>(frame).AxisZ);
        Assert.Collection(passages,
            pass => Assert.Equal(new ModelBoltBasePassage(0, plate, new(5, 1, 24), new(5, 1, 20)), pass),
            pass => Assert.Equal(new ModelBoltBasePassage(0, member, new(5, 1, 14), new(5, 1, 10)), pass));

        ModelVector3D[] Face(double z) => [new(0, plateBottom, z), new(8, plateBottom, z),
            new(8, 12, z), new(0, 12, z)];
    }

    [Theory]
    [InlineData(41, 2, 3, 0, true)]
    [InlineData(40, 2, 3, 0, false)]
    [InlineData(41, 11, 3, 0, false)]
    [InlineData(41, 2, 11, 0, false)]
    [InlineData(41, 2, 3, 0.00003, false)]
    public void AnExactWebPassageCanFixTheAxisAfterTheRectangularPartIsRepositioned(long rectangleTime,
        long webAxesTime, long webPositionTime, double webShift, bool resolves)
    {
        var web = CatalogMember(axesTime: webAxesTime, positioningTime: webPositionTime);
        var rectangle = RectangularMember(widthOffset: 62, id: 14, positioningTime: rectangleTime);
        var bolt = new ModelBolt(20, Guid.Empty, 10, 1, 0, null, null, new(0, 0, 0, 0), new(0, 10, 0, 0), [], [])
        {
            StoredPositioning = default(PositioningRow),
            HoleCreationTimeIds = (11, 40),
            StoredPointList = new ModelBoltPointList(30, [new(new(5, 1, 0), 0)]),
            Penetrations =
            [
                Bolt(rectangle, default, 59.8, 63.8, 5, 1).Penetrations[0],
                Bolt(web, default, 47 + webShift, 53 + webShift, 5, 1).Penetrations[0]
            ]
        };

        Assert.Empty(bolt.ResolveBasePassages());
        var catalog = ISectionCatalog();
        var frame = bolt.ResolveLocalFrame(catalog);
        var passages = bolt.ResolveBasePassages(catalog);
        if (!resolves)
        {
            Assert.Null(frame);
            Assert.Empty(passages);
            return;
        }

        Assert.Equal(new ModelVector3D(0, 0, 1), Assert.IsType<ModelBoltFrame>(frame).AxisZ);
        Assert.Collection(passages,
            pass => Assert.Equal(new ModelBoltBasePassage(0, rectangle, new(5, 1, 64), new(5, 1, 60)), pass),
            pass => Assert.Equal(new ModelBoltBasePassage(0, web, new(5, 1, 53), new(5, 1, 47)), pass));
    }

    [Theory]
    [InlineData(41, 5, 6, true)]
    [InlineData(40, 5, 6, false)]
    [InlineData(41, 11, 6, false)]
    [InlineData(41, 5, 5.5, false)]
    public void TwoAnglePassagesCanFixTheAxisAfterTheISectionIsUpdated(long webTime, long angleTime,
        double webSpan, bool resolves)
    {
        const double widthShift = 0.0008;
        var firstAngle = AngleMember(storedOrigin: new(1.5, 68.5, 38.5 + widthShift), id: 13, partTime: angleTime);
        var secondAngle = AngleMember(widthOffset: 12, partTime: 5);
        var web = CatalogMember(partTime: webTime);
        var bolt = new ModelBolt(20, Guid.Empty, 10, 1, 0, null, null, new(0, 0, 0, 0), new(0, 10, 0, 0), [], [])
        {
            StoredPositioning = default(PositioningRow),
            HoleCreationTimeIds = (11, 40),
            StoredPointList = new ModelBoltPointList(30, [new(new(5, 50, 0), 0)]),
            Penetrations =
            [
                Bolt(firstAngle, default, -4 + widthShift, 6 + widthShift, 5, 50).Penetrations[0],
                Bolt(web, default, 46.98, 46.98 + webSpan, 5, 50).Penetrations[0],
                Bolt(secondAngle, default, 12, 22, 5, 50).Penetrations[0]
            ]
        };

        var catalog = ISectionCatalog();
        var frame = bolt.ResolveLocalFrame(catalog);
        var passages = bolt.ResolveBasePassages(catalog);
        if (!resolves)
        {
            Assert.Null(frame);
            Assert.Empty(passages);
            return;
        }

        Assert.Equal(new ModelVector3D(0, 0, 1), Assert.IsType<ModelBoltFrame>(frame).AxisZ);
        Assert.Collection(passages,
            pass =>
            {
                Assert.Same(firstAngle, pass.Part);
                Assert.Equal(6 + widthShift, pass.First.Z, 12);
                Assert.Equal(-4 + widthShift, pass.Second.Z, 12);
            },
            pass => Assert.Equal(new ModelBoltBasePassage(0, web, new(5, 50, 53), new(5, 50, 47)), pass),
            pass => Assert.Equal(new ModelBoltBasePassage(0, secondAngle, new(5, 50, 22), new(5, 50, 12)), pass));
    }

    [Theory]
    [InlineData(41, 3, 4, 70, 70, 4, true)]
    [InlineData(40, 3, 4, 70, 70, 4, false)]
    [InlineData(41, 11, 4, 70, 70, 4, false)]
    [InlineData(41, 3, 11, 70, 70, 4, false)]
    [InlineData(41, 3, 4, 0, 0, 4, false)]
    [InlineData(41, 3, 4, 70, 70, 3.9, false)]
    public void RetainedSectionWidthsRequireOneOrientationThroughBothCurrentParts(long webTime, long webAxesTime,
        long rectangleAxesTime, float planeOffset, double centerY, double rectangleSpan, bool resolves)
    {
        var web = CatalogMember(axesTime: webAxesTime, positioningTime: 5, partTime: webTime, referenceY: centerY);
        var member = new ModelPart(14, Guid.Empty, 2, 0, 1, null, null, "", "", "", "", 1, 0, 0, "",
            new(1, 1, centerY, 0), new(2, 9, centerY, 0), 0, null)
        {
            LocalFrame = new(new(1, centerY, 0), new(1, new(1, 0, 0), new(0, 1, 0))),
            LocalAxesCreationTimeId = rectangleAxesTime,
            PositioningCreationTimeId = 42,
            RectangularSection = new(12, 4),
            RectangularSectionPlacement = new(0, 0, 0, 62)
        };
        var position = default(PositioningRow) with { PlaneOffset = planeOffset };
        var bolt = new ModelBolt(20, Guid.Empty, 10, 1, 0, null, null, new(0, 0, 0, 0), new(0, 10, 0, 0), [], [])
        {
            StoredPositioning = position,
            HoleCreationTimeIds = (11, 40),
            StoredPointList = new ModelBoltPointList(30, [new(new(5, 0, 0), 0)]),
            Penetrations =
            [
                Bolt(web, position, 46.98, 52.98, 5, 0).Penetrations[0],
                Bolt(member, position, 59.8, 59.8 + rectangleSpan, 5, 0).Penetrations[0]
            ]
        };
        var catalog = ISectionCatalog();
        var frame = bolt.ResolveLocalFrame(catalog);
        var passages = bolt.ResolveBasePassages(catalog);
        if (!resolves)
        {
            Assert.Null(frame);
            Assert.Empty(passages);
            return;
        }

        Assert.Equal(new ModelVector3D(0, 0, 1), Assert.IsType<ModelBoltFrame>(frame).AxisZ);
        Assert.Collection(passages,
            pass => Assert.Equal(new ModelBoltBasePassage(0, web, new(5, centerY, 53), new(5, centerY, 47)), pass),
            pass => Assert.Equal(new ModelBoltBasePassage(0, member, new(5, centerY, 64), new(5, centerY, 60)), pass));
    }

    private static ModelBolt Bolt(PositioningRow position, double low, double high, double left, double right,
        double bottom, double top, double localX, double localY, GeometryListPoint[]? extraPoints = null)
    {
        var plate = new ModelPart(14, Guid.Empty, 2, 1, 1, null, null, "", "", "", "", 1, 0, 0, "",
            null, null, 0, null)
        {
            CenteredPlateGeometry = new ModelPlateGeometry(high - low, new(0, 0, 1), Face(low), Face(high))
        };

        return Bolt(plate, position, low, high, localX, localY, extraPoints);

        ModelVector3D[] Face(double z) => [new(left, bottom, z), new(right, bottom, z), new(right, top, z), new(left, top, z)];
    }

    private static ModelPart RectangularMember(double widthOffset, int id = 14, long? positioningTime = null) =>
        new(id, Guid.Empty, 2, 0, 1, null, null, "", "", "", "", 1, 0, 0, "",
            new(1, 1, 0, 0), new(2, 9, 0, 0), 0, null)
        {
            LocalFrame = new(new(1, 0, 0), new(1, new(1, 0, 0), new(0, 1, 0))),
            PositioningCreationTimeId = positioningTime,
            RectangularSection = new(6, 4),
            RectangularSectionPlacement = new(0.5, -0.5, 1, widthOffset)
        };

    private static ModelPart AngleMember(ModelAngleSection? section = null, string profile = "",
        ModelVector3D? storedOrigin = null, int id = 14, double widthOffset = -4, long partTime = 0) =>
        new(id, Guid.Empty, 2, 0, 1, null, null, "", profile, "", "", 1, 0, 0, "",
            new(1, 1, 0, 0), new(2, 9, 0, 0), 0, null)
        {
            LocalFrame = new(storedOrigin ?? new(1, 0, 0), new(1, new(1, 0, 0), new(0, 1, 0))),
            PartRecordTimeId = partTime,
            AngleSection = section ?? new(135, 85, 10),
            AngleSectionPlacement = new(0.5, -0.5, 1, widthOffset)
        };

    private static ProfileCatalogDocument AngleCatalog()
    {
        using var stream = new MemoryStream(Gzip(ProfileCatalogPayload([CatalogName(5, Ascii("ANGLE"))],
            [CatalogProperty(5, 2, 100), CatalogProperty(5, 3, 80), CatalogProperty(5, 227, 8), CatalogProperty(5, 228, 8),
                CatalogProperty(5, 6, 12), CatalogProperty(5, 123, 5), CatalogProperty(5, 8, 350558)],
            [CatalogDefinition("ANGLE", 2, 2001)])));
        return Assert.IsType<ProfileCatalogDocument>(TdbFile.Open(stream));
    }

    private static ModelPart CatalogMember(string profile = "SECTION", long? axesTime = null,
        long? positioningTime = null, long partTime = 0, double referenceY = 0) =>
        new(15, Guid.Empty, 2, 0, 1, null, null, "", profile, "", "", 1, 0, 0, "",
            new(1, 1, referenceY, 0), new(2, 9, referenceY, 0), 0, null)
        {
            LocalFrame = new(new(1, referenceY, 0), new(1, new(1, 0, 0), new(0, 1, 0))),
            LocalAxesCreationTimeId = axesTime,
            PartRecordTimeId = partTime,
            PositioningCreationTimeId = positioningTime,
            ISectionPlacement = new(0, 0.5)
        };

    private static ProfileCatalogDocument ISectionCatalog()
    {
        using var stream = new MemoryStream(Gzip(ProfileCatalogPayload([CatalogName(5, Ascii("SECTION"))],
            [CatalogProperty(5, 2, 200), CatalogProperty(5, 3, 100), CatalogProperty(5, 4, 6), CatalogProperty(5, 5, 10),
                CatalogProperty(5, 6, 10), CatalogProperty(5, 7, 3166)],
            [CatalogDefinition("SECTION")])));
        return Assert.IsType<ProfileCatalogDocument>(TdbFile.Open(stream));
    }

    private static ModelBolt Bolt(ModelPart part, PositioningRow position, double low, double high,
        double localX, double localY, GeometryListPoint[]? extraPoints = null, BoltAttrRow? attributes = null,
        IReadOnlyList<ModelBoltHoleSetting>? holeSettings = null)
    {
        var first = new ModelBoltHole(1, part.Id, part, high, 0, 0, 0, 0);
        var second = new ModelBoltHole(2, part.Id, part, low, low - high, 0, 0, 0);
        return new ModelBolt(20, Guid.Empty, 10, 1, 0, null, null, new(0, 0, 0, 0), new(0, 10, 0, 0), [first, second], [])
        {
            StoredAttributes = attributes,
            HoleSettings = holeSettings ?? [],
            StoredPointList = new ModelBoltPointList(30, [new(new(localX, localY, 0), 0), .. (extraPoints ?? [])]),
            StoredPositioning = position,
            Penetrations =
            [
                new(first, second) { FirstLocalPoint = new(localX, localY, high), SecondLocalPoint = new(localX, localY, low) }
            ]
        };
    }
}
