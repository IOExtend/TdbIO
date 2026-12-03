using System.Text;
using TdbIO.Internal;
using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public class Db1OwnerRecordTests
{
    [Fact]
    public void ReadsBothLayoutsAndSkipsDeletedAndUnsupportedRows()
    {
        Guid guid = new("11223344-5566-4788-99aa-bbccddeeff00");
        byte[] longOwner = Owner(180, 20, Ascii("FIRST"), [0xc9, .. Ascii("VALUE")], guid);
        byte[] shortOwner = Owner(164, 21, [], Enumerable.Repeat((byte)'Z', 80).ToArray());
        var doc = Open(Encoding.Latin1,
            Db1Section(62, 180, [1, 1, 0, 0, 0], (12, Owner(180, 19, [], []), 50, 53), (4, longOwner, 55, 55)),
            Db1Section(62, 164, [1, 1, 0, 0], (4, shortOwner, 56, 56)),
            Db1Section(62, 8, [1, 1], (4, new byte[8], 57, 57)));

        var owners = doc.ReadOwnerRecords();

        Assert.Equal([20, 21], owners.Select(owner => owner.Id));
        Assert.Equal("FIRST", owners[0].Text4);
        Assert.Equal("ÉVALUE", owners[0].Text84);
        Assert.Equal(guid, owners[0].Guid);
        Assert.Equal(55L, owners[0].Row.CreationTimeId);
        Assert.Equal(longOwner, owners[0].Row.Body.ToArray());
        Assert.Equal("Owner #20", owners[0].ToString());
        Assert.Empty(owners[1].Text4);
        Assert.Equal(new string('Z', 80), owners[1].Text84);
        Assert.Null(owners[1].Guid);
    }

    [Fact]
    public void ReportsTheFileOffsetOfInvalidOwnerText()
    {
        var doc = Open(new UTF8Encoding(false, true),
            Db1Section(62, 164, [1, 1, 0, 0], (4, Owner(164, 21, [], [0xff]), 56, 56)));
        var row = Assert.Single(doc.ReadTables().Single(section => section.Key == 62).Rows);

        var error = Assert.Throws<InvalidDataException>(() => doc.ReadOwnerRecords());

        Assert.Equal(row.Offset + 1 + 84, error.Data[FormatError.OffsetKey]);
    }

    [Fact]
    public void ReturnsNoOwnersWhenThereIsNoOwnerTable() => Assert.Empty(Open(Encoding.Latin1).ReadOwnerRecords());

    private static Db1Document Open(Encoding encoding, params byte[][] sections) =>
        Db1Document.Create(Db1TablesPayload([Db1Section(null, 4, [1]), .. sections]), encoding);

    private static byte[] Owner(int size, int id, byte[] text4, byte[] text84, Guid? guid = null)
    {
        var body = new byte[size];
        Le32(id).CopyTo(body, 0);
        text4.CopyTo(body, 4);
        text84.CopyTo(body, 84);
        if (guid.HasValue)
            guid.Value.ToByteArray(bigEndian: true).CopyTo(body, 164);
        return body;
    }
}
