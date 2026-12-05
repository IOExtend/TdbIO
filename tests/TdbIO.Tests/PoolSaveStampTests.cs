using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public sealed class PoolSaveStampTests
{
    [Fact]
    public void ReadsOnlyActiveHeadsAndReversesTheWholeStoredStamp()
    {
        byte[][] stamp = PoolChain(40, HiddenSaveText("29.02.2004;12:34:56;Synthetic host;Synthetic operator"));
        byte[][] older = PoolChain(20, HiddenSaveText("01.01.2003;09:00:00"));
        var doc = Open([
            .. stamp.Skip(1).Reverse().Select(row => (Marker: (byte)4, Body: row)),
            (4, stamp[0]), .. older.Select(row => (Marker: (byte)4, Body: row)),
            (4, StringPoolChunk(8, 9, "ordinary text"u8)), (4, StringPoolChunk(9, 0, "Save: in a continuation"u8)),
            (12, StringPoolChunk(30, 0, "Save: deleted"u8)), (4, StringPoolChunk(31, 0, "Save: invalid"u8)),
        ]);

        var stamps = doc.ReadPoolSaveStamps();
        Assert.Collection(stamps,
            stamp => Assert.Equal((40, new DateTime?(new DateTime(2004, 2, 29, 12, 34, 56))), (stamp.HeadId, stamp.SavedAt)),
            stamp => Assert.Equal((20, new DateTime?(new DateTime(2003, 1, 1, 9, 0, 0))), (stamp.HeadId, stamp.SavedAt)),
            stamp => { Assert.Equal(31, stamp.HeadId); Assert.Null(stamp.SavedAt); });
        Assert.All(stamps, stamp => Assert.Equal(4, doc.Payload.Span[(int)stamp.HeadOffset]));
        Assert.Empty(doc.ReadTextSections());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void IncompleteSaveChainReportsTheActualLinkFieldOffset(bool cycle)
    {
        var doc = Open([(4, StringPoolChunk(1, 2, "Save: first"u8)),
            (4, StringPoolChunk(2, cycle ? 2 : 99, "second"u8))]);
        long linkOffset = doc.ReadTables()[^1].Rows[1].Offset + 5;
        var error = Assert.Throws<InvalidDataException>(doc.ReadPoolSaveStamps);
        Assert.Equal(linkOffset, error.Data[Internal.FormatError.OffsetKey]);
        Assert.Contains(cycle ? "Cycle" : "Missing", error.Message);
    }

    [Fact]
    public void AmbiguousPoolIdsAreRejectedForSaveStamps()
    {
        var doc = Open([(4, StringPoolChunk(2, 0, "Save: stamp"u8)), (4, StringPoolChunk(2, 0, "ambiguous"u8))]);
        var error = Assert.Throws<InvalidDataException>(doc.ReadPoolSaveStamps);
        Assert.Contains("duplicate active string pool chunk ID", error.Message);
    }

    private static Db1Document Open((byte Marker, byte[] Body)[] rows)
    {
        byte[] payload = Db1TablesPayload(Db1Section(null, 4, [1]),
            Db1Section(50, 45, [1], rows.Select((row, index) => (row.Marker, row.Body, index + 1, index + 2)).ToArray()));
        using var stream = new MemoryStream(Gzip(payload));
        return Assert.IsType<Db1Document>(TdbFile.Open(stream));
    }
}
