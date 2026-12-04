using System.Buffers.Binary;
using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public sealed class Db1BoltHoleSnapshotTests
{
    [Fact]
    public void ReadsSnapshotsInFileOrderAcrossTheDocumentModelAndJournal()
    {
        byte[] first = Body(410, 2, 40, 0, -2.5, -12.0);
        byte[] superseded = Body(410, 1, 41, 7, 8.0, -10.0);
        byte[] unrelated = Body(411, 1, 40, 0, 2.5, -8.0);
        byte[] modification = new byte[20];
        BinaryPrimitives.WriteInt32LittleEndian(modification.AsSpan(0), 50);
        BinaryPrimitives.WriteInt32LittleEndian(modification.AsSpan(4), 40);
        BinaryPrimitives.WriteInt32LittleEndian(modification.AsSpan(8), 54);
        BinaryPrimitives.WriteInt32LittleEndian(modification.AsSpan(12), 410);

        byte[] payload = Db1TablesPayload([
            Db1Section(null, 4, [1]),
            Db1Section(132, 20, [1], (4, modification, 50, 50)),
            Db1Section(BoltHoleSnapshotRow.TableKey, 24, [1], (4, first[..24], 1, 1)),
            Db1Section(10000213, 32, [1], (4, first, 2, 2)),
            Db1Section(BoltHoleSnapshotRow.TableKey, 32, [1],
                (4, first, 4, 4), (4, unrelated, 5, 5), (12, superseded, 6, 21)),
        ]);
        using var stream = new MemoryStream(Gzip(payload));
        var document = Assert.IsType<Db1Document>(TdbFile.Open(stream));

        var snapshots = document.ReadBoltHoleSnapshots().ToArray();

        Assert.Equal(new[] { 410, 411, 410 }, snapshots.Select(item => item.Snapshot.BoltId));
        Assert.Equal(new BoltHoleSnapshotRow(410, 2, 40, 0, -2.5, -12.0), snapshots[0].Snapshot);
        Assert.Equal(new BoltHoleSnapshotRow(410, 1, 41, 7, 8.0, -10.0), snapshots[2].Snapshot);
        Assert.True(snapshots[2].Row.IsDeleted);
        Assert.Equal(6, snapshots[2].Row.CreationTimeId);
        Assert.Equal(21, snapshots[2].Row.DeletionTimeId);

        var section = Assert.Single(document.ReadTables(), table =>
            table.Key == BoltHoleSnapshotRow.TableKey && table.RowSize == BoltHoleSnapshotRow.ExpectedRowSize);
        Assert.Equal(snapshots.Select(item => item.Snapshot), section.AsBoltHoleSnapshots());
        var model = document.ReadModel();
        Assert.Equal(new[] { snapshots[0], snapshots[2] }, model.GetBoltHoleSnapshots(410));
        Assert.Empty(model.GetBoltHoleSnapshots(999));
        var journalRow = Assert.Single(Assert.Single(model.GetModificationEvents(40)).GroupedDependencyRows);
        Assert.Equal(snapshots[0].Row, journalRow);
        Assert.Equal(snapshots[0].Snapshot, journalRow.AsBoltHoleSnapshot());
    }

    [Fact]
    public void RejectsTruncatedBodies()
    {
        Assert.Throws<ArgumentException>("body", () => BoltHoleSnapshotRow.Decode(new byte[31]));
    }

    private static byte[] Body(int boltId, int ordinal, int partId, int raw12, double pointZ, double length)
    {
        var bytes = new byte[BoltHoleSnapshotRow.ExpectedRowSize];
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(0), boltId);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(4), ordinal);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(8), partId);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(12), raw12);
        BinaryPrimitives.WriteDoubleLittleEndian(bytes.AsSpan(16), pointZ);
        BinaryPrimitives.WriteDoubleLittleEndian(bytes.AsSpan(24), length);
        return bytes;
    }
}
