using System.Buffers.Binary;
using System.Text;
using TdbIO.Internal;
using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public sealed class Db1ReferenceModelTests
{
    private static readonly Guid ObjectGuid = new("3b1eca4b-8920-4786-ba01-529775c4a96d");
    private static readonly Guid BasePointGuid = new("747bbf07-23e0-40b3-aa1d-00d06df7ebd0");

    [Fact]
    public void ReadsTheSourceAndResolvesIdentityAndPlacement()
    {
        const string source = @"C:\examples\référence.ifc";
        var doc = Open(
            Db1Section(55, 361, [1],
                (12, Reference(10, @"C:\old.ifc"), 1, 4),
                (4, Reference(11, source, BasePointGuid.ToString("D")), 5, 8)),
            Db1Section(55, 100, [1], (4, new byte[100], 5, 8)),
            Db1Section(1, 72, [1], (4, Object(11, 48), 5, 8)),
            Db1Section(3, 40, [1], (4, Coordinates(11, 21), 5, 8)),
            Db1Section(47, 52, [1], (4, Axes(21), 5, 8)));

        var reference = Assert.Single(doc.ReadReferenceModels());
        Assert.Equal(11, reference.Id);
        Assert.Equal(ObjectGuid, reference.ObjectGuid);
        Assert.Equal(source, reference.SourcePath);
        Assert.Equal(1.25, reference.Scale);
        Assert.Equal(BasePointGuid, reference.BasePointGuid);
        Assert.Equal(new ModelVector3D(1500, -2400, 325), reference.ModelLocation);
        Assert.Equal(new CoordsysAxesRow(21, new(0, 1, 0), new(-1, 0, 0)), reference.Axes);
        Assert.Equal(8L, reference.Row.DeletionTimeId);
        Assert.Equal(reference, Assert.Single(doc.ReadModel().ReferenceModels));
    }

    [Fact]
    public void PreservesReferencesWithUnexpectedOrAmbiguousPlacementRows()
    {
        var doc = Open(
            Db1Section(55, 361, [1],
                (4, Reference(11, "site.ifc"), 5, 8), (4, Reference(12, "building.ifc"), 5, 8)),
            Db1Section(1, 72, [1], (4, Object(11, 2), 5, 8), (4, Object(12, 48), 5, 8)),
            Db1Section(3, 40, [1], (4, Coordinates(11, 21), 5, 8),
                (4, Coordinates(12, 21), 5, 8), (4, Coordinates(12, 22), 5, 8)));

        var references = doc.ReadReferenceModels();
        Assert.Equal(["site.ifc", "building.ifc"], references.Select(item => item.SourcePath));
        Assert.Null(references[0].ObjectGuid);
        Assert.Equal(ObjectGuid, references[1].ObjectGuid);
        Assert.All(references, item =>
        {
            Assert.Null(item.BasePointGuid);
            Assert.Null(item.ModelLocation);
            Assert.Null(item.Axes);
        });
    }

    [Fact]
    public void ReportsTheFileOffsetOfAnInvalidReferenceBasePointGuid()
    {
        var doc = Open(Db1Section(55, 361, [1], (4, Reference(11, "site.ifc", "invalid"), 5, 8)));
        var row = Assert.Single(doc.ReadTables().Single(section => section.Key == 55).Rows);

        var error = Assert.Throws<InvalidDataException>(() => doc.ReadReferenceModels());

        Assert.Equal(row.Offset + 323, error.Data[FormatError.OffsetKey]);
    }

    private static Db1Document Open(params byte[][] sections) =>
        Db1Document.Create(Db1TablesPayload([Db1Section(null, 4, [1]), .. sections]), Encoding.Latin1);

    private static byte[] Reference(int id, string path, string basePoint = "")
    {
        var body = new byte[361];
        Le32(id).CopyTo(body, 0);
        BinaryPrimitives.WriteDoubleLittleEndian(body.AsSpan(8), 1.25);
        Encoding.Latin1.GetBytes(path).CopyTo(body, 20);
        Ascii(basePoint).CopyTo(body, 322);
        return body;
    }

    private static byte[] Object(int id, int type)
    {
        var body = new byte[72];
        Le32(id).CopyTo(body, 0);
        ObjectGuid.ToByteArray(bigEndian: true).CopyTo(body, 12);
        Le32(type).CopyTo(body, 28);
        return body;
    }

    private static byte[] Coordinates(int id, int axesId)
    {
        var body = new byte[40];
        Le32(id).CopyTo(body, 0);
        Le32(axesId).CopyTo(body, 4);
        BinaryPrimitives.WriteDoubleLittleEndian(body.AsSpan(8), 1500);
        BinaryPrimitives.WriteDoubleLittleEndian(body.AsSpan(16), -2400);
        BinaryPrimitives.WriteDoubleLittleEndian(body.AsSpan(24), 325);
        return body;
    }

    private static byte[] Axes(int id)
    {
        var body = new byte[52];
        BinaryPrimitives.WriteDoubleLittleEndian(body.AsSpan(8), 1);
        BinaryPrimitives.WriteDoubleLittleEndian(body.AsSpan(24), -1);
        Le32(id).CopyTo(body, 48);
        return body;
    }
}
