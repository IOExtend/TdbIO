using System.Text;
using TdbIO.Internal;
using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public class BoltAttrRowTests
{
    [Fact]
    public void ResolvesTheUniqueActiveBoltAttributes()
    {
        var doc = Open(Encoding.Latin1, (4, Record()), (12, Record()));
        var section = doc.ReadTables().Single(table => table.Key == 108);
        var expected = new BoltAttrRow(45, 6, "PIN", "", "CAT-É", 17.5f)
        {
            HoleTolerance = 2.25f,
            Field264 = 87.5f,
            PenetrationCenter = -3.25f,
            Field276 = -12345,
            Field280 = 42,
            Field284 = 3.5f,
            PenetrationSpan = 21
        };

        Assert.Equal(expected, section.AsBoltAttrs()[0]);
        Assert.Equal(19.75, section.AsBoltAttrs()[0].RoundHoleDiameter);
        Assert.Equal(expected, Assert.Single(doc.ReadModel().Bolts).StoredAttributes);
    }

    [Fact]
    public void LinksSpecialHoleSettingsInSavedOrderAndKeepsUnresolvedSlots()
    {
        byte[] attributes = Record();
        Le32(unchecked((int)0x80000015)).CopyTo(attributes, 12);
        Le32(10).CopyTo(attributes, 296);
        Le32(20).CopyTo(attributes, 300);
        Le32(30).CopyTo(attributes, 304);
        Le32(10).CopyTo(attributes, 312);
        var data = Db1TablesPayload(Db1Section(null, 4, [1]),
            Db1Section(107, 24, [1], (4, Concat(Le32(20), Le32(45), new byte[16]), 1, 1)),
            Db1Section(108, 316, [1], (4, attributes, 1, 1)),
            Db1Section(152, 28, [1], (12, Hole(10, 99, 99), 1, 1), (4, Hole(10, 0, 4.7625f), 1, 1),
                (12, Hole(20, 9, 8), 1, 1), (4, Hole(30, 6, 0), 1, 1), (4, Hole(30, 7, 0), 1, 1)));
        var bolt = Assert.Single(Db1Document.Create(data).ReadModel().Bolts);
        var linked = new BoltHoleSettingsRow(10, 0, 0, 4.7625f, -1, 2, 3);

        Assert.Equal(21u, bolt.StoredAttributes?.SpecialHoleSelection);
        Assert.Equal(new ModelBoltHoleSetting[]
        {
            new(true, 10, linked),
            new(false, 20, null),
            new(true, 30, null),
            new(false, 0, null),
            new(true, 10, linked),
        }, bolt.HoleSettings);

        static byte[] Hole(int id, float x, float y) => Concat(Le32(id), Le32(0),
            Le32(BitConverter.SingleToInt32Bits(x)), Le32(BitConverter.SingleToInt32Bits(y)),
            Le32(-1), Le32(2), Le32(3));
    }

    [Fact]
    public void LeavesDuplicateAndDeletedOnlyRecordsUnresolved()
    {
        Assert.Null(Assert.Single(Open(Encoding.Latin1, (4, Record()), (4, Record())).ReadModel().Bolts).StoredAttributes);
        Assert.Null(Assert.Single(Open(Encoding.Latin1, (12, Record())).ReadModel().Bolts).StoredAttributes);
    }

    [Fact]
    public void ReportsInvalidTextAtItsPayloadOffset()
    {
        var doc = Open(new UTF8Encoding(false, true), (4, Record()));
        var row = Assert.Single(doc.ReadTables().Single(section => section.Key == 108).Rows);

        var error = Assert.Throws<InvalidDataException>(() => doc.ReadModel());

        Assert.Equal(row.Offset + 1 + 160, error.Data[FormatError.OffsetKey]);
    }

    private static Db1Document Open(Encoding encoding, params (byte Marker, byte[] Body)[] rows) =>
        Db1Document.Create(Db1TablesPayload(Db1Section(null, 4, [1]),
            Db1Section(107, 24, [1], (4, Concat(Le32(20), Le32(45), new byte[16]), 1, 1)),
            Db1Section(108, 316, [1], rows.Select(row => (row.Marker, row.Body, 1, 2)).ToArray())), encoding);

    private static byte[] Record()
    {
        var row = new byte[316];
        Le32(45).CopyTo(row, 0);
        Le32(6).CopyTo(row, 20);
        Ascii("PIN").CopyTo(row, 50);
        byte[] standard = [.. Ascii("CAT-"), 0xc9];
        standard.CopyTo(row, 156);
        Le32(BitConverter.SingleToInt32Bits(17.5f)).CopyTo(row, 252);
        Le32(BitConverter.SingleToInt32Bits(2.25f)).CopyTo(row, 256);
        Le32(BitConverter.SingleToInt32Bits(87.5f)).CopyTo(row, 264);
        Le32(BitConverter.SingleToInt32Bits(-3.25f)).CopyTo(row, 268);
        Le32(-12345).CopyTo(row, 276);
        Le32(BitConverter.SingleToInt32Bits(42)).CopyTo(row, 280);
        Le32(BitConverter.SingleToInt32Bits(3.5f)).CopyTo(row, 284);
        Le32(BitConverter.SingleToInt32Bits(21)).CopyTo(row, 288);
        return row;
    }
}
