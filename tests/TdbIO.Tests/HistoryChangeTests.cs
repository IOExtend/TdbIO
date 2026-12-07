using System.Buffers.Binary;
using System.Text;
using Xunit;

namespace TdbIO.Tests;

public sealed class HistoryChangeTests
{
    private const int PageSize = 1024;
    internal static readonly Guid ItemGuid = new("11223344-5566-4788-99aa-bbccddeeff00");
    internal static readonly Guid CreationTimeGuid = new("10293847-56ba-4c29-8def-012345678990");
    internal static readonly Guid ActionTimeGuid = new("44332211-6655-4887-a990-ffeeddccbbaa");
    private static readonly Guid OtherItemGuid = new("12345678-9080-4867-9555-001122334455");

    [Fact]
    public void ReadsLinkedActionsOnBothSidesOfAnInteriorPage()
    {
        using var stream = new MemoryStream([0, .. Database()]);
        stream.Position = 1;
        HistoryChanges history = HistoryDocument.ReadChanges(stream);
        Assert.True(stream.CanRead);
        Assert.Equal([new HistoryRevision(1, -2, true) { UserId = 8 }, new HistoryRevision(129, null, false)], history.Revisions);
        Assert.Equal(DateTimeOffset.UnixEpoch.AddSeconds(-2), history.Revisions[0].TimeUtc);
        Assert.Null(history.Revisions[1].TimeUtc);
        Assert.Equal(
            [
                new HistoryObjectAction(1, 42, ItemGuid, 14, 3)
                {
                    OwnerId = 9,
                    CreationTimeGuid = CreationTimeGuid,
                    ActionTimeGuid = ActionTimeGuid,
                },
                new HistoryObjectAction(129, 43, OtherItemGuid, 14, null),
            ],
            history.ObjectActions);
    }

    [Fact]
    public void ModelItemGuidAndTypeMatchTheCorrespondingDb1Object()
    {
        var body = new byte[ObjectRow.ExpectedRowSize];
        ItemGuid.ToByteArray(bigEndian: true).CopyTo(body, 12);
        BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(28), 14);
        byte[] payload = Synthetic.Db1TablesPayload(
            Synthetic.Db1Section(null, 4, [1]),
            Synthetic.Db1Section(ObjectRow.TableKey, ObjectRow.ExpectedRowSize, [1], (12, body, 4, 8)));
        using var modelFile = new MemoryStream(Synthetic.Gzip(payload));
        var document = Assert.IsType<Db1Document>(TdbFile.Open(modelFile));

        using var historyFile = new MemoryStream(Database());
        var history = HistoryDocument.ReadChanges(historyFile);
        var references = document.ReadHistoryObjectReferences(history).ToArray();
        Assert.Equal(history.ObjectActions, references.Select(reference => reference.Action));
        var modelRow = Assert.Single(references[0].ModelRows);
        var modelObject = modelRow.AsObject();
        HistoryObjectAction removal = references[0].Action;
        Assert.Equal(modelObject.Guid, removal.ObjectGuid);
        Assert.Equal((long)modelObject.Type, removal.ObjectType);
        Assert.True(modelRow.IsDeleted);
        Assert.Equal(4L, modelRow.CreationTimeId);
        Assert.Equal(8L, modelRow.DeletionTimeId);
        Assert.Empty(references[1].ModelRows);
        Assert.Equal(CreationTimeGuid, removal.CreationTimeGuid);
        Assert.Equal(ActionTimeGuid, removal.ActionTimeGuid);
    }

    [Fact]
    public void HistoryReferencesPreserveAllMatchesAndSkipEmptyIdentities()
    {
        byte[] payload = Synthetic.Db1TablesPayload(
            Synthetic.Db1Section(null, 4, [1]),
            Synthetic.Db1Section(ObjectRow.TableKey, ObjectRow.ExpectedRowSize, [1],
                (12, ObjectBody(ItemGuid, 14), 4, 8),
                (4, ObjectBody(ItemGuid, 15), 8, 8),
                (4, ObjectBody(ItemGuid, 14), 9, 9),
                (4, ObjectBody(Guid.Empty, 14), 12, 12)));
        var model = Db1Document.Create(payload);
        var history = new HistoryChanges([], [
            new(1, 42, ItemGuid, 14, 3),
            new(2, 42, ItemGuid, 14, 1),
            new(3, 43, ItemGuid, null, 2),
            new(4, 44, ItemGuid, 16, 1),
            new(5, 45, Guid.Empty, 14, 1),
        ]);

        var references = model.ReadHistoryObjectReferences(history).ToArray();
        Assert.Equal(history.ObjectActions, references.Select(reference => reference.Action));
        Assert.Equal([4L, 9L], references[0].ModelRows.Select(row => row.CreationTimeId));
        Assert.Equal(references[0].ModelRows, references[1].ModelRows);
        Assert.Equal([4L, 8L, 9L], references[2].ModelRows.Select(row => row.CreationTimeId));
        Assert.Empty(references[3].ModelRows);
        Assert.Empty(references[4].ModelRows);

        static byte[] ObjectBody(Guid guid, int type)
        {
            var body = new byte[ObjectRow.ExpectedRowSize];
            guid.ToByteArray(bigEndian: true).CopyTo(body, 12);
            BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(28), type);
            return body;
        }
    }

    [Theory]
    [InlineData(-62_135_596_801L)]
    [InlineData(253_402_300_800L)]
    public void OutOfRangeRevisionTimeRemainsAvailableAsRawSeconds(long seconds)
    {
        var revision = new HistoryRevision(1, seconds, true);
        Assert.Equal(seconds, revision.StoredTime);
        Assert.Null(revision.TimeUtc);
    }

    [Theory]
    [InlineData(1L, HistoryObjectActionKind.Added)]
    [InlineData(2L, HistoryObjectActionKind.Modified)]
    [InlineData(3L, HistoryObjectActionKind.Removed)]
    [InlineData(null, HistoryObjectActionKind.Unknown)]
    [InlineData(4294967297L, HistoryObjectActionKind.Unknown)]
    public void InterpretsKnownCodesAndKeepsTheStoredValue(long? code, HistoryObjectActionKind kind)
    {
        var action = new HistoryObjectAction(1, 42, ItemGuid, 14, code);

        Assert.Equal(kind, action.Kind);
        Assert.Equal(code, action.ActionCode);
    }

    [Fact]
    public void RejectsAnOversizedInputBeforeReading()
    {
        using var stream = new MemoryStream(Database());
        var error = Assert.Throws<InvalidDataException>(() =>
            HistoryDocument.ReadChanges(stream, new TdbReadOptions { MaxUnpackedLength = PageSize }));
        Assert.Equal(0, stream.Position);
        Assert.Contains("MaxUnpackedLength", error.Message);
    }

    [Fact]
    public void RejectsAChangedColumnOrder()
    {
        using var stream = new MemoryStream(Database(swapColumns: true));
        var error = Assert.Throws<InvalidDataException>(() => HistoryDocument.ReadChanges(stream));
        Assert.Contains("declaration for history table 'model_item'", error.Message);
    }

    [Fact]
    public void RejectsAnActionWithNoMatchingItem()
    {
        using var stream = new MemoryStream(Database(actionItemId: 44));
        var error = Assert.Throws<InvalidDataException>(() => HistoryDocument.ReadChanges(stream));
        Assert.Contains("missing revision or item", error.Message);
    }

    [Theory]
    [InlineData(3, 8, 4)] // interior page's right child points back to the same page
    [InlineData(6, 0, 7)] // overflow page points back to itself
    public void RejectsPageCycles(int page, int offset, uint destination)
    {
        byte[] bytes = Database();
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(page * PageSize + offset), destination);
        using var stream = new MemoryStream(bytes);
        var error = Assert.Throws<InvalidDataException>(() => HistoryDocument.ReadChanges(stream));
        Assert.Contains("invalid or repeated SQLite page reference", error.Message);
    }

    internal static byte[] Database(bool swapColumns = false, byte actionItemId = 42)
    {
        var file = new byte[PageSize * 8];
        Synthetic.SqliteHead(PageSize, 8).CopyTo(file, 0);
        file[18] = 1;
        file[19] = 1;
        file[56 + 3] = 1;
        string itemColumns = swapColumns ? "owner_id integer, type integer" : "type integer, owner_id integer";
        Leaf(file.AsSpan(0, PageSize), 100,
            Schema(1, 2, "revision",
                "CREATE TABLE revision(id integer primary key autoincrement, code varchar(80), comment varchar(255), "
                + "user_id integer, time integer, committed integer(1), revision_hash blob, packet_number int, "
                + "foreign key(user_id) references user(id))"),
            Schema(2, 3, "model_item",
                "CREATE TABLE model_item(id integer primary key, category integer default 0, identifier blob not null, "
                + itemColumns + ", creation_time_guid blob, foreign key(owner_id) references user(id))"),
            Schema(3, 4, "model_item_revision",
                "CREATE TABLE model_item_revision(revision_id integer not null references revision(id), "
                + "item_id integer not null references model_item(id), action integer, action_time_guid blob, "
                + "version_data blob, primary key(revision_id, item_id))"));

        var nil = (0, Array.Empty<byte>());
        Leaf(file.AsSpan(PageSize, PageSize), 0,
            Cell(1, Record(nil, nil, Text("Private test comment"), (1, [8]), (5, [255, 255, 255, 255, 255, 254]), (9, []), nil, nil)),
            Cell(129, Record(nil, nil, nil, nil, nil, (8, []), nil, nil)));
        Leaf(file.AsSpan(2 * PageSize, PageSize), 0,
            Cell(42, Record(nil, nil, Blob(ItemGuid.ToByteArray(bigEndian: true)), (1, [14]), (1, [9]), Blob(CreationTimeGuid.ToByteArray()))),
            Cell(43, Record(nil, nil, Blob(OtherItemGuid.ToByteArray(bigEndian: true)), (1, [14]), nil, nil)));

        Span<byte> parent = file.AsSpan(3 * PageSize, PageSize);
        parent[0] = 5;
        BinaryPrimitives.WriteUInt16BigEndian(parent[3..], 1);
        BinaryPrimitives.WriteUInt16BigEndian(parent[5..], PageSize - 5);
        BinaryPrimitives.WriteUInt32BigEndian(parent[8..], 6);
        BinaryPrimitives.WriteUInt16BigEndian(parent[12..], PageSize - 5);
        BinaryPrimitives.WriteUInt32BigEndian(parent[(PageSize - 5)..], 5);
        parent[^1] = 1;

        byte[] payload = Record((9, []), (1, [actionItemId]), (1, [3]), Blob(ActionTimeGuid.ToByteArray()),
            Blob(new byte[2484]));
        Assert.Equal(2509, payload.Length);
        // The 1 KiB page keeps 469 bytes in this cell. Pages 7 and 8 each carry the next 1020 bytes.
        Leaf(file.AsSpan(4 * PageSize, PageSize), 0, [.. Varint(payload.Length), 1, .. payload[..469], 0, 0, 0, 7]);
        Leaf(file.AsSpan(5 * PageSize, PageSize), 0, Cell(129, Record((2, [0, 129]), (1, [43]), nil, nil, nil)));
        BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(6 * PageSize), 8);
        payload.AsSpan(469, 1020).CopyTo(file.AsSpan(6 * PageSize + 4));
        payload.AsSpan(1489).CopyTo(file.AsSpan(7 * PageSize + 4));
        return file;
    }

    private static byte[] Schema(byte rowId, byte root, string name, string sql) =>
        Cell(rowId, Record(Text("table"), Text(name), Text(name), (1, [root]), Text(sql)));

    private static byte[] Cell(int rowId, byte[] payload) => [.. Varint(payload.Length), .. Varint(rowId), .. payload];

    private static byte[] Record(params (int Type, byte[] Body)[] fields)
    {
        byte[] types = fields.SelectMany(field => Varint(field.Type)).ToArray();
        return [checked((byte)(1 + types.Length)), .. types, .. fields.SelectMany(field => field.Body)];
    }

    private static (int, byte[]) Text(string text)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        return (13 + 2 * bytes.Length, bytes);
    }

    private static (int, byte[]) Blob(byte[] bytes) => (12 + 2 * bytes.Length, bytes);

    private static byte[] Varint(int number) => number < 128
        ? [(byte)number]
        : [checked((byte)(128 + (number >> 7))), (byte)(number & 127)];

    private static void Leaf(Span<byte> page, int header, params byte[][] cells)
    {
        page[header] = 13;
        BinaryPrimitives.WriteUInt16BigEndian(page[(header + 3)..], (ushort)cells.Length);
        int offset = PageSize;
        for (int i = 0; i < cells.Length; i++)
        {
            offset -= cells[i].Length;
            cells[i].CopyTo(page[offset..]);
            BinaryPrimitives.WriteUInt16BigEndian(page[(header + 8 + 2 * i)..], (ushort)offset);
        }
        BinaryPrimitives.WriteUInt16BigEndian(page[(header + 5)..], (ushort)offset);
    }
}
