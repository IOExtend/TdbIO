using System.Buffers.Binary;
using System.Text;
using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public sealed class LegacyReferenceCacheTests
{
    [Fact]
    public void ReadsSavedLayersMaterialsAndInstancesByTheirKeys()
    {
        using var layersFile = new MemoryStream(Gzip(Concat(Layer(8, "Outline", 1), Layer(3, "Слой 🟦", 2))));
        using var materialsFile = new MemoryStream(Gzip(LegacyReferenceMaterialRecord(5, [17, 89, 166, 240])));
        using var instancesFile = new MemoryStream(Gzip(Concat(Instance(8), Instance(3))));

        Assert.Equal(TdbFileKind.LegacyReferenceLayers, TdbFile.DetectKind(layersFile, "LAYERS.TSFODAT"));
        Assert.Equal(TdbFileKind.LegacyReferenceMaterials, TdbFile.DetectKind(materialsFile, "materials.tsfodat"));
        Assert.Equal(TdbFileKind.LegacyReferenceInstances, TdbFile.DetectKind(instancesFile, "instances.tsfodat"));
        var layers = Assert.IsType<LegacyReferenceLayersDocument>(TdbFile.Open(layersFile, "layers.tsfodat"));
        var materials = Assert.IsType<LegacyReferenceMaterialsDocument>(TdbFile.Open(materialsFile, "materials.tsfodat"));
        var instances = Assert.IsType<LegacyReferenceInstancesDocument>(TdbFile.Open(instancesFile, "instances.tsfodat"));

        Assert.Equal(new LegacyReferenceLayer(8, "Outline", 1), layers.Layers[0]);
        Assert.Equal(new LegacyReferenceLayer(3, "Слой 🟦", 2), layers.Layers[1]);
        Assert.Equal(new LegacyReferenceMaterial(5, new TrimBimColor(17, 89, 166, 240)), Assert.Single(materials.Materials));
        Assert.Equal(new LegacyReferenceInstance(0, 5, 8, 25, new(1.25, -7.5, 13), new(0, 1, 0),
            new(-1, 0, 0), new(0, 0, 1)), instances.Instances[0]);
        Assert.Equal(instances.Instances[0] with { LayerId = 3 }, instances.Instances[1]);
    }

    [Fact]
    public void ReadsOnlyTaggedIfcGlobalIdsAfterTheGeometryKeys()
    {
        const string ifcId = "3Aa_$00000000000000001";
        byte[] anotherKind = LegacyReferenceObjectRecord(8, ifcId);
        anotherKind[8 + 64 + 4] = 1;
        using var file = new MemoryStream(Gzip(Concat(LegacyReferenceObjectRecord(25, ifcId, 18, 32), anotherKind)));
        Assert.Equal(TdbFileKind.Unknown, TdbFile.DetectKind(file, "objects.tsfodat"));
        Assert.Equal(TdbFileKind.LegacyReferenceObjects, TdbFile.DetectKind(file, "FOREIGNOBJECTS.TSFODAT"));
        var objects = Assert.IsType<LegacyReferenceObjectsDocument>(TdbFile.Open(file, "foreignobjects.tsfodat"));
        Assert.Equal(new[] { new LegacyReferenceObject(25, ifcId), new LegacyReferenceObject(8, null) }, objects.Objects);
    }

    [Fact]
    public void ReadsOrientedBoundsFromBothLayoutsAndIdentityKinds()
    {
        const string ifcId = "0000000000000000000001";
        var bounds = new LegacyReferenceOrientedBounds(new(51.5, -2.25, 8.75), new(0, 1, 0), new(0, 0, 1),
            new(-1, 2.5, -4), new(4, 8, -4));
        byte[] first = LegacyReferenceOrientedBoundsRecord(25, ifcId, bounds);
        byte[] second = LegacyReferenceOrientedBoundsRecord(26, null, bounds with { Maximum = new(3, 10, 2) }, extended: true);
        using var file = new MemoryStream(Gzip(Concat(first, second)));
        var document = Assert.IsType<LegacyReferenceObjectsDocument>(TdbFile.Open(file, "foreignobjects.tsfodat"));

        Assert.Equal(new[] { new LegacyReferenceObject(25, ifcId), new LegacyReferenceObject(26, null) }, document.Objects);
        Assert.Equal(2, document.OrientedBounds.Count);
        Assert.Equal(bounds, document.OrientedBounds[25]);
        Assert.Equal(new ModelVector3D(1, 0, 0), document.OrientedBounds[25].AxisY);
        Assert.Equal(new ModelVector3D(5, 5.5, 0), document.OrientedBounds[25].Size);
        Assert.Equal(bounds with { Maximum = new(3, 10, 2) }, document.OrientedBounds[26]);
    }

    [Fact]
    public void OptionalBoundsKeepForeignObjectsWhenAbsentUnknownOrMalformed()
    {
        const string ifcId = "0000000000000000000001";
        var bounds = new LegacyReferenceOrientedBounds(default, new(1, 0, 0), new(0, 0, 1), default, new(1, 2, 3));
        byte[] unrecognized = LegacyReferenceOrientedBoundsRecord(4, ifcId, bounds, extended: true);
        unrecognized[8 + 64 + 2 * 4 + 96 + 8] = 3;
        using var file = new MemoryStream(Gzip(Concat(LegacyReferenceObjectRecord(1, ifcId),
            LegacyReferenceOrientedBoundsRecord(2, ifcId, bounds with { Maximum = default }),
            LegacyReferenceOrientedBoundsRecord(3, ifcId, bounds with { Minimum = new(2, 0, 0) }),
            unrecognized,
            LegacyReferenceOrientedBoundsRecord(5, ifcId, bounds with { AxisZ = bounds.AxisX }),
            LegacyReferenceOrientedBoundsRecord(6, ifcId, bounds with { Origin = new(double.NaN, 0, 0) }),
            LegacyReferenceOrientedBoundsRecord(7, ifcId, bounds with { Maximum = new(1, double.PositiveInfinity, 3) }))));
        var document = Assert.IsType<LegacyReferenceObjectsDocument>(TdbFile.Open(file, "foreignobjects.tsfodat"));

        Assert.Equal(7, document.Objects.Count);
        Assert.All(document.Objects, item => Assert.Equal(ifcId, item.IfcGlobalId));
        Assert.Empty(document.OrientedBounds);
    }

    [Fact]
    public void ReadsExtendedObjectMeasurementsInCacheUnits()
    {
        const string ifcId = "0000000000000000000001";
        var bounds = new LegacyReferenceOrientedBounds(new(51.5, -2.25, 8.75), new(0, 1, 0), new(0, 0, 1),
            new(-1, 2.5, -4), new(4, 8, -4));
        var measurements = new LegacyReferenceObjectMeasurements(2.125, new(4.5, -7.75, 8.125), new(6.5, 4.75, -2.25));
        using var file = new MemoryStream(Gzip(Concat(
            LegacyReferenceOrientedBoundsRecord(7, ifcId, bounds, extended: true, measurements: measurements),
            LegacyReferenceOrientedBoundsRecord(9, null, bounds, extended: true, measurements: measurements with { Volume = 0 }),
            LegacyReferenceOrientedBoundsRecord(13, ifcId, bounds))));
        var document = Assert.IsType<LegacyReferenceObjectsDocument>(TdbFile.Open(file, "foreignobjects.tsfodat"));

        Assert.Equal(2, document.Measurements.Count);
        Assert.Equal(measurements, document.Measurements[7]);
        Assert.Equal(measurements with { Volume = 0 }, document.Measurements[9]);
        Assert.Equal(3, document.OrientedBounds.Count);
        Assert.Equal(ifcId, document.Objects[0].IfcGlobalId);
        Assert.Null(document.Objects[1].IfcGlobalId);
    }

    [Fact]
    public void KeepsBoundsAndIdentityWhenOptionalObjectMeasurementsAreInvalid()
    {
        const string ifcId = "0000000000000000000001";
        var bounds = new LegacyReferenceOrientedBounds(default, new(1, 0, 0), new(0, 0, 1), default, new(1, 2, 3));
        var measurements = new LegacyReferenceObjectMeasurements(3.125, new(4, 5, 6), new(7, 8, 9));
        using var file = new MemoryStream(Gzip(Concat(
            LegacyReferenceOrientedBoundsRecord(1, ifcId, bounds, extended: true, measurements: measurements with { Volume = -1 }),
            LegacyReferenceOrientedBoundsRecord(2, ifcId, bounds, extended: true, measurements: measurements with
            {
                VolumeCentroid = new(double.NaN, 0, 0),
            }),
            LegacyReferenceOrientedBoundsRecord(3, ifcId, bounds, extended: true, measurements: measurements with
            {
                AxisAlignedBoundsCenter = new(0, double.PositiveInfinity, 0),
            }),
            LegacyReferenceOrientedBoundsRecord(4, ifcId, bounds with { AxisX = default }, extended: true, measurements: measurements))));
        var document = Assert.IsType<LegacyReferenceObjectsDocument>(TdbFile.Open(file, "foreignobjects.tsfodat"));

        Assert.Equal(4, document.Objects.Count);
        Assert.All(document.Objects, item => Assert.Equal(ifcId, item.IfcGlobalId));
        Assert.Equal(3, document.OrientedBounds.Count);
        Assert.Equal(new KeyValuePair<uint, LegacyReferenceObjectMeasurements>(4, measurements), Assert.Single(document.Measurements));
    }

    [Fact]
    public void ReadsSignedDiagonalOffsetsInCacheOrderWithoutDependingOnOtherMeasurements()
    {
        const string ifcId = "0000000000000000000001";
        var bounds = new LegacyReferenceOrientedBounds(default, new(1, 0, 0), new(0, 0, 1), default, new(1, 2, 3));
        var measurements = new LegacyReferenceObjectMeasurements(3.125, new(4, 5, 6), new(7, 8, 9));
        double[] offsets = [-0.125, 2.25, 3.375, 4.5, 5.625, 6.75, 7.875, 8.125];
        using var file = new MemoryStream(Gzip(Concat(
            LegacyReferenceOrientedBoundsRecord(7, ifcId, bounds, extended: true, measurements: measurements,
                diagonalOffsets: offsets),
            LegacyReferenceOrientedBoundsRecord(8, null, bounds, extended: true, measurements: measurements with { Volume = -1 },
                diagonalOffsets: offsets),
            LegacyReferenceOrientedBoundsRecord(9, ifcId, bounds, extended: true, measurements: measurements,
                diagonalOffsets: [1, 2, 3, 4, 5, 6, 7, double.PositiveInfinity]),
            LegacyReferenceOrientedBoundsRecord(10, ifcId, bounds, extended: true,
                measurements: measurements with { AxisAlignedBoundsCenter = new(double.NaN, 8, 9) }, diagonalOffsets: offsets),
            LegacyReferenceOrientedBoundsRecord(11, ifcId, bounds))));
        var document = Assert.IsType<LegacyReferenceObjectsDocument>(TdbFile.Open(file, "foreignobjects.tsfodat"));

        var expected = new LegacyReferenceDiagonalBounds(new(7, 8, 9), -0.125, 2.25, 3.375, 4.5, 5.625, 6.75, 7.875, 8.125);
        Assert.Equal(5, document.Objects.Count);
        Assert.Equal(5, document.OrientedBounds.Count);
        Assert.Equal(new uint[] { 7, 8 }, document.DiagonalBounds.Keys);
        Assert.Equal(expected, document.DiagonalBounds[7]);
        Assert.Equal(expected, document.DiagonalBounds[8]);
        Assert.Equal(new uint[] { 7, 9 }, document.Measurements.Keys);
        Assert.Equal(measurements, document.Measurements[9]);
    }

    [Fact]
    public void ReadsPlacedZKitBuffersAndDrawableLinks()
    {
        using var links = new MemoryStream(Gzip(LegacyReferenceDrawableRecord(11, 5, 3, 25)));
        Assert.Equal(TdbFileKind.LegacyReferenceDrawables, TdbFile.DetectKind(links, "objects.tsfodat"));
        var table = Assert.IsType<LegacyReferenceDrawablesDocument>(TdbFile.Open(links, "objects.tsfodat"));
        Assert.Equal(new LegacyReferenceDrawableLink(11, 5, 3, 25), Assert.Single(table.Links));
        Assert.Equal(new LegacyReferenceInstance(11, 5, 3, 25, default, new(1, 0, 0), new(0, 1, 0), new(0, 0, 1)),
            Assert.Single(table.ReadPlacedInstances()));

        using var geometry = new MemoryStream(Gzip(Concat(LegacyReferenceZKitMeshRecord(11),
            LegacyReferenceZKitPathRecord(12), LegacyReferenceRecord(13, Le32(99)))));
        Assert.Equal(TdbFileKind.LegacyReferenceZKit, TdbFile.DetectKind(geometry, "zkit.tsfodat"));
        var zkit = Assert.IsType<LegacyReferenceZKitDocument>(TdbFile.Open(geometry, "zkit.tsfodat"));
        var mesh = Assert.Single(zkit.Meshes);
        Assert.Equal(11u, mesh.Id);
        Assert.Equal(new ModelVector3D(10, 20, 30), mesh.Origin);
        Assert.Equal(new ModelVector3D(0, 3, 0), mesh.Vertices[2]);
        Assert.Equal(new ModelVector3D(0, 0, 1), mesh.Normals[1]);
        Assert.Equal(new LegacyReferenceZKitCorner(2, 0), mesh.Corners[2]);
        Assert.Equal(new ushort[] { 0, 1, 2 }, mesh.TriangleCornerIndices);
        Assert.Equal(new TrimBimLineSegment(new(10, 20, 30), new(12, 20, 30)), mesh.ReadLineSegments().First());
        var path = Assert.Single(zkit.CurveSets);
        Assert.Equal(12u, path.Id);
        Assert.Equal(0.125, path.EnvelopeRadius);
        Assert.Equal(new TrimBimLineSegment(new(1, 0, 0), new(4, 0, 0)), Assert.Single(path.Segments));
        Assert.Equal(Math.PI / 2, Assert.Single(path.Arcs).SweepRadians);
        Assert.Equal(1, zkit.UnsupportedDrawableCount);

        var lineOnly = mesh with { Id = 14, TriangleCornerIndices = [] };
        var curves = new LegacyReferenceZKitDocument([mesh, lineOnly], zkit.CurveSets, zkit.UnsupportedDrawableCount)
            .ReadCurveDefinitions().ToArray();
        Assert.Equal(new uint[] { 12, 14 }, curves.Select(curve => curve.Id));
        Assert.Equal(mesh.ReadLineSegments(), curves[1].Segments);
        Assert.Empty(curves[1].Arcs);
        Assert.Null(curves[1].EnvelopeRadius);
    }

    [Theory]
    [InlineData(false, true, false)]
    [InlineData(false, false, false)]
    [InlineData(true, true, false)]
    [InlineData(true, false, false)]
    [InlineData(true, false, true)]
    public void RepairsATriangularGapOrFoldedFanOnlyWithSavedEvidence(bool folded, bool corroborated, bool zeroNormal)
    {
        var definitions = Open<LegacyReferenceDefinitionsDocument>("definitions.tsfodat",
            LegacyReferenceTexturedPatch(18, folded));
        var instances = Open<LegacyReferenceInstancesDocument>("instances.tsfodat", LegacyReferenceInstanceRecord(18, 5, 3, 25));
        var drawables = Open<LegacyReferenceDrawablesDocument>("objects.tsfodat", LegacyReferenceDrawableRecord(1, 5, 3, 25));
        var zkit = Open<LegacyReferenceZKitDocument>("zkit.tsfodat", LegacyReferenceZKitPatch(1, folded, corroborated, zeroNormal));
        var result = zkit.CreateTriangleLookup(instances, drawables).ResolveTriangles(Assert.Single(definitions.Meshes));

        if (corroborated)
        {
            var triangles = Assert.IsType<ValueTuple<IReadOnlyList<int>, double>>(result);
            Assert.Equal(folded ? new[] { 3, 4, 2, 0, 3, 2, 4, 1, 2, 5, 6, 7 }
                : new[] { 1, 2, 3, 0, 3, 4, 0, 1, 3, 5, 6, 7 }, triangles.Item1);
            Assert.Equal(folded ? 9.5 : 10, triangles.Item2);
        }
        else
        {
            Assert.Null(result);
        }

        static T Open<T>(string name, byte[] record) where T : TdbDocument
        {
            using var stream = new MemoryStream(Gzip(record));
            return Assert.IsType<T>(TdbFile.Open(stream, name));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void KeepsHoleAndFollowingCoverAsSeparateSourceFaces(bool reversed)
    {
        var definitions = Open<LegacyReferenceDefinitionsDocument>("definitions.tsfodat", LegacyReferenceTexturedCoveredHole(18));
        var instances = Open<LegacyReferenceInstancesDocument>("instances.tsfodat", LegacyReferenceInstanceRecord(18, 5, 3, 25));
        var drawables = Open<LegacyReferenceDrawablesDocument>("objects.tsfodat", LegacyReferenceDrawableRecord(1, 5, 3, 25));
        var zkit = Open<LegacyReferenceZKitDocument>("zkit.tsfodat", LegacyReferenceZKitCoveredHole(1, reversed));
        var result = zkit.CreateTriangleLookup(instances, drawables).ResolveTriangles(Assert.Single(definitions.Meshes));

        if (reversed)
        {
            Assert.Null(result);
        }
        else
        {
            var triangles = Assert.IsType<ValueTuple<IReadOnlyList<int>, double>>(result);
            Assert.Equal(new[] { 0, 1, 5, 5, 8, 0, 8, 4, 0, 1, 2, 6, 1, 6, 5, 2, 3, 7, 2, 7, 6, 3, 0, 4,
                3, 4, 7, 4, 8, 6, 8, 5, 6, 4, 6, 7 }, triangles.Item1);
            Assert.Equal(16, triangles.Item2);
        }

        static T Open<T>(string name, byte[] record) where T : TdbDocument
        {
            using var stream = new MemoryStream(Gzip(record));
            return Assert.IsType<T>(TdbFile.Open(stream, name));
        }
    }

    [Theory]
    [InlineData(.925f, .3f, true)]
    [InlineData(.925f, .29999992f, true)]
    [InlineData(.95f, .3f, false)]
    [InlineData(.925f, 0f, false)]
    public void RepairsARoundedObliqueFoldOnlyWhenTheSavedNormalSupportsThePlane(float height, float normalX, bool resolves)
    {
        var definitions = Open<LegacyReferenceDefinitionsDocument>("definitions.tsfodat",
            LegacyReferenceTexturedConcaveMesh(18, height, tilted: true));
        var instances = Open<LegacyReferenceInstancesDocument>("instances.tsfodat", LegacyReferenceInstanceRecord(18, 5, 3, 25));
        var drawables = Open<LegacyReferenceDrawablesDocument>("objects.tsfodat", LegacyReferenceDrawableRecord(1, 5, 3, 25));
        var zkit = Open<LegacyReferenceZKitDocument>("zkit.tsfodat",
            LegacyReferenceZKitConcaveMesh(1, height, tilted: true, normalX: normalX));
        var result = zkit.CreateTriangleLookup(instances, drawables).ResolveTriangles(Assert.Single(definitions.Meshes));

        if (resolves)
        {
            var triangles = Assert.IsType<ValueTuple<IReadOnlyList<int>, double>>(result);
            Assert.Equal(new[] { 0, 3, 2, 3, 1, 2, 4, 5, 6 }, triangles.Item1);
        }
        else
        {
            Assert.Null(result);
        }

        static T Open<T>(string name, byte[] record) where T : TdbDocument
        {
            using var stream = new MemoryStream(Gzip(record));
            return Assert.IsType<T>(TdbFile.Open(stream, name));
        }
    }

    [Theory]
    [InlineData(-1e-9, true)]
    [InlineData(1e-9, false)]
    public void RestoresARoundedZKitTriangleOnlyWhenItsSourceWindingMatches(double offset, bool resolves)
    {
        var definitions = Open<LegacyReferenceDefinitionsDocument>("definitions.tsfodat",
            LegacyReferenceTexturedRoundedMesh(18, offset));
        var instances = Open<LegacyReferenceInstancesDocument>("instances.tsfodat", LegacyReferenceInstanceRecord(18, 5, 3, 25));
        var drawables = Open<LegacyReferenceDrawablesDocument>("objects.tsfodat", LegacyReferenceDrawableRecord(1, 5, 3, 25));
        var zkit = Open<LegacyReferenceZKitDocument>("zkit.tsfodat", LegacyReferenceZKitRoundedMesh(1));
        var result = zkit.CreateTriangleLookup(instances, drawables).ResolveTriangles(Assert.Single(definitions.Meshes));

        if (resolves)
        {
            var triangles = Assert.IsType<ValueTuple<IReadOnlyList<int>, double>>(result);
            Assert.Equal(new[] { 0, 3, 1, 0, 1, 2, 4, 5, 6 }, triangles.Item1);
            Assert.Equal(6 - 1.5 * offset, triangles.Item2, 12);
        }
        else
        {
            Assert.Null(result);
        }

        static T Open<T>(string name, byte[] record) where T : TdbDocument
        {
            using var stream = new MemoryStream(Gzip(record));
            return Assert.IsType<T>(TdbFile.Open(stream, name));
        }
    }

    [Theory]
    [InlineData(0f, true)]
    [InlineData(2e-9f, false)]
    public void RestoresProjectedBoundaryOnlyWhenTheSavedVerticesAreCollinear(float boundaryOffset, bool resolves)
    {
        var definitions = Open<LegacyReferenceDefinitionsDocument>("definitions.tsfodat",
            LegacyReferenceTexturedRetracedMesh(18, 1e-9, perpendicular: true));
        var instances = Open<LegacyReferenceInstancesDocument>("instances.tsfodat", LegacyReferenceInstanceRecord(18, 5, 3, 25));
        var drawables = Open<LegacyReferenceDrawablesDocument>("objects.tsfodat", LegacyReferenceDrawableRecord(1, 5, 3, 25));
        var zkit = Open<LegacyReferenceZKitDocument>("zkit.tsfodat", LegacyReferenceZKitRetracedMesh(1, boundaryOffset));
        var result = zkit.CreateTriangleLookup(instances, drawables).ResolveTriangles(Assert.Single(definitions.Meshes));

        if (resolves)
        {
            var triangles = Assert.IsType<ValueTuple<IReadOnlyList<int>, double>>(result);
            Assert.Equal(new[] { 2, 4, 3, 4, 0, 3, 3, 5, 2, 5, 1, 2, 6, 7, 8 }, triangles.Item1);
            Assert.Equal(1e-9, Assert.Single(definitions.Meshes).Vertices[triangles.Item1[7]].Z);
        }
        else
        {
            Assert.Null(result);
        }

        static T Open<T>(string name, byte[] record) where T : TdbDocument
        {
            using var stream = new MemoryStream(Gzip(record));
            return Assert.IsType<T>(TdbFile.Open(stream, name));
        }
    }

    [Theory]
    [InlineData(0, 0, true)]
    [InlineData(0.000001, 0, false)]
    [InlineData(1e-9, 1, false)]
    [InlineData(1e-9, 2, true)]
    public void RestoresAnOmittedUvCornerWithAStraightChainOrTwoSavedEdges(double boundaryVertexY, int edgeCount, bool resolves)
    {
        var definitions = Open<LegacyReferenceDefinitionsDocument>("definitions.tsfodat",
            LegacyReferenceTexturedSeamRecord(18, boundaryVertexY));
        var instances = Open<LegacyReferenceInstancesDocument>("instances.tsfodat", LegacyReferenceInstanceRecord(18, 5, 3, 25));
        var drawables = Open<LegacyReferenceDrawablesDocument>("objects.tsfodat", LegacyReferenceDrawableRecord(1, 5, 3, 25));
        ushort[]? sourceEdges = edgeCount switch
        {
            1 => [0, 0, 4, 0],
            2 => [0, 0, 4, 0, 4, 0, 1, 0],
            _ => null,
        };
        var zkit = Open<LegacyReferenceZKitDocument>("zkit.tsfodat",
            LegacyReferenceZKitTexturedSeamRecord(1, [0, 1, 2, 1, 3, 2], sourceEdges));
        var definition = Assert.Single(definitions.Meshes);
        var topology = zkit.CreateTriangleLookup(instances, drawables).ResolveTriangles(definition);

        if (resolves)
        {
            var triangles = Assert.IsType<ValueTuple<IReadOnlyList<int>, double>>(topology);
            Assert.Equal(new[] { 0, 6, 2, 6, 1, 2, 3, 5, 4 }, triangles.Item1);
            Assert.Equal(1 - .5 * boundaryVertexY, triangles.Item2, 12);
            Assert.Equal(new TrimBimTextureCoordinate(.1f, .1f), definition.TextureCoordinates![6]);
        }
        else
        {
            Assert.Null(topology);
        }

        static T Open<T>(string name, byte[] record) where T : TdbDocument
        {
            using var stream = new MemoryStream(Gzip(record));
            return Assert.IsType<T>(TdbFile.Open(stream, name));
        }
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(.125, false)]
    public void RestoresSeveralStraightEdgesWhenTheRetracedBoundaryCancels(double offset, bool resolves)
    {
        var definitions = Open<LegacyReferenceDefinitionsDocument>("definitions.tsfodat",
            LegacyReferenceTexturedRetracedMesh(18, offset));
        var instances = Open<LegacyReferenceInstancesDocument>("instances.tsfodat", LegacyReferenceInstanceRecord(18, 5, 3, 25));
        var drawables = Open<LegacyReferenceDrawablesDocument>("objects.tsfodat", LegacyReferenceDrawableRecord(1, 5, 3, 25));
        var zkit = Open<LegacyReferenceZKitDocument>("zkit.tsfodat", LegacyReferenceZKitRetracedMesh(1));
        var result = zkit.CreateTriangleLookup(instances, drawables).ResolveTriangles(Assert.Single(definitions.Meshes));

        if (resolves)
        {
            var triangles = Assert.IsType<ValueTuple<IReadOnlyList<int>, double>>(result);
            Assert.Equal(new[] { 2, 4, 3, 4, 0, 3, 3, 5, 2, 5, 1, 2, 6, 7, 8 }, triangles.Item1);
            Assert.Equal(6, triangles.Item2);
        }
        else
        {
            Assert.Null(result);
        }

        static T Open<T>(string name, byte[] record) where T : TdbDocument
        {
            using var stream = new MemoryStream(Gzip(record));
            return Assert.IsType<T>(TdbFile.Open(stream, name));
        }
    }

    [Theory]
    [InlineData(0f, true)]
    [InlineData(.125f, false)]
    public void RestoresTexturedTJunctionOnlyWhenTheSourceChainIsStraight(float offset, bool resolves)
    {
        var definitions = Open<LegacyReferenceDefinitionsDocument>("definitions.tsfodat",
            LegacyReferenceTexturedJunctionMesh(18, offset));
        var instances = Open<LegacyReferenceInstancesDocument>("instances.tsfodat", LegacyReferenceInstanceRecord(18, 5, 3, 25));
        var drawables = Open<LegacyReferenceDrawablesDocument>("objects.tsfodat", LegacyReferenceDrawableRecord(1, 5, 3, 25));
        var zkit = Open<LegacyReferenceZKitDocument>("zkit.tsfodat", LegacyReferenceZKitJunctionMesh(1, offset));
        var result = zkit.CreateTriangleLookup(instances, drawables).ResolveTriangles(Assert.Single(definitions.Meshes));

        if (resolves)
        {
            var triangles = Assert.IsType<ValueTuple<IReadOnlyList<int>, double>>(result);
            Assert.Equal(new[] { 0, 3, 2, 3, 4, 2, 4, 1, 2, 3, 5, 4, 6, 7, 8 }, triangles.Item1);
            Assert.Equal(3.5, triangles.Item2);
        }
        else
        {
            Assert.Null(result);
        }

        static T Open<T>(string name, byte[] record) where T : TdbDocument
        {
            using var stream = new MemoryStream(Gzip(record));
            return Assert.IsType<T>(TdbFile.Open(stream, name));
        }
    }

    [Theory]
    [InlineData(0f, true)]
    [InlineData(.125f, false)]
    public void RepairsFoldedConcaveTrianglesOnlyInTheirSourcePlane(float cornerHeight, bool resolves)
    {
        var definitions = Open<LegacyReferenceDefinitionsDocument>("definitions.tsfodat",
            LegacyReferenceTexturedConcaveMesh(18, cornerHeight));
        var instances = Open<LegacyReferenceInstancesDocument>("instances.tsfodat", LegacyReferenceInstanceRecord(18, 5, 3, 25));
        var drawables = Open<LegacyReferenceDrawablesDocument>("objects.tsfodat", LegacyReferenceDrawableRecord(1, 5, 3, 25));
        var zkit = Open<LegacyReferenceZKitDocument>("zkit.tsfodat", LegacyReferenceZKitConcaveMesh(1, cornerHeight));
        var result = zkit.CreateTriangleLookup(instances, drawables).ResolveTriangles(Assert.Single(definitions.Meshes));

        if (resolves)
        {
            var triangles = Assert.IsType<ValueTuple<IReadOnlyList<int>, double>>(result);
            Assert.Equal(new[] { 0, 3, 2, 3, 1, 2, 4, 5, 6 }, triangles.Item1);
            Assert.Equal(1.75, triangles.Item2);
        }
        else
        {
            Assert.Null(result);
        }

        static T Open<T>(string name, byte[] record) where T : TdbDocument
        {
            using var stream = new MemoryStream(Gzip(record));
            return Assert.IsType<T>(TdbFile.Open(stream, name));
        }
    }

    [Theory]
    [InlineData("matching", true)]
    [InlineData("missing face", false)]
    [InlineData("face order reversed", false)]
    [InlineData("triangle winding reversed", false)]
    public void ResolvesWeldedZKitVerticesToTheOriginalUvSeam(string savedGeometry, bool resolves)
    {
        var definitions = Open<LegacyReferenceDefinitionsDocument>("definitions.tsfodat", LegacyReferenceTexturedSeamRecord(18));
        var instances = Open<LegacyReferenceInstancesDocument>("instances.tsfodat", LegacyReferenceInstanceRecord(18, 5, 3, 25));
        var drawables = Open<LegacyReferenceDrawablesDocument>("objects.tsfodat", LegacyReferenceDrawableRecord(1, 5, 3, 25));
        ushort[] indices = savedGeometry switch
        {
            "missing face" => [0, 1, 2],
            "face order reversed" => [1, 3, 2, 0, 1, 2],
            "triangle winding reversed" => [0, 2, 1, 1, 3, 2],
            _ => [0, 1, 2, 1, 3, 2],
        };
        var zkit = Open<LegacyReferenceZKitDocument>("zkit.tsfodat", LegacyReferenceZKitTexturedSeamRecord(1, indices));
        var definition = Assert.Single(definitions.Meshes);
        var topology = zkit.CreateTriangleLookup(instances, drawables).ResolveTriangles(definition);

        if (resolves)
        {
            var triangles = Assert.IsType<ValueTuple<IReadOnlyList<int>, double>>(topology);
            Assert.Equal(new[] { 0, 1, 2, 3, 5, 4 }, triangles.Item1);
            Assert.Equal(1, triangles.Item2);
            Assert.Equal(definition.Vertices[1], definition.Vertices[3]);
            Assert.NotEqual(definition.TextureCoordinates![1], definition.TextureCoordinates[3]);
        }
        else
        {
            Assert.Null(topology);
        }

        static T Open<T>(string name, byte[] record) where T : TdbDocument
        {
            using var stream = new MemoryStream(Gzip(record));
            return Assert.IsType<T>(TdbFile.Open(stream, name));
        }
    }

    [Theory]
    [InlineData(0.00000002f, "same", true)]
    [InlineData(0.00000002f, "missing", false)]
    [InlineData(0.00000002f, "different", false)]
    [InlineData(0.000002f, "same", false)]
    public void ResolvesNearOriginZKitOffsetsOnlyWithMatchingContourEdges(float firstVertexX, string boundary, bool resolves)
    {
        var definitions = Open<LegacyReferenceDefinitionsDocument>("definitions.tsfodat", LegacyReferenceCrossedContourMesh(18));
        var instances = Open<LegacyReferenceInstancesDocument>("instances.tsfodat", LegacyReferenceInstanceRecord(18, 5, 3, 25));
        var drawables = Open<LegacyReferenceDrawablesDocument>("objects.tsfodat", LegacyReferenceDrawableRecord(1, 5, 3, 25));
        ushort[] contourEdges =
        [
            4, 0, 5, 0, 5, 0, 6, 0, 6, 0, 4, 0,
            0, 0, 1, 0, 1, 0, 2, 0, 2, 0, 3, 0, 3, 0, 0, 0,
        ];
        ushort[] edges = boundary switch
        {
            "same" => contourEdges,
            "different" => contourEdges[..^4],
            _ => [],
        };
        var zkit = Open<LegacyReferenceZKitDocument>("zkit.tsfodat",
            LegacyReferenceZKitCrossedContourRecord(1, firstVertexX: firstVertexX, definitionEdges: edges));
        var topology = zkit.CreateTriangleLookup(instances, drawables).ResolveTriangles(Assert.Single(definitions.Meshes));

        if (resolves)
        {
            var triangles = Assert.IsType<ValueTuple<IReadOnlyList<int>, double>>(topology);
            Assert.Equal(new[] { 4, 5, 6, 0, 3, 2, 3, 1, 2 }, triangles.Item1);
            Assert.Equal(6, triangles.Item2);
        }
        else
        {
            Assert.Null(topology);
        }

        static T Open<T>(string name, byte[] record) where T : TdbDocument
        {
            using var stream = new MemoryStream(Gzip(record));
            return Assert.IsType<T>(TdbFile.Open(stream, name));
        }
    }

    [Theory]
    [InlineData("matching", true)]
    [InlineData("different owner", false)]
    [InlineData("displaced vertices", false)]
    [InlineData("missing drawable", false)]
    [InlineData("different diagonal", false)]
    public void ResolvesZKitTrianglesOnlyWhenAllPlacementsAgree(string secondPlacement, bool resolves)
    {
        var definitions = Open<LegacyReferenceDefinitionsDocument>("definitions.tsfodat", LegacyReferenceCrossedContourMesh(18));
        var instances = Open<LegacyReferenceInstancesDocument>("instances.tsfodat",
            LegacyReferenceInstanceRecord(18, 5, 3, 25), LegacyReferenceInstanceRecord(18, 5, 3, 26));
        var drawables = Open<LegacyReferenceDrawablesDocument>("objects.tsfodat",
            LegacyReferenceDrawableRecord(1, 5, 3, 25),
            LegacyReferenceDrawableRecord(2, 5, 3, secondPlacement == "different owner" ? 27u : 26u));
        var records = new List<byte[]> { LegacyReferenceZKitCrossedContourRecord(1) };
        if (secondPlacement != "missing drawable")
            records.Add(LegacyReferenceZKitCrossedContourRecord(2, displaced: secondPlacement == "displaced vertices",
                alternateDiagonal: secondPlacement == "different diagonal"));
        var zkit = Open<LegacyReferenceZKitDocument>("zkit.tsfodat", records.ToArray());
        var lookup = zkit.CreateTriangleLookup(instances, drawables);
        var definition = Assert.Single(definitions.Meshes);
        var topology = lookup.ResolveTriangles(definition);

        if (resolves)
        {
            var triangles = Assert.IsType<ValueTuple<IReadOnlyList<int>, double>>(topology);
            Assert.Equal(new[] { 4, 5, 6, 0, 3, 2, 3, 1, 2 }, triangles.Item1);
            Assert.Equal(6, triangles.Item2);
        }
        else
        {
            Assert.Null(topology);
        }
        Assert.Null(lookup.ResolveTriangles(definition with { Id = 19 }));

        static T Open<T>(string name, params byte[][] records) where T : TdbDocument
        {
            using var stream = new MemoryStream(Gzip(Concat(records)));
            return Assert.IsType<T>(TdbFile.Open(stream, name));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReadsBothSavedZKitEdgeGroups(bool hasEdges)
    {
        ushort[] first = hasEdges ? [0, 1, 2, 0, 1, 0, 2, 1] : [];
        ushort[] second = hasEdges ? [0, 0, 1, 1] : [];
        using var file = new MemoryStream(Gzip(LegacyReferenceZKitMeshRecord(11,
            firstEdgeValues: first, secondEdgeValues: second)));
        var document = Assert.IsType<LegacyReferenceZKitDocument>(TdbFile.Open(file, "zkit.tsfodat"));
        var mesh = Assert.Single(document.Meshes);

        LegacyReferenceZKitEdge[] expectedFirst = hasEdges ? [new(0, 1, 2, 0), new(1, 0, 2, 1)] : [];
        LegacyReferenceZKitEdge[] expectedSecond = hasEdges ? [new(0, 0, 1, 1)] : [];
        Assert.Equal(expectedFirst, mesh.FirstEdges);
        Assert.Equal(expectedSecond, mesh.SecondEdges);
        Assert.Equal(new ushort[] { 0, 1, 2 }, mesh.TriangleCornerIndices);
        Assert.Equal(new ushort[] { 0, 1, 2, 2 }, mesh.LineVertexIndices);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public void RejectsInvalidZKitEdgeData(bool firstGroup, bool oddPairCount)
    {
        ushort[] bad = oddPairCount ? [0, 0] : firstGroup ? [0, 0, 3, 0] : [0, 2, 1, 0];
        ushort[] valid = [0, 0, 1, 0];
        using var file = new MemoryStream(Gzip(LegacyReferenceZKitMeshRecord(11,
            firstEdgeValues: firstGroup ? bad : valid, secondEdgeValues: firstGroup ? valid : bad)));
        string message = Assert.Throws<InvalidDataException>(() => TdbFile.Open(file, "zkit.tsfodat")).Message;
        if (oddPairCount)
            Assert.Contains(firstGroup ? "first ZKit edge pair count" : "second ZKit edge pair count", message);
        else
            Assert.Contains(firstGroup ? "outside the vertex list" : "outside the normal list", message);
    }

    [Fact]
    public void ReadsZKitMeshEnvelopeAfterTheEdgeBuffers()
    {
        byte[] trailer = LegacyReferenceZKitAxisTrailer(.123456789012345, -1.5f, .25f, .75f, 3.5f, 1.25f, -.5f);
        using var stream = new MemoryStream(Gzip(LegacyReferenceZKitMeshRecord(11,
            firstEdgeValues: [0, 1, 1, 0], secondEdgeValues: [1, 0, 2, 0], trailer: trailer)));

        var document = Assert.IsType<LegacyReferenceZKitDocument>(TdbFile.Open(stream, "zkit.tsfodat"));
        var mesh = Assert.Single(document.Meshes);
        Assert.Equal(new LegacyReferenceZKitAxisEnvelope(new(-1.5, .25, .75), new(3.5, 1.25, -.5), .123456789012345),
            mesh.AxisEnvelope);
        Assert.Equal(new(10, 20, 30), mesh.Origin);
        Assert.True(mesh.UnparsedTrailer.IsEmpty);
    }

    [Theory]
    [InlineData(0, 12)]
    [InlineData(99, 36)]
    public void PreservesUnrecognizedZKitMeshTrailers(int tag, int size)
    {
        byte[] trailer = Enumerable.Range(0, size).Select(value => (byte)value).ToArray();
        Le32(tag).CopyTo(trailer, 0);
        using var stream = new MemoryStream(Gzip(LegacyReferenceZKitMeshRecord(11, trailer: trailer)));

        var document = Assert.IsType<LegacyReferenceZKitDocument>(TdbFile.Open(stream, "zkit.tsfodat"));
        var mesh = Assert.Single(document.Meshes);
        Assert.Null(mesh.AxisEnvelope);
        Assert.Equal(trailer, mesh.UnparsedTrailer.ToArray());
    }

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(double.NaN, 0)]
    [InlineData(1, float.PositiveInfinity)]
    public void KeepsMeshWithAnInvalidZKitAxisEnvelope(double diameter, float startX)
    {
        byte[] trailer = LegacyReferenceZKitAxisTrailer(diameter, startX, 0, 0, 1, 0, 0);
        using var stream = new MemoryStream(Gzip(LegacyReferenceZKitMeshRecord(11, trailer: trailer)));

        var document = Assert.IsType<LegacyReferenceZKitDocument>(TdbFile.Open(stream, "zkit.tsfodat"));
        var mesh = Assert.Single(document.Meshes);
        Assert.Null(mesh.AxisEnvelope);
        Assert.Equal(trailer, mesh.UnparsedTrailer.ToArray());
        Assert.Equal(new ushort[] { 0, 1, 2 }, mesh.TriangleCornerIndices);
    }

    [Fact]
    public void RejectsZKitIndicesAndCountsThatCrossTheirBuffers()
    {
        byte[] invalidIndex = LegacyReferenceZKitMeshRecord(11, lastTriangleCorner: 3);
        using var indexStream = new MemoryStream(Gzip(invalidIndex));
        Assert.Contains("ZKit geometry index", Assert.Throws<InvalidDataException>(
            () => TdbFile.Open(indexStream, "zkit.tsfodat")).Message);

        byte[] invalidCount = LegacyReferenceZKitMeshRecord(11);
        Le32(-1).CopyTo(invalidCount, 8 + 28);
        using var countStream = new MemoryStream(Gzip(invalidCount));
        Assert.Contains("ZKit mesh buffers", Assert.Throws<InvalidDataException>(
            () => TdbFile.Open(countStream, "zkit.tsfodat")).Message);
    }

    [Fact]
    public void ReadsKnownIfcTypesAndUsesDistinctStoreyPlacementsOnly()
    {
        const string ifcId = "0000000000000000000001";
        byte[] otherFamily = LegacyTypedReferenceObjectRecord(6, ifcId, 69, 8);
        otherFamily[8 + 52] = 1;
        using var file = new MemoryStream(Gzip(Concat(
            LegacyTypedReferenceObjectRecord(1, ifcId, 69, -1.25),
            LegacyTypedReferenceObjectRecord(2, ifcId, 69, 0, x: 1),
            LegacyTypedReferenceObjectRecord(3, ifcId, 69, 0),
            LegacyTypedReferenceObjectRecord(4, ifcId, 69),
            LegacyTypedReferenceObjectRecord(5, null, 69, 8),
            otherFamily,
            LegacyTypedReferenceObjectRecord(7, ifcId, 999),
            LegacyTypedReferenceObjectRecord(8, ifcId, 29))));
        var document = Assert.IsType<LegacyReferenceObjectsDocument>(TdbFile.Open(file, "foreignobjects.tsfodat"));

        Assert.Equal(new[] { "IFCBUILDINGSTOREY", "IFCBUILDINGSTOREY", "IFCBUILDINGSTOREY", "IFCBUILDINGSTOREY",
            null, null, null, "IFCWALL" }, document.Objects.Select(item => item.IfcTypeName));
        Assert.Equal(new double?[] { -1.25, 0, null, null, null, null, null, null },
            document.Objects.Select(item => item.StoreyElevation));
        Assert.Equal(ifcId, document.Objects[6].IfcGlobalId);
    }

    [Theory]
    [InlineData(9u, "IFCREINFORCINGBAR")]
    [InlineData(10u, "IFCREINFORCINGMESH")]
    [InlineData(63u, "IFCGRID")]
    public void ReadsSavedReinforcementAndGridClasses(uint code, string expected)
    {
        const string ifcId = "0000000000000000000001";
        using var file = new MemoryStream(Gzip(Concat(
            LegacyTypedReferenceObjectRecord(1, ifcId, code),
            LegacyTypedReferenceObjectRecord(2, null, code))));
        var document = Assert.IsType<LegacyReferenceObjectsDocument>(TdbFile.Open(file, "foreignobjects.tsfodat"));

        Assert.Equal(new[] { expected, null }, document.Objects.Select(item => item.IfcTypeName));
    }

    [Fact]
    public void RejectsNonFiniteStoreyPlacement()
    {
        using var file = new MemoryStream(Gzip(LegacyTypedReferenceObjectRecord(1, "0000000000000000000001", 69, double.NaN)));
        Assert.Contains("Non-finite reference cache coordinate", Assert.Throws<InvalidDataException>(
            () => TdbFile.Open(file, "foreignobjects.tsfodat")).Message);
    }

    [Theory]
    [InlineData(68, 255, "geometry key count")]
    [InlineData(84, '4', "IFC GlobalId")]
    [InlineData(85, '?', "IFC GlobalId")]
    [InlineData(106, 'A', "IFC GlobalId")]
    public void RejectsInvalidForeignObjectFields(int offset, int value, string expected)
    {
        byte[] bytes = LegacyReferenceObjectRecord(25, "0000000000000000000001");
        bytes[offset] = (byte)value;
        using var file = new MemoryStream(Gzip(bytes));
        Assert.Contains(expected, Assert.Throws<InvalidDataException>(() => TdbFile.Open(file, "foreignobjects.tsfodat")).Message);
    }

    [Fact]
    public void RejectsATruncatedIfcIdentityAndDuplicateForeignObjectKeys()
    {
        byte[] record = LegacyReferenceObjectRecord(25, "0000000000000000000001");
        using var truncated = new MemoryStream(Gzip(LegacyReferenceRecord(25, record[8..^1])));
        using var duplicate = new MemoryStream(Gzip(Concat(record, record)));
        Assert.Contains("Reference cache IFC identity", Assert.Throws<InvalidDataException>(
            () => TdbFile.Open(truncated, "foreignobjects.tsfodat")).Message);
        Assert.Contains("Duplicate reference cache object ID", Assert.Throws<InvalidDataException>(
            () => TdbFile.Open(duplicate, "foreignobjects.tsfodat")).Message);
    }

    [Fact]
    public void ReadsStoredHierarchyKeysEndpointsAndRawCodesInFileOrder()
    {
        using var file = new MemoryStream(Gzip(Concat(LegacyReferenceRelationRecord(9, 6, 11, 12),
            LegacyReferenceRelationRecord(2, 0, 18, 30), LegacyReferenceRelationRecord(5, uint.MaxValue, 10, 20))));
        Assert.Equal(TdbFileKind.Unknown, TdbFile.DetectKind(file, "relationships.tsfodat"));
        Assert.Equal(TdbFileKind.LegacyReferenceHierarchy, TdbFile.DetectKind(file, "HIERARCHY.TSFODAT"));
        var document = Assert.IsType<LegacyReferenceHierarchyDocument>(TdbFile.Open(file, "hierarchy.tsfodat"));
        Assert.Equal(new[] { new LegacyReferenceRelation(9, 11, 12, 6), new LegacyReferenceRelation(2, 18, 30, 0),
            new LegacyReferenceRelation(5, 10, 20, uint.MaxValue) }, document.Relations);
        using var empty = new MemoryStream(Gzip([]));
        Assert.Empty(Assert.IsType<LegacyReferenceHierarchyDocument>(TdbFile.Open(empty, "hierarchy.tsfodat")).Relations);
    }

    [Fact]
    public void ReadsCalculatedGeometryValuesByTheirObjectKeys()
    {
        using var file = new MemoryStream(Gzip(Concat(
            LegacyReferenceCalculatedGeometryRecord(2, 25, 1.25, 12, -1500, 2000, 42, 1),
            LegacyReferenceCalculatedGeometryRecord(1, 18, 0.0625, 0.5, 0, -750, 125, 0))));
        var document = Assert.IsType<LegacyReferenceAttributesDocument>(TdbFile.Open(file, "attributes.tsfodat"));
        Assert.Equal(new LegacyReferenceGeometryValues(1.25, 12, new(-1500, 2000, 42), true), document.CalculatedGeometryValues[25]);
        Assert.Equal(new LegacyReferenceGeometryValues(0.0625, 0.5, new(0, -750, 125), false), document.CalculatedGeometryValues[18]);
    }

    [Fact]
    public void ReadsSolidAndHollowCircularExtrusions()
    {
        using var file = new MemoryStream(Gzip(Concat(
            LegacyReferenceCircularHollowExtrusionRecord(2, 25),
            LegacyReferenceCircularHollowExtrusionRecord(5, 18, radius: 60, thickness: 5, profileName: "Труба 🟦"),
            LegacyReferenceCircularExtrusionRecord(6, 28, radius: 80, profileName: "Круг 🟦"),
            LegacyReferenceNameRecord(7, 18, "Other profile"))));
        var document = Assert.IsType<LegacyReferenceAttributesDocument>(TdbFile.Open(file, "attributes.tsfodat"));
        Assert.Equal(2, document.CircularHollowExtrusions.Count);
        Assert.Equal(new LegacyReferenceCircularHollowExtrusion(new(1250, -500, 3000), new(0, 1, 0), new(6000, 0, -8000), 125, 2),
            document.CircularHollowExtrusions[25]);
        Assert.Equal(new LegacyReferenceCircularHollowExtrusion(new(1250, -500, 3000), new(0, 1, 0), new(6000, 0, -8000), 60, 5,
            "Труба 🟦"), document.CircularHollowExtrusions[18]);
        Assert.Equal("Other profile", document.Labels[18].Name);
        var (objectId, solid) = Assert.Single(document.CircularExtrusions);
        Assert.Equal(28U, objectId);
        Assert.Equal(new LegacyReferenceCircularExtrusion(new(1250, -500, 3000), new(0, 1, 0), new(6000, 0, -8000), 80, "Круг 🟦"),
            solid);
    }

    [Fact]
    public void ReadsSavedRectangularDimensionsInProfileOrder()
    {
        using var file = new MemoryStream(Gzip(Concat(
            LegacyReferenceRectangularExtrusionRecord(1, 25, profileName: "Полоса 🟦"),
            LegacyReferenceRectangularExtrusionRecord(2, 26, xDimension: 60, yDimension: 100),
            LegacyReferenceCircularExtrusionRecord(3, 27))));
        var document = Assert.IsType<LegacyReferenceAttributesDocument>(TdbFile.Open(file, "attributes.tsfodat"));
        Assert.Equal(2, document.RectangularExtrusions.Count);
        Assert.Equal(new LegacyReferenceRectangularExtrusion(new(1250, -500, 3000), new(0, 1, 0),
            new(6000, 0, -8000), 240, 80, "Полоса 🟦"), document.RectangularExtrusions[25]);
        Assert.Equal(new LegacyReferenceRectangularExtrusion(new(1250, -500, 3000), new(0, 1, 0),
            new(6000, 0, -8000), 60, 100), document.RectangularExtrusions[26]);
        Assert.Single(document.CircularExtrusions);
    }

    [Fact]
    public void ReadsISectionAndAngleExtrusionsWithDistinctDimensionsAndFillets()
    {
        using var file = new MemoryStream(Gzip(Concat(
            LegacyReferenceISectionExtrusionRecord(1, 25, "Двутавр 🟦"),
            LegacyReferenceAngleExtrusionRecord(2, 26, "Уголок 🟦"),
            LegacyReferenceISectionExtrusionRecord(3, 29, rootRadius: 0))));
        var document = Assert.IsType<LegacyReferenceAttributesDocument>(TdbFile.Open(file, "attributes.tsfodat"));
        Assert.Equal(2, document.ISectionExtrusions.Count);
        Assert.Equal(new LegacyReferenceISectionExtrusion(new(1250, -500, 3000), new(0, 1, 0),
            new(6000, 0, -8000), new(375, 200, 8, 12, 16), "Двутавр 🟦"), document.ISectionExtrusions[25]);
        Assert.Equal(0, document.ISectionExtrusions[29].Section.RootRadius);
        var (objectId, angle) = Assert.Single(document.AngleExtrusions);
        Assert.Equal(26U, objectId);
        Assert.Equal(new LegacyReferenceAngleExtrusion(new(1250, -500, 3000), new(0, 1, 0),
            new(6000, 0, -8000), new(100, 75, 8), 10, "Уголок 🟦"), angle);
    }

    [Fact]
    public void ReadsNominalChannelExtrusions()
    {
        using var file = new MemoryStream(Gzip(Concat(
            LegacyReferenceChannelExtrusionRecord(1, 25, "Швеллер 🟦"),
            LegacyReferenceChannelExtrusionRecord(2, 26, rootRadius: 0),
            LegacyReferenceAngleExtrusionRecord(3, 27))));
        var document = Assert.IsType<LegacyReferenceAttributesDocument>(TdbFile.Open(file, "attributes.tsfodat"));

        Assert.Equal(2, document.ChannelExtrusions.Count);
        Assert.Equal(new LegacyReferenceChannelExtrusion(new(1250, -500, 3000), new(0, 1, 0),
            new(6000, 0, -8000), 175, 80, 7, 12, 9, "Швеллер 🟦"), document.ChannelExtrusions[25]);
        Assert.Null(document.ChannelExtrusions[26].ProfileName);
        Assert.Equal(0, document.ChannelExtrusions[26].RootRadius);
        Assert.Single(document.AngleExtrusions);
    }

    [Fact]
    public void ReadsNamedAndUnnamedCustomExtrusions()
    {
        using var file = new MemoryStream(Gzip(Concat(
            LegacyReferenceCustomExtrusionRecord(1, 25, "Контур 🟦"),
            LegacyReferenceCustomExtrusionRecord(2, 26),
            LegacyReferenceChannelExtrusionRecord(3, 27))));
        var document = Assert.IsType<LegacyReferenceAttributesDocument>(TdbFile.Open(file, "attributes.tsfodat"));

        Assert.Equal(2, document.CustomExtrusions.Count);
        Assert.Equal(new LegacyReferenceCustomExtrusion(new(1250, -500, 3000), new(0, 1, 0),
            new(6000, 0, -8000), "Контур 🟦"), document.CustomExtrusions[25]);
        Assert.Equal(new LegacyReferenceCustomExtrusion(new(1250, -500, 3000), new(0, 1, 0),
            new(6000, 0, -8000)), document.CustomExtrusions[26]);
        Assert.Single(document.ChannelExtrusions);
    }

    [Fact]
    public void ResolvesMatchingCustomProfileContoursAndHolesInStartFaceOrder()
    {
        var profile = Assert.Single(ResolveCustomProfile(endHoleShift: 0.05));
        Assert.Equal(25u, profile.ObjectId);
        Assert.Equal(new LegacyReferenceProfilePoint[] { new(0, 0), new(400, 0), new(400, 300), new(0, 300) },
            profile.Outer.Select(Round));
        Assert.Equal(2, profile.Holes.Count);
        Assert.Equal(new LegacyReferenceProfilePoint[] { new(50, 60), new(90, 60), new(60, 100) },
            profile.Holes[0].Select(Round));
        Assert.Equal(new LegacyReferenceProfilePoint[] { new(250, 200), new(290, 200), new(260, 235) },
            profile.Holes[1].Select(Round));

        static LegacyReferenceProfilePoint Round(LegacyReferenceProfilePoint point) =>
            new(Math.Round(point.X, 6), Math.Round(point.Y, 6));
    }

    [Theory]
    [InlineData(0.5, 0, false, false)]
    [InlineData(0, 0.5, false, false)]
    [InlineData(0, 0, true, false)]
    [InlineData(0, 0, false, true)]
    public void OmitsCustomProfilesWhenEndFacesOrInstancesAreAmbiguous(double endHoleShift, double endHoleDepth,
        bool extraFace, bool extraInstance)
    {
        Assert.Empty(ResolveCustomProfile(endHoleShift, endHoleDepth, extraFace, extraInstance));
    }

    private static LegacyReferenceCustomProfile[] ResolveCustomProfile(double endHoleShift, double endHoleDepth = 0,
        bool extraFace = false, bool extraInstance = false)
    {
        using var attributeFile = new MemoryStream(Gzip(LegacyReferenceCustomExtrusionRecord(1, 25)));
        var attributes = Assert.IsType<LegacyReferenceAttributesDocument>(TdbFile.Open(attributeFile, "attributes.tsfodat"));
        LegacyReferenceProfilePoint[] points =
        [
            new(0, 0), new(400, 0), new(400, 300), new(0, 300),
            new(50, 60), new(90, 60), new(60, 100), new(250, 200), new(290, 200), new(260, 235),
        ];
        var vertices = points.Select(point => ToMesh(point, 0)).Concat(points.Select((point, index) =>
            index == 4 ? ToMesh(point with { X = point.X + endHoleShift }, 10000 + endHoleDepth)
                : ToMesh(point, 10000))).ToArray();
        var polygons = new List<LegacyReferencePolygon>
        {
            new([0, 1, 2, 3], null), new([12, 11, 10, 13], null),
        };
        if (extraFace) polygons.Add(new([0, 1, 2], null));
        polygons.AddRange([new([4, 5, 6], 0), new([7, 8, 9], 0), new([18, 17, 19], 1), new([16, 14, 15], 1)]);

        var instance = new LegacyReferenceInstance(18, 5, 3, 25, new(1.25, -7.5, 13),
            new(0, 1, 0), new(-1, 0, 0), new(0, 0, 1));
        var instances = new LegacyReferenceInstancesDocument(extraInstance ? [instance, instance with { DefinitionId = 19 }] : [instance]);
        var definitions = new LegacyReferenceDefinitionsDocument([new(18, vertices, polygons)], [], 0);
        return attributes.ResolveCustomProfiles(instances, definitions).ToArray();

        static ModelVector3D ToMesh(LegacyReferenceProfilePoint point, double depth) => new(
            7 + point.X / 1000, -(0.8 * point.Y + 0.6 * depth) / 1000,
            -10 + (0.6 * point.Y - 0.8 * depth) / 1000);
    }

    [Fact]
    public void RejectsMalformedExtrusions()
    {
        byte[] valid = LegacyReferenceCircularHollowExtrusionRecord(1, 25);
        byte[] zeroDirection = valid.ToArray();
        Array.Clear(zeroDirection, 8 + 56, 3 * sizeof(double));
        OpenFails(LegacyReferenceRecord(1, valid[8..^1]), "extrusion length");
        OpenFails(zeroDirection, "extrusion frame");
        OpenFails(LegacyReferenceCircularHollowExtrusionRecord(1, 25, radius: double.PositiveInfinity), "profile dimensions");
        OpenFails(LegacyReferenceCircularHollowExtrusionRecord(1, 25, thickness: 125), "profile dimensions");
        OpenFails(Concat(valid, LegacyReferenceCircularHollowExtrusionRecord(2, 25)), "Duplicate");
        byte[] solid = LegacyReferenceCircularExtrusionRecord(3, 27);
        OpenFails(LegacyReferenceRecord(3, solid[8..^1]), "extrusion length");
        OpenFails(LegacyReferenceCircularExtrusionRecord(3, 27, radius: 0), "profile dimensions");
        OpenFails(Concat(solid, LegacyReferenceCircularExtrusionRecord(4, 27)), "Duplicate");
        byte[] rectangle = LegacyReferenceRectangularExtrusionRecord(5, 29);
        OpenFails(LegacyReferenceRecord(5, rectangle[8..^1]), "extrusion length");
        OpenFails(LegacyReferenceRectangularExtrusionRecord(5, 29, yDimension: double.NaN), "profile dimensions");
        OpenFails(LegacyReferenceRectangularExtrusionRecord(5, 29, xDimension: -1), "profile dimensions");
        OpenFails(Concat(rectangle, LegacyReferenceRectangularExtrusionRecord(6, 29)), "Duplicate");
        OpenFails(LegacyReferenceISectionExtrusionRecord(7, 30, webThickness: 0), "steel profile dimension");
        OpenFails(LegacyReferenceAngleExtrusionRecord(8, 31, rootRadius: -1), "steel profile dimension");
        byte[] angle = LegacyReferenceAngleExtrusionRecord(9, 31);
        OpenFails(LegacyReferenceRecord(9, angle[8..^1]), "extrusion length");
        OpenFails(Concat(angle, LegacyReferenceAngleExtrusionRecord(10, 31)), "Duplicate");
        byte[] channel = LegacyReferenceChannelExtrusionRecord(11, 32);
        OpenFails(LegacyReferenceRecord(11, channel[8..^1]), "extrusion length");
        OpenFails(LegacyReferenceChannelExtrusionRecord(11, 32, flangeThickness: double.PositiveInfinity), "steel profile dimension");
        OpenFails(LegacyReferenceChannelExtrusionRecord(11, 32, rootRadius: -1), "steel profile dimension");
        OpenFails(Concat(channel, LegacyReferenceChannelExtrusionRecord(12, 32)), "Duplicate");
        byte[] custom = LegacyReferenceCustomExtrusionRecord(13, 33);
        OpenFails(LegacyReferenceRecord(13, custom[8..^1]), "extrusion length");
        OpenFails(Concat(custom, LegacyReferenceCustomExtrusionRecord(14, 33)), "Duplicate");

        static void OpenFails(byte[] bytes, string reason)
        {
            using var stream = new MemoryStream(Gzip(bytes));
            Assert.Contains(reason, Assert.Throws<InvalidDataException>(() => TdbFile.Open(stream, "attributes.tsfodat")).Message);
        }
    }

    [Fact]
    public void ReadsIfcGlobalIdsFromTaggedIdentityAttributes()
    {
        using var file = new MemoryStream(Gzip(Concat(
            LegacyReferenceIdentityAttributeRecord(1, 25, "0123456789abcdefghij_$"),
            LegacyReferenceIdentityAttributeRecord(2, 26, "0000000000000000000026", tag: "NAME"),
            LegacyReferenceNameRecord(3, 25, "Beam"))));
        var document = Assert.IsType<LegacyReferenceAttributesDocument>(TdbFile.Open(file, "attributes.tsfodat"));
        Assert.Equal(new KeyValuePair<uint, string>(25, "0123456789abcdefghij_$"), Assert.Single(document.IfcGlobalIds));
        Assert.Equal("Beam", document.Labels[25].Name);
    }

    [Fact]
    public void RejectsInvalidOrDuplicateIfcGlobalIdAttributes()
    {
        const string globalId = "0000000000000000000025";
        Verify(LegacyReferenceIdentityAttributeRecord(1, 25, "4000000000000000000025"), "IFC GlobalId");
        Verify(LegacyReferenceIdentityAttributeRecord(1, 25, "000000000000000000002é"), "IFC GlobalId");
        Verify(LegacyReferenceIdentityAttributeRecord(1, 25, globalId[..^1]), "length");
        Verify(Concat(LegacyReferenceIdentityAttributeRecord(1, 25, globalId),
            LegacyReferenceIdentityAttributeRecord(2, 25, "0000000000000000000026")), "Duplicate");

        static void Verify(byte[] bytes, string reason)
        {
            using var file = new MemoryStream(Gzip(bytes));
            var error = Assert.Throws<InvalidDataException>(() => TdbFile.Open(file, "attributes.tsfodat"));
            Assert.Contains(reason, error.Message);
            Assert.IsType<long>(error.Data["Offset"]);
        }
    }

    [Fact]
    public void ReadsGridAxesInFileOrderWithRepeatedObjectKeys()
    {
        var start = new ModelVector3D(1000, -250, 18.25);
        var end = new ModelVector3D(4500, 5400, 18.25);
        using var file = new MemoryStream(Gzip(Concat(
            LegacyReferenceGridAxisRecord(9, 25, "Аа 🟦", start, end),
            LegacyReferenceGridAxisRecord(10, 25, "Aa", end, start),
            LegacyReferenceGridAxisRecord(11, 27, "", start, end))));
        var document = Assert.IsType<LegacyReferenceAttributesDocument>(TdbFile.Open(file, "attributes.tsfodat"));

        Assert.Equal(new LegacyReferenceGridAxis[] { new(25, "Аа 🟦", start, end), new(25, "Aa", end, start),
            new(27, null, start, end) }, document.GridAxes);
    }

    [Fact]
    public void ResolvesOnlyCompleteAndDistinctGridPlacementsInSavedOrder()
    {
        using var file = new MemoryStream(Gzip(Concat(
            LegacyReferenceGridAxisRecord(1, 25, "A", new(1000, 2000, 0), new(4000, 2000, 0)),
            LegacyReferenceGridAxisRecord(2, 25, "1", new(2000, 1000, 0), new(2000, 3000, 0)))));
        var attributes = Assert.IsType<LegacyReferenceAttributesDocument>(TdbFile.Open(file, "attributes.tsfodat"));
        TrimBimLineSegment first = new(new(4.00000000025, 2, 0), new(1, 2, 0));
        TrimBimLineSegment second = new(new(2, 1, 0), new(2, 3, 0));
        var definition = new LegacyReferenceCurveSet(18, [second, first], []);
        var placed = new LegacyReferenceInstance(18, 5, 3, 25, new(5, 6, 7), new(0, 1, 0), new(-1, 0, 0), new(0, 0, 1));
        var otherPlacement = placed with { Origin = new(8, 9, 10) };
        var results = attributes.ResolveGridPlacements(
            [placed with { ObjectId = 26 }, placed, placed, placed with { DefinitionId = 17 }, otherPlacement], [definition]).ToArray();

        Assert.Equal(new[] { placed, otherPlacement }, results.Select(match => match.Instance));
        Assert.All(results, match => Assert.Equal(attributes.GridAxes, match.Axes));
        Assert.Empty(attributes.ResolveGridPlacements([placed], [definition with { Segments = [first] }]));
        Assert.Empty(attributes.ResolveGridPlacements([placed], [definition with { Segments = [first, new(first.End, first.Start)] }]));
        Assert.Empty(attributes.ResolveGridPlacements([placed], [definition with { Segments = [first, new(second.Start, second.Start)] }]));
        Assert.Empty(attributes.ResolveGridPlacements([placed], [definition with { EnvelopeRadius = 0.1 }]));
        Assert.Empty(attributes.ResolveGridPlacements([placed], [definition with { Arcs = [default] }]));
    }

    [Fact]
    public void MatchesZKitGridOffsetsOnlyAgainstTheCorroboratedInstanceFrame()
    {
        using var file = new MemoryStream(Gzip(Concat(
            LegacyReferenceGridAxisRecord(1, 25, "A", new(1000, 2000, 0), new(4000, 2000, 0)),
            LegacyReferenceGridAxisRecord(2, 25, "1", new(2000, 1000, 0), new(2000, 3000, 0)))));
        var attributes = Assert.IsType<LegacyReferenceAttributesDocument>(TdbFile.Open(file, "attributes.tsfodat"));
        using var source = new MemoryStream(Gzip(LegacyReferenceInstanceRecord(18, 5, 3, 25)));
        var instances = Assert.IsType<LegacyReferenceInstancesDocument>(TdbFile.Open(source, "instances.tsfodat"));
        var drawables = new LegacyReferenceDrawablesDocument([new(1, 5, 3, 25)]);
        using var geometry = new MemoryStream(Gzip(LegacyReferenceZKitGridRecord(1)));
        var zkit = Assert.IsType<LegacyReferenceZKitDocument>(TdbFile.Open(geometry, "zkit.tsfodat"));

        var match = Assert.Single(attributes.ResolveZKitGridPlacements(instances, drawables, zkit));
        Assert.Equal(Assert.Single(drawables.ReadPlacedInstances()), match.Instance);
        Assert.Equal(Assert.Single(instances.Instances), match.AxisPlacement);
        Assert.Equal(attributes.GridAxes, match.Axes);

        var wrongLayer = new LegacyReferenceDrawablesDocument([new(1, 5, 4, 25)]);
        Assert.Empty(attributes.ResolveZKitGridPlacements(instances, wrongLayer, zkit));
        var wrongOrdinal = new LegacyReferenceDrawablesDocument([new(2, 5, 3, 25)]);
        Assert.Empty(attributes.ResolveZKitGridPlacements(instances, wrongOrdinal, zkit));
        var stale = new LegacyReferenceInstancesDocument([instances.Instances[0] with { Origin = default }]);
        Assert.Empty(attributes.ResolveZKitGridPlacements(stale, drawables, zkit));
        using var moved = new MemoryStream(Gzip(LegacyReferenceZKitGridRecord(1, movedEndpoint: true)));
        var movedZKit = Assert.IsType<LegacyReferenceZKitDocument>(TdbFile.Open(moved, "zkit.tsfodat"));
        Assert.Empty(attributes.ResolveZKitGridPlacements(instances, drawables, movedZKit));
    }

    [Fact]
    public void RecoversZKitGridLinesFromOrientedBoundsWithoutInstancePlacement()
    {
        using var file = new MemoryStream(Gzip(Concat(
            LegacyReferenceGridAxisRecord(1, 25, "A", new(1000, 2000, 0), new(4000, 2000, 0)),
            LegacyReferenceGridAxisRecord(2, 25, "1", new(2000, 1000, 0), new(2000, 3000, 0)))));
        var attributes = Assert.IsType<LegacyReferenceAttributesDocument>(TdbFile.Open(file, "attributes.tsfodat"));
        var drawables = new LegacyReferenceDrawablesDocument([new(1, 5, 3, 25)]);
        var bounds = new LegacyReferenceOrientedBounds(new(91, -39, 13), new(0, 1, 0), new(0, 0, 1), default, new(4, 3, 0));
        var objects = ReadObjects(bounds);

        var match = Assert.Single(attributes.RecoverZKitGridPlacements(objects, drawables, ReadGrid(LegacyReferenceZKitGridRecord(1))));
        Assert.Equal(Assert.Single(drawables.ReadPlacedInstances()), match.Instance);
        Assert.Equal(attributes.GridAxes, match.Axes);
        Assert.Equal(new TrimBimLineSegment[]
        {
            new(new(-0.75, -6.5, 13), new(-0.75, -3.5, 13)),
            new(new(0.25, -5.5, 13), new(-1.75, -5.5, 13)),
        }, match.PlacedSegments);

        Assert.Empty(attributes.RecoverZKitGridPlacements(ReadObjects(bounds with { AxisX = new(1, 0, 0) }),
            drawables, ReadGrid(LegacyReferenceZKitGridRecord(1))));
        Assert.Empty(attributes.RecoverZKitGridPlacements(objects, drawables,
            ReadGrid(LegacyReferenceZKitGridRecord(1, movedEndpoint: true))));
        Assert.Empty(attributes.RecoverZKitGridPlacements(objects, drawables,
            ReadGrid(LegacyReferenceZKitGridRecord(1, swappedEndpoints: true))));

        static LegacyReferenceObjectsDocument ReadObjects(LegacyReferenceOrientedBounds bounds)
        {
            using var stream = new MemoryStream(Gzip(LegacyReferenceOrientedBoundsRecord(25, null, bounds)));
            return Assert.IsType<LegacyReferenceObjectsDocument>(TdbFile.Open(stream, "foreignobjects.tsfodat"));
        }

        static LegacyReferenceZKitDocument ReadGrid(byte[] record)
        {
            using var stream = new MemoryStream(Gzip(record));
            return Assert.IsType<LegacyReferenceZKitDocument>(TdbFile.Open(stream, "zkit.tsfodat"));
        }
    }

    [Fact]
    public void RejectsMalformedGridAxes()
    {
        byte[] valid = LegacyReferenceGridAxisRecord(1, 25, "X", default, new(5000, 100, 0));
        byte[] invalidLabelLength = valid.ToArray();
        Le32(uint.MaxValue).CopyTo(invalidLabelLength, 16);

        Reject(LegacyReferenceRecord(1, valid[8..^1]));
        Reject(LegacyReferenceRecord(1, Concat(valid[8..], [0])));
        Reject(invalidLabelLength);
        Reject(LegacyReferenceGridAxisRecord(1, 25, "X", default, new(double.NaN, 0, 0)));

        static void Reject(byte[] bytes)
        {
            using var file = new MemoryStream(Gzip(bytes));
            Assert.Throws<InvalidDataException>(() => TdbFile.Open(file, "attributes.tsfodat"));
        }
    }

    [Fact]
    public void ReadsCoordinateReferencesInFileOrderAndKeepsSavedMapUnits()
    {
        var stored = new TrimBimCoordinateReference(new(8.125, -2.75, 3.625), new(531.5, -122.25, 15.875),
            0.6, -0.8, 0.009125, "Местная система 🟦", "Description", "Datum", "Vertical datum", "Projection",
            "Zone", "foot", 0.3048);
        var originOnly = new TrimBimCoordinateReference(new(-1.5, 2.375, 4), default, 1, 0, 1,
            null, null, null, null, null, null, null, 1);
        var defaultAxis = stored with { XAxisAbscissa = 0, XAxisOrdinate = 0 };
        using var file = new MemoryStream(Gzip(Concat(LegacyReferenceCoordinateReferenceRecord(8, 29, stored),
            LegacyReferenceCoordinateReferenceRecord(9, 29, originOnly), LegacyReferenceCoordinateReferenceRecord(10, 41, defaultAxis))));
        var document = Assert.IsType<LegacyReferenceAttributesDocument>(TdbFile.Open(file, "attributes.tsfodat"));

        Assert.Collection(document.CoordinateReferences, entry => Assert.Equal(new(29, stored), entry),
            entry => Assert.Equal(new(29, originOnly), entry), entry => Assert.Equal(new(41, defaultAxis), entry));
    }

    [Fact]
    public void RejectsMalformedCoordinateReferences()
    {
        var reference = new TrimBimCoordinateReference(default, default, 1, 0, 1, "Map", null, null, null,
            null, null, "metre", 1);
        byte[] valid = LegacyReferenceCoordinateReferenceRecord(1, 25, reference);
        byte[] invalidNameLength = valid.ToArray();
        Le32(uint.MaxValue).CopyTo(invalidNameLength, 8 + 56);
        Reject(LegacyReferenceRecord(1, valid[8..42]));
        Reject(LegacyReferenceRecord(1, valid[8..^1]));
        Reject(LegacyReferenceRecord(1, Concat(valid[8..], [0])));
        Reject(invalidNameLength);
        Reject(LegacyReferenceCoordinateReferenceRecord(1, 25, reference with { Scale = double.NaN }));
        Reject(LegacyReferenceCoordinateReferenceRecord(1, 25, reference with { MetresPerMapUnit = double.PositiveInfinity }));
        Reject(LegacyReferenceCoordinateReferenceRecord(1, 25, reference with { WorldOrigin = new(0, double.NegativeInfinity, 0) }));

        static void Reject(byte[] bytes)
        {
            using var file = new MemoryStream(Gzip(bytes));
            Assert.Throws<InvalidDataException>(() => TdbFile.Open(file, "attributes.tsfodat"));
        }
    }

    [Fact]
    public void RejectsMalformedCalculatedGeometry()
    {
        byte[] valid = LegacyReferenceCalculatedGeometryRecord(1, 25, 0, 1, 0, 0, 0, 0);
        OpenFails(LegacyReferenceRecord(1, valid[8..^1]), "attribute length");
        OpenFails(LegacyReferenceCalculatedGeometryRecord(1, 25, double.NaN, 1, 0, 0, 0, 0), "geometry measurement");
        OpenFails(LegacyReferenceCalculatedGeometryRecord(1, 25, 0, 1, 0, double.PositiveInfinity, 0, 0), "coordinate");
        OpenFails(LegacyReferenceCalculatedGeometryRecord(1, 25, 0, 1, 0, 0, 0, 2), "solid flag");
        OpenFails(Concat(valid, LegacyReferenceCalculatedGeometryRecord(2, 25, 0, 1, 0, 0, 0, 0)), "Duplicate");

        static void OpenFails(byte[] bytes, string reason)
        {
            using var stream = new MemoryStream(Gzip(bytes));
            Assert.Contains(reason, Assert.Throws<InvalidDataException>(() => TdbFile.Open(stream, "attributes.tsfodat")).Message);
        }
    }

    [Fact]
    public void ReadsPortRelationsInIfcOrderAndKeepsUnresolvedRecords()
    {
        using var objectsFile = new MemoryStream(Gzip(Concat(
            LegacyTypedReferenceObjectRecord(11, "0000000000000000000011", 41),
            LegacyTypedReferenceObjectRecord(12, "0000000000000000000012", 65),
            LegacyTypedReferenceObjectRecord(13, "0000000000000000000013", 65),
            LegacyTypedReferenceObjectRecord(14, "0000000000000000000014", 68),
            LegacyTypedReferenceObjectRecord(15, "0000000000000000000015", 999),
            LegacyTypedReferenceObjectRecord(16, null, 65))));
        using var hierarchyFile = new MemoryStream(Gzip(Concat(
            LegacyReferenceRelationRecord(7, 0, 11, 12),
            LegacyReferenceRelationRecord(2, 0, 12, 13),
            LegacyReferenceRelationRecord(3, 0, 12, 13),
            LegacyReferenceRelationRecord(4, 0, 12, 12),
            LegacyReferenceRelationRecord(5, 0, 14, 12),
            LegacyReferenceRelationRecord(6, 0, 15, 12),
            LegacyReferenceRelationRecord(8, 0, 11, 16),
            LegacyReferenceRelationRecord(9, 0, 99, 12),
            LegacyReferenceRelationRecord(10, 0, 12, 11),
            LegacyReferenceRelationRecord(11, 2, 11, 12))));
        var objects = Assert.IsType<LegacyReferenceObjectsDocument>(TdbFile.Open(objectsFile, "foreignobjects.tsfodat"));
        var hierarchy = Assert.IsType<LegacyReferenceHierarchyDocument>(TdbFile.Open(hierarchyFile, "hierarchy.tsfodat"));

        Assert.Equal(new[]
        {
            new LegacyReferencePortRelation(7, 11, 12, LegacyReferencePortRelationKind.ElementAttachment),
            new LegacyReferencePortRelation(2, 13, 12, LegacyReferencePortRelationKind.PortConnection),
            new LegacyReferencePortRelation(3, 13, 12, LegacyReferencePortRelationKind.PortConnection),
        }, hierarchy.ReadPortRelations(objects));
        Assert.Equal(10, hierarchy.Relations.Count);
        Assert.Equal(new LegacyReferenceRelation(2, 12, 13, 0), hierarchy.Relations[1]);
    }

    [Fact]
    public void RejectsWrongHierarchyRecordLengthsAndRepeatedRecordKeys()
    {
        using var malformed = new MemoryStream(Gzip(LegacyReferenceRecord(1, new byte[11])));
        using var duplicate = new MemoryStream(Gzip(Concat(LegacyReferenceRelationRecord(1, 6, 11, 12),
            LegacyReferenceRelationRecord(1, 2, 11, 13))));
        Assert.Equal(TdbFileKind.Unknown, TdbFile.DetectKind(malformed, "hierarchy.tsfodat"));
        Assert.Contains("relationship size", Assert.Throws<InvalidDataException>(
            () => TdbFile.Open(malformed, "hierarchy.tsfodat")).Message);
        Assert.Contains("Duplicate reference cache relationship ID", Assert.Throws<InvalidDataException>(
            () => TdbFile.Open(duplicate, "hierarchy.tsfodat")).Message);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReadsSavedLabelsAndPrefersTheFullMetadataRegardlessOfOrder(bool reverse)
    {
        byte[] nameOnly = LegacyReferenceNameRecord(2, 25, "Fallback");
        byte[] full = LegacyReferenceLabelRecord(1, 25, "Балка 🟦", "北側", "Beam type");
        using var file = new MemoryStream(Gzip(Concat(reverse ? full : nameOnly, reverse ? nameOnly : full,
            LegacyReferenceNameRecord(3, 8, "Only name"), LegacyReferenceLabelRecord(4, 9, "", "", ""),
            LegacyReferenceRecord(5, Concat(Le32(25), Le32(700))))));
        Assert.Equal(TdbFileKind.Unknown, TdbFile.DetectKind(file, "labels.tsfodat"));
        Assert.Equal(TdbFileKind.LegacyReferenceAttributes, TdbFile.DetectKind(file, "ATTRIBUTES.TSFODAT"));
        var document = Assert.IsType<LegacyReferenceAttributesDocument>(TdbFile.Open(file, "attributes.tsfodat"));
        Assert.Equal(3, document.Labels.Count);
        Assert.Equal(new LegacyReferenceObjectLabel("Балка 🟦", "北側", "Beam type"), document.Labels[25]);
        Assert.Equal(new LegacyReferenceObjectLabel("Only name", null, null), document.Labels[8]);
        Assert.Equal(default, document.Labels[9]);
    }

    [Theory]
    [InlineData(true, false, 5, 15, false, true)]
    [InlineData(false, false, 5, 15, false, false)]
    [InlineData(true, true, 5, 15, false, false)]
    [InlineData(true, false, 4, 15, false, false)]
    [InlineData(true, false, 5, 0, false, false)]
    [InlineData(true, false, 5, 15, true, false)]
    public void RecognizesMechanicalFastenersOnlyFromMatchingOccurrenceAttributes(bool matchingId,
        bool typedObject, int diameterKind, double length, bool repeatedSet, bool recognized)
    {
        const string guid = "0000000000000000000025";
        using var objectFile = new MemoryStream(Gzip(typedObject
            ? LegacyTypedReferenceObjectRecord(25, guid, 5) : LegacyReferenceObjectRecord(25, guid)));
        byte[] diameter = LegacyReferenceNumberProperty("NominalDiameter", (uint)diameterKind, 10);
        byte[] nominalLength = LegacyReferenceNumberProperty("NominalLength", 5, length);
        using var attributeFile = new MemoryStream(Gzip(Concat(
            LegacyReferenceIdentityAttributeRecord(1, 25, matchingId ? guid : "0000000000000000000026"),
            LegacyReferencePropertySetRecord(2, 25, "IfcMechanicalFastener", nominalLength, diameter),
            repeatedSet ? LegacyReferencePropertySetRecord(3, 25, "IfcMechanicalFastener") : [])));
        var objects = Assert.IsType<LegacyReferenceObjectsDocument>(TdbFile.Open(objectFile, "foreignobjects.tsfodat"));
        var attributes = Assert.IsType<LegacyReferenceAttributesDocument>(TdbFile.Open(attributeFile, "attributes.tsfodat"));

        Assert.Equal<uint>(recognized ? [25u] : [], attributes.ReadMechanicalFastenerIds(objects));
    }

    [Fact]
    public void ReadsLegacyScalarPropertyKindsAndPreservesSavedOccurrences()
    {
        using var file = new MemoryStream(Gzip(Concat(
            LegacyReferencePropertySetRecord(8, 25, "Probe",
                LegacyReferenceTextProperty("Identifier", "Часть 🟦"), LegacyReferenceTextProperty("Empty", ""),
                LegacyReferenceProperty("Flag", 2, [1]), LegacyReferenceProperty("Count", 3, Le32(-7), "Signed"),
                LegacyReferenceNumberProperty("Number", 4, 2.5), LegacyReferenceNumberProperty("Length", 5, 1000),
                LegacyReferenceNumberProperty("Volume", 6, 3), LegacyReferenceNumberProperty("Mass", 7, 4),
                LegacyReferenceNumberProperty("Area", 8, 5), LegacyReferenceNumberProperty("Angle", 9, 90)),
            LegacyReferencePropertySetRecord(9, 25, "Probe"))));
        var document = Assert.IsType<LegacyReferenceAttributesDocument>(TdbFile.Open(file, "attributes.tsfodat"));
        Assert.Equal(2, document.PropertySets.Count);
        var set = document.PropertySets[0];
        Assert.Equal(8u, set.Id);
        Assert.Equal(25u, set.ObjectId);
        Assert.Equal("Probe", set.Name);
        Assert.Equal(new[]
        {
            new TrimBimProperty("Identifier", TrimBimPropertyKind.Text, "Часть 🟦"),
            new TrimBimProperty("Empty", TrimBimPropertyKind.Text, ""),
            new TrimBimProperty("Flag", TrimBimPropertyKind.Boolean, true),
            new TrimBimProperty("Count", TrimBimPropertyKind.Integer, -7) { Description = "Signed" },
            new TrimBimProperty("Number", TrimBimPropertyKind.Number, 2.5),
            new TrimBimProperty("Length", TrimBimPropertyKind.Length, 1000d),
            new TrimBimProperty("Volume", TrimBimPropertyKind.Volume, 3d),
            new TrimBimProperty("Mass", TrimBimPropertyKind.Mass, 4d),
            new TrimBimProperty("Area", TrimBimPropertyKind.Area, 5d),
            new TrimBimProperty("Angle", TrimBimPropertyKind.Angle, 90d),
        }, set.Properties);
        Assert.Equal("Probe", document.PropertySets[1].Name);
        Assert.Empty(document.PropertySets[1].Properties);
    }

    [Fact]
    public void RejectsAPropertyCountThatWouldReadBeyondTheRecord()
    {
        byte[] body = Concat(Le32(25), Le32(30), new byte[22], Le32(0), Le32(0), Le32(uint.MaxValue));
        using var file = new MemoryStream(Gzip(Concat(LegacyReferenceRecord(1, body),
            LegacyReferencePropertySetRecord(2, 26, "Other"))));
        Assert.Contains("Reference cache properties", Assert.Throws<InvalidDataException>(
            () => TdbFile.Open(file, "attributes.tsfodat")).Message);
    }

    [Fact]
    public void ReadsMaterialNamesByObjectKeyIndependentlyOfObjectLabels()
    {
        using var file = new MemoryStream(Gzip(Concat(LegacyReferenceObjectMaterialRecord(1, 25, "Сталь 🟦"),
            LegacyReferenceNameRecord(2, 25, "Member"), LegacyReferenceObjectMaterialRecord(3, 26, "Concrete"),
            LegacyReferenceObjectMaterialRecord(4, 27, ""))));
        var document = Assert.IsType<LegacyReferenceAttributesDocument>(TdbFile.Open(file, "attributes.tsfodat"));
        Assert.Equal("Member", Assert.Single(document.Labels).Value.Name);
        Assert.Equal(2, document.MaterialNames.Count);
        Assert.Equal("Сталь 🟦", document.MaterialNames[25]);
        Assert.Equal("Concrete", document.MaterialNames[26]);
    }

    [Fact]
    public void RejectsTruncatedOrDuplicateMaterialNameRecords()
    {
        byte[] material = LegacyReferenceObjectMaterialRecord(1, 25, "Steel");
        using var truncated = new MemoryStream(Gzip(LegacyReferenceRecord(1, material[8..^1])));
        using var duplicate = new MemoryStream(Gzip(Concat(material, LegacyReferenceObjectMaterialRecord(2, 25, "Concrete"))));
        Assert.Contains("object material record length", Assert.Throws<InvalidDataException>(
            () => TdbFile.Open(truncated, "attributes.tsfodat")).Message);
        Assert.Contains("Duplicate reference cache object material", Assert.Throws<InvalidDataException>(
            () => TdbFile.Open(duplicate, "attributes.tsfodat")).Message);
    }

    [Fact]
    public void RejectsAnAttributeLengthThatWouldReadIntoTheNextRecord()
    {
        byte[] shortName = LegacyReferenceRecord(1, Concat(Le32(25), Le32(29), Le32(uint.MaxValue)));
        using var file = new MemoryStream(Gzip(Concat(shortName, LegacyReferenceNameRecord(2, 26, "Safe"))));
        Assert.Contains("Reference cache text runs past the end", Assert.Throws<InvalidDataException>(
            () => TdbFile.Open(file, "attributes.tsfodat")).Message);
    }

    [Fact]
    public void RejectsRepeatedObjectLabelsOfTheSameKind()
    {
        using var file = new MemoryStream(Gzip(Concat(LegacyReferenceNameRecord(1, 25, "One"),
            LegacyReferenceNameRecord(2, 25, "Two"))));
        Assert.Contains("Duplicate reference cache object label attribute", Assert.Throws<InvalidDataException>(
            () => TdbFile.Open(file, "attributes.tsfodat")).Message);
    }

    [Fact]
    public void ReadsMeshContoursImagesAndOptionalVertexFields()
    {
        byte[] image = [0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a];
        using var definitions = new MemoryStream(Gzip(Concat(
            LegacyReferenceMeshRecord(18, type: 4), LegacyReferenceMeshRecord(90, type: 5),
            LegacyReferenceRecord(8, Concat(Le32(99), Le32(0))))));
        using var textures = new MemoryStream(Gzip(LegacyReferenceImageRecord(11, image)));
        using var materials = new MemoryStream(Gzip(LegacyReferenceMaterialRecord(4, [1, 2, 3, 4], texture: 11)));

        Assert.Equal(TdbFileKind.LegacyReferenceDefinitions, TdbFile.DetectKind(definitions, "definitions.tsfodat"));
        Assert.Equal(TdbFileKind.LegacyReferenceTextures, TdbFile.DetectKind(textures, "textures.tsfodat"));
        var meshes = Assert.IsType<LegacyReferenceDefinitionsDocument>(TdbFile.Open(definitions, "definitions.tsfodat"));
        Assert.Equal(1, meshes.UnsupportedDefinitionCount);
        var textured = meshes.Meshes[0];
        Assert.Equal(18u, textured.Id);
        Assert.Equal(new ModelVector3D(4, 1, 0), textured.Vertices[7]);
        Assert.Equal(new[] { 0, 1, 2, 3 }, textured.Polygons[0].VertexIndices);
        Assert.Null(textured.Polygons[0].OuterContourIndex);
        Assert.Equal(new[] { 4, 5, 6, 7 }, textured.Polygons[1].VertexIndices);
        Assert.Equal(0, textured.Polygons[1].OuterContourIndex);
        Assert.Equal(new TrimBimTextureCoordinate(.4f, .125f), textured.TextureCoordinates![7]);
        Assert.Equal(new ModelVector3D(0, 0, -1), meshes.Meshes[1].Normals![7]);
        var material = Assert.Single(Assert.IsType<LegacyReferenceMaterialsDocument>(TdbFile.Open(materials, "materials.tsfodat")).Materials);
        var texture = Assert.Single(Assert.IsType<LegacyReferenceTexturesDocument>(TdbFile.Open(textures, "textures.tsfodat")).Textures);
        Assert.Equal(texture.Id, material.TextureId);
        Assert.Equal(image, texture.ImageBytes.ToArray());
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0.0028575)]
    public void RetainsSavedDoublePrecisionCurvesAndTheEnvelope(double? envelope)
    {
        using var file = new MemoryStream(Gzip(LegacyReferenceCurvesRecord(25, envelope)));
        var definitions = Assert.IsType<LegacyReferenceDefinitionsDocument>(TdbFile.Open(file, "definitions.tsfodat"));
        var set = Assert.Single(definitions.CurveSets);
        Assert.Equal(25u, set.Id);
        Assert.Equal(envelope, set.EnvelopeRadius);
        Assert.Equal(new ModelVector3D(1.234567890123, 0, 0), set.Segments[0].End);
        Assert.Equal(set.Segments[1].Start, set.Segments[1].End);
        var arc = Assert.Single(set.Arcs);
        Assert.Equal(2.34567890123, arc.Radius);
        Assert.Equal(-Math.PI / 2, arc.SweepRadians);
        Assert.Equal(new ModelVector3D(0, 0, 1), arc.Normal);
        Assert.Equal(0, definitions.UnsupportedDefinitionCount);
    }

    [Fact]
    public void RejectsAnInvalidLegacyArcLength()
    {
        using var file = new MemoryStream(Gzip(LegacyReferenceCurvesRecord(25, arcSize: 80)));
        var error = Assert.Throws<InvalidDataException>(() => TdbFile.Open(file, "definitions.tsfodat"));
        Assert.Contains("Invalid reference circular arc length", error.Message);
    }

    [Theory]
    [InlineData(1, 7, "outer contour index")]
    [InlineData(0, 8, "vertex index")]
    public void RejectsBadMeshContourReferences(int parent, int vertex, string errorText)
    {
        using var input = new MemoryStream(Gzip(LegacyReferenceMeshRecord(1, parent: parent, lastVertex: vertex)));
        Assert.Contains(errorText, Assert.Throws<InvalidDataException>(() => TdbFile.Open(input, "definitions.tsfodat")).Message);
    }

    [Fact]
    public void AcceptsAnEmptyNamedCacheTableAndRequiresTheExactBasename()
    {
        using var file = new MemoryStream(Gzip([]));
        Assert.Equal(TdbFileKind.Unknown, TdbFile.DetectKind(file, "defs.tsfodat"));
        Assert.Equal(TdbFileKind.LegacyReferenceLayers, TdbFile.DetectKind(file, "layers.tsfodat"));
        Assert.Empty(Assert.IsType<LegacyReferenceLayersDocument>(TdbFile.Open(file, "layers.tsfodat")).Layers);
    }

    [Fact]
    public void DoesNotStealExistingGzipSignatures()
    {
        using var file = new MemoryStream(Gzip(Ascii("!Guid mapping for ")));
        Assert.Equal(TdbFileKind.GuidMapper, TdbFile.DetectKind(file, "layers.tsfodat"));
    }

    [Fact]
    public void RejectsBadLayerLengthsAndDuplicateLayerIds()
    {
        using var malformed = new MemoryStream(Gzip(Record(1, Concat(Le32(int.MaxValue), Le32(1)))));
        using var duplicate = new MemoryStream(Gzip(Concat(Layer(1, "Upper", 1), Layer(1, "Lower", 1))));
        Assert.Equal(TdbFileKind.Unknown, TdbFile.DetectKind(malformed, "layers.tsfodat"));
        Assert.Contains("layer name length", Assert.Throws<InvalidDataException>(() => TdbFile.Open(malformed, "layers.tsfodat")).Message);
        Assert.Contains("Duplicate", Assert.Throws<InvalidDataException>(() => TdbFile.Open(duplicate, "layers.tsfodat")).Message);
    }

    [Fact]
    public void RejectsCutInstancesAndNonFiniteAxes()
    {
        byte[] invalid = Instance(8);
        BinaryPrimitives.WriteDoubleLittleEndian(invalid.AsSpan(8 + 36), double.NaN);
        using var malformed = new MemoryStream(Gzip(invalid));
        using var cut = new MemoryStream(Gzip(Instance(8)[..^1]));
        Assert.Equal(TdbFileKind.Unknown, TdbFile.DetectKind(cut, "instances.tsfodat"));
        var error = Assert.Throws<InvalidDataException>(() => TdbFile.Open(malformed, "instances.tsfodat"));
        Assert.Equal(44L, error.Data["Offset"]);
        Assert.Contains("record runs past the end", Assert.Throws<InvalidDataException>(() => TdbFile.Open(cut, "instances.tsfodat")).Message);
    }

    private static byte[] Layer(uint id, string name, uint state)
        => Record(id, Concat(Le32(name.Length), Encoding.Unicode.GetBytes(name), Le32(state)));

    private static byte[] Instance(uint layerId)
    {
        var body = new byte[120];
        Concat(Le32(5), Le32(layerId), Le32(25)).CopyTo(body, 0);
        double[] xyzAndAxes = [1.25, -7.5, 13, 0, 1, 0, -1, 0, 0, 0, 0, 1];
        for (int i = 0; i < xyzAndAxes.Length; i++)
            BinaryPrimitives.WriteDoubleLittleEndian(body.AsSpan(12 + i * 8), xyzAndAxes[i]);
        return Record(0, body);
    }

    private static byte[] Record(uint id, byte[] body)
        => Concat(Le32(id), Le32(body.Length), body);
}
