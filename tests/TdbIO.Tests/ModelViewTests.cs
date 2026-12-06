using System.Buffers.Binary;
using System.Text;
using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public class ModelViewTests
{
    [Theory]
    [InlineData(1376, 0x61, ModelViewProjection.Orthographic, 0, ModelViewDisplayOrientation.ViewPlane)]
    [InlineData(1416, 0x22, ModelViewProjection.Perspective, 1, ModelViewDisplayOrientation.ThreeDimensional)]
    [InlineData(1416, 0x63, ModelViewProjection.Unknown, 2, ModelViewDisplayOrientation.ViewPlane)]
    [InlineData(1416, 0x22, ModelViewProjection.Perspective, -1, ModelViewDisplayOrientation.Unknown)]
    public void ReadsActiveSavedModelViews(int size, uint flags, ModelViewProjection expectedProjection,
        int orientation, ModelViewDisplayOrientation expectedOrientation)
    {
        byte[] named = ViewRow(size, 85, "Étage\0stale");
        BinaryPrimitives.WriteInt32LittleEndian(named.AsSpan(20), orientation);
        BinaryPrimitives.WriteUInt32LittleEndian(named.AsSpan(808), flags);
        string representation = new string('R', 256);
        Encoding.Latin1.GetBytes(representation).CopyTo(named, 852);
        Encoding.Latin1.GetBytes("Étage béton").CopyTo(named, 1109);
        byte[] unnamed = ViewRow(size, 86, "");
        byte[] removed = ViewRow(size, 87, "Removed");
        var document = Db1Document.Create(Db1TablesPayload(
            Db1Section(null, 4, [1]), Db1Section(ModelViewRow.TableKey, size, [1], (0x04, named, 1, 3), (0x0C, removed, 2, 4),
                (0x04, unnamed, 5, 5))), Encoding.Latin1);

        var views = document.ReadModelViews();
        Assert.Equal([85, 86], views.Select(view => view.Id));
        Assert.Equal("Étage", views[0].Name);
        Assert.Empty(views[1].Name);
        Assert.Equal(expectedProjection, views[0].Projection);
        Assert.Equal(expectedOrientation, views[0].DisplayOrientation);
        Assert.Equal(representation, views[0].RepresentationName);
        Assert.Equal("Étage béton", views[0].FilterName);
        Assert.Empty(views[1].FilterName);
        Assert.Empty(views[1].RepresentationName);
        Assert.Equal(8122.625, views[0].DepthUp);
        Assert.Equal(651.125, views[0].DepthDown);
        Assert.Equal(new ModelVector3D(.36, .48, .8), views[0].ViewAxisX);
        Assert.Equal(new ModelVector3D(-.8, .6, 0), views[0].ViewAxisY);
        Assert.Equal(new ModelVector3D(-.48, -.64, .6), views[0].ViewAxisZ);
        Assert.Equal(new ModelVector3D(.6, .8, 0), views[0].DisplayAxisX);
        Assert.Equal(new ModelVector3D(-.48, .36, .8), views[0].DisplayAxisY);
        Assert.Equal(new ModelVector3D(.64, -.48, .6), views[0].DisplayAxisZ);
        Assert.Equal(new ModelVector3D(1730.25, -854.5, 62.25), views[0].DisplayOrigin);
        Assert.Equal(new ModelVector3D(225.5, -140.75, 1800), views[0].ViewOrigin);
        Assert.Equal(new ModelVector3D(-1000.25, -2200.75, -4420.25), views[0].WorkAreaMin);
        Assert.Equal(new ModelVector3D(9036.75, 1721.5, 256.875), views[0].WorkAreaMax);
    }

    [Theory]
    [InlineData(1376)]
    [InlineData(1416)]
    public void ReadsModelAndComponentVisibilitySeparately(int size)
    {
        byte[] body = ViewRow(size, 85, "Plan");
        // Model points, parts, grids, reference objects, reinforcement, surface treatments and building.
        // Byte 601 bit 7 and byte 604 bit 7 have no decoded visibility meaning.
        new byte[] { 0x03, 0xc0, 0x88, 0x40, 0x83 }.CopyTo(body, 600);
        // Component bolts, fittings, bolt holes and construction planes.
        new byte[] { 0x00, 0x24, 0x04, 0x02 }.CopyTo(body, 608);
        byte[] hidden = ViewRow(size, 86, "Hidden");
        var document = Db1Document.Create(Db1TablesPayload(
            Db1Section(null, 4, [1]), Db1Section(ModelViewRow.TableKey, size, [1], (0x04, body, 1, 1),
                (0x04, hidden, 2, 2))));

        var views = document.ReadModelViews();
        var expected = new ModelViewVisibility(
            ModelViewObjectTypes.Points | ModelViewObjectTypes.Parts | ModelViewObjectTypes.Grids |
            ModelViewObjectTypes.ReferenceObjects | ModelViewObjectTypes.Reinforcement |
            ModelViewObjectTypes.SurfaceTreatments | ModelViewObjectTypes.Building,
            ModelViewObjectTypes.Bolts | ModelViewObjectTypes.Fittings | ModelViewObjectTypes.BoltHoles |
            ModelViewObjectTypes.ConstructionPlanes);
        Assert.Equal(expected, views[0].Visibility);
        Assert.Equal(default(ModelViewVisibility), views[1].Visibility);
    }

    [Fact]
    public void AppliesTypeSwitchesUsingTheResolvedComponentOwner()
    {
        var document = Db1Document.Create(Db1Payload([]));
        var connection = new ModelConnection(new ObjectRow(Id: 1, ParentId: 1, AssemblyId: 0,
            Guid: Guid.Empty, Type: 3, Subtype: 0, ExternalType: Guid.Empty, Mask1: 0, Mask2: 0, ObjFlag: 0,
            OwnerId: 0, PrivilegeId: 0), 1, 101, null, null);
        var group = new ModelObject(2, Guid.Empty, 4, 0, 1, 1, null);
        var owned = new ModelObject(3, Guid.Empty, 11, 0, 1, 2, null);
        var ordinary = new ModelObject(4, Guid.Empty, 11, 0, 1, null, null);
        var model = new TeklaModel(document, Guid.Empty, [], [], [], [], [connection, group, owned, ordinary]);
        const ModelViewObjectTypes bolts = ModelViewObjectTypes.Bolts;
        const ModelViewObjectTypes holes = ModelViewObjectTypes.BoltHoles;
        const ModelViewObjectTypes grids = ModelViewObjectTypes.Grids;
        var visibility = new ModelViewVisibility(bolts | grids, holes);

        Assert.True(visibility.IsVisible(bolts | holes | grids, model, ordinary.Id));
        Assert.True(visibility.IsVisible(holes | grids, model, owned.Id));
        Assert.False(visibility.IsVisible(bolts | holes, model, owned.Id));
        Assert.False(visibility.IsVisible(ModelViewObjectTypes.Parts, model, ordinary.Id));
        Assert.True(visibility.IsVisible(ModelViewObjectTypes.None, model, owned.Id));
        Assert.False(new ModelViewVisibility(default, grids).IsVisible(grids, model, owned.Id));
        Assert.Throws<ArgumentNullException>(() => visibility.IsVisible(bolts, null!, owned.Id));
    }

    [Fact]
    public void ComputesInclinedDepthFromTheViewPlaneInModelMillimetres()
    {
        var view = new ModelViewRow(1, "Inclined", 500, 125, new(.36, .48, .8), new(-.8, .6, 0),
            new(0, 1, 0), new(0, 0, 1), new(-1000, -2000, -3000), new(1000, 2000, 3000))
        {
            ViewOrigin = new(100, 200, 300),
            DisplayOrientation = ModelViewDisplayOrientation.ThreeDimensional,
        };

        var depth = Assert.IsType<ModelViewDepthRange>(view.GetDepthRange());
        Assert.Equal(-.48, depth.Normal.X, 12);
        Assert.Equal(-.64, depth.Normal.Y, 12);
        Assert.Equal(.60, depth.Normal.Z, 12);
        Assert.Equal(-121, depth.MinOffset, 10);
        Assert.Equal(504, depth.MaxOffset, 10);
        Assert.Equal((view.WorkAreaMin, view.WorkAreaMax), view.GetAxisAlignedWorkArea());
        Assert.Equal((view.DisplayAxisX, view.DisplayAxisY), view.GetActiveDisplayAxes());
        Assert.Equal((view.ViewAxisX, view.ViewAxisY),
            (view with { DisplayOrientation = ModelViewDisplayOrientation.ViewPlane }).GetActiveDisplayAxes());
    }

    [Theory]
    [InlineData(1, 175, 800)]
    [InlineData(-1, -200, 425)]
    public void ClipsAlongTheSignedViewNormal(double direction, double minY, double maxY)
    {
        var view = new ModelViewRow(1, "Elevation", 500, 125, new(0, 0, direction), new(1, 0, 0),
            new(0, 1, 0), new(0, 0, 1), new(-1000, -200, -3000), new(1000, 2000, 3000))
        {
            ViewOrigin = new(100, 300, 420),
        };

        var bounds = view.GetAxisAlignedWorkArea();
        Assert.Equal(new ModelVector3D(-1000, minY, -3000), bounds.Min);
        Assert.Equal(new ModelVector3D(1000, maxY, 3000), bounds.Max);
        var disjoint = (view with { ViewOrigin = new(0, 5000, 0) }).GetAxisAlignedWorkArea();
        Assert.True(disjoint.Min.Y > disjoint.Max.Y);
        foreach (var invalid in new[] { view with { DepthDown = -1 }, view with { DepthUp = double.NaN },
            view with { ViewOrigin = null }, view with { ViewAxisY = view.ViewAxisX } })
        {
            Assert.Null(invalid.GetDepthRange());
            Assert.Equal((invalid.WorkAreaMin, invalid.WorkAreaMax), invalid.GetAxisAlignedWorkArea());
        }
    }

    [Theory]
    [InlineData(112)]
    [InlineData(320)]
    [InlineData(344)]
    [InlineData(568)]
    public void InvalidCoordinateReportsItsFileOffset(int coordinateOffset)
    {
        byte[] body = ViewRow(1416, 85, "Plan");
        BinaryPrimitives.WriteDoubleLittleEndian(body.AsSpan(coordinateOffset), double.NaN);
        var document = Db1Document.Create(Db1TablesPayload(
            Db1Section(null, 4, [1]), Db1Section(ModelViewRow.TableKey, 1416, [1], (0x04, body, 1, 1))));
        var row = Assert.Single(Assert.Single(document.ReadTables(), section => section.Key == ModelViewRow.TableKey).Rows);

        var error = Assert.Throws<InvalidDataException>(() => document.ReadModelViews());

        Assert.Equal(row.Offset + 1 + coordinateOffset, error.Offset);
    }

    [Fact]
    public void RejectsUnexpectedActiveViewLayout()
    {
        var document = Db1Document.Create(Db1TablesPayload(
            Db1Section(null, 4, [1]), Db1Section(ModelViewRow.TableKey, 32, [1], (0x04, new byte[32], 1, 1))));

        Assert.Contains("unsupported size", Assert.Throws<InvalidDataException>(() => document.ReadModelViews()).Message);
    }

    internal static byte[] ViewRow(int size, int id, string name)
    {
        var body = new byte[size];
        BinaryPrimitives.WriteInt32LittleEndian(body, 251);
        BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(4), id);
        Encoding.Latin1.GetBytes(name).CopyTo(body, 640);
        BinaryPrimitives.WriteDoubleLittleEndian(body.AsSpan(32), 8122.625);
        BinaryPrimitives.WriteDoubleLittleEndian(body.AsSpan(40), 651.125);
        WriteVector(64, .36, .48, .8);
        WriteVector(88, -.8, .6, 0);
        WriteVector(112, -.48, -.64, .6);
        WriteVector(136, 225.5, -140.75, 1800);
        WriteVector(264, .6, .8, 0);
        WriteVector(288, -.48, .36, .8);
        WriteVector(312, .64, -.48, .6);
        WriteVector(336, 1730.25, -854.5, 62.25);
        WriteVector(552, -1000.25, -2200.75, -4420.25);
        WriteVector(576, 9036.75, 1721.5, 256.875);
        return body;

        void WriteVector(int offset, double x, double y, double z)
        {
            BinaryPrimitives.WriteDoubleLittleEndian(body.AsSpan(offset), x);
            BinaryPrimitives.WriteDoubleLittleEndian(body.AsSpan(offset + 8), y);
            BinaryPrimitives.WriteDoubleLittleEndian(body.AsSpan(offset + 16), z);
        }
    }
}
