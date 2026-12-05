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
