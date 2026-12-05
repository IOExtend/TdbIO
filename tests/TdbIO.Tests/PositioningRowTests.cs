using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public class PositioningRowTests
{
    [Fact]
    public void ResolvesTheSharedStoredRecordForAPartAndABolt()
    {
        var expected = new PositioningRow(34, 1.25f, -2.5f, 3.75f, -4, 5, -6, 2, -7, -9, 10, 1, -11);
        var doc = Open((4, Record()), (12, Concat(Le32(34), new byte[48])));
        var section = doc.ReadTables().Single(table => table.Key == PositioningRow.TableKey);
        var model = doc.ReadModel();

        Assert.Equal(expected, section.AsPositionings()[0]);
        Assert.Equal(expected, Assert.Single(model.Parts).StoredPositioning);
        Assert.Equal(expected, Assert.Single(model.Bolts).StoredPositioning);
    }

    [Fact]
    public void LeavesMissingAndAmbiguousRecordsUnresolved()
    {
        var missing = Open((12, Record())).ReadModel();
        var ambiguous = Open((4, Record()), (4, Record())).ReadModel();

        Assert.Null(Assert.Single(missing.Parts).StoredPositioning);
        Assert.Null(Assert.Single(missing.Bolts).StoredPositioning);
        Assert.Null(Assert.Single(ambiguous.Parts).StoredPositioning);
        Assert.Null(Assert.Single(ambiguous.Bolts).StoredPositioning);
    }

    [Theory]
    [InlineData(4, 0, true)]
    [InlineData(4, int.MinValue, false)]
    [InlineData(32, int.MinValue, false)]
    [InlineData(36, 1, false)]
    [InlineData(44, 2, false)]
    [InlineData(48, int.MinValue, false)]
    public void RecognizesOnlyAnAllZeroPositioningBodyAsDefault(int offset, int bits, bool isDefault)
    {
        byte[] body = Concat(Le32(34), new byte[48]);
        Le32(bits).CopyTo(body, offset);
        var part = Assert.Single(Open((4, body)).ReadModel().Parts);

        Assert.NotNull(part.StoredPositioning);
        Assert.Equal(isDefault, part.HasDefaultPositioning);
    }

    private static Db1Document Open(params (byte Marker, byte[] Body)[] rows)
    {
        byte[] part = Concat(Le32(10), Le32(0), Le32(34), new byte[52]);
        byte[] bolt = Concat(Le32(20), Le32(0), Le32(34), new byte[12]);
        return Db1Document.Create(Db1TablesPayload(Db1Section(null, 4, [1]),
            Db1Section(10, 64, [1], (4, part, 1, 1)), Db1Section(107, 24, [1], (4, bolt, 1, 1)),
            Db1Section(119, 52, [1], rows.Select(row => (row.Marker, row.Body, 1, 2)).ToArray())));
    }

    private static byte[] Record() =>
        Concat(Le32(34), Single(1.25f), Single(-2.5f), Single(3.75f), Single(-4), Single(5), Single(-6),
            Le32(2), Single(-7), Le32(-9), Single(10), Le32(1), Single(-11));

    private static byte[] Single(float value) => Le32(BitConverter.SingleToInt32Bits(value));
}
