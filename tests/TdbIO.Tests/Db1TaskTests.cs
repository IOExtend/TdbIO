using System.Buffers.Binary;
using System.Text;
using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public sealed class Db1TaskTests
{
    [Theory]
    [InlineData(96)]
    [InlineData(272)]
    public void ReadsDatesDirectMembersAndTheScenario(int hierarchyRowSize)
    {
        const uint plannedEnd = 2_200_000_000;
        string name = new string('x', 55) + " café";
        var row = Task(10, name, plannedStart: 123, plannedEnd: plannedEnd, actualStart: 180, actualEnd: 245);
        row[68] = (byte)'!';
        var doc = Open(
            Db1Section(87, 332, [1], (12, Task(10, "Superseded"), 1, 4), (4, row, 4, 8),
                (4, Task(11, "Child"), 4, 8)),
            Db1Section(91, 224, [1], (4, Definition(20, 4), 1, 8), (4, Definition(21, 1), 1, 8)),
            Db1Section(92, hierarchyRowSize, [1], (4, RowWithId(30, hierarchyRowSize), 1, 8),
                (4, RowWithId(31, hierarchyRowSize), 1, 8)),
            Db1Section(16, 60, [1], (4, Link(1, 80, 10, 11), 1, 8), (12, Link(2, 80, 10, 60), 1, 4),
                (4, Link(3, 80, 10, 61), 1, 8), (4, Link(4, 86, 20, 30), 1, 8),
                (4, Link(5, 86, 21, 31), 1, 8), (4, Link(6, 87, 31, 10), 1, 8),
                (4, Link(7, 87, 30, 10), 1, 8), (4, Link(8, 48, 10, 62), 1, 8)));

        var tasks = doc.ReadTasks();
        Assert.Equal([10, 11], tasks.Select(task => task.Id));
        Assert.Equal(name, tasks[0].Name);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(123), tasks[0].PlannedStart);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(plannedEnd), tasks[0].PlannedEnd);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(180), tasks[0].ActualStart);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(245), tasks[0].ActualEnd);
        Assert.Equal(30, tasks[0].ScenarioId);
        Assert.Equal([11, 61], tasks[0].MemberIds);
        Assert.Equal(4L, tasks[0].Row.CreationTimeId);
        Assert.Empty(tasks[1].MemberIds);
        Assert.Null(tasks[1].ScenarioId);
        Assert.Null(tasks[1].PlannedStart);
        Assert.Null(tasks[1].ActualStart);

        var model = doc.ReadModel();
        Assert.Equal(tasks.Select(task => task.Id), model.Tasks.Select(task => task.Id));
        Assert.Equal(tasks[0].MemberIds, model.Tasks[0].MemberIds);
        Assert.Equal(tasks[0].ScenarioId, model.Tasks[0].ScenarioId);
        Assert.Same(model.Tasks, model.Tasks);
    }

    [Fact]
    public void ReportsAnInvalidNameWithItsOffsetInThePayload()
    {
        var row = Task(10, "Ax");
        row[9] = 0xff;
        var doc = Db1Document.Create(
            Db1TablesPayload([Db1Section(null, 4, [1]), Db1Section(87, 332, [1], (4, row, 1, 8))]),
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true));
        long offset = Assert.Single(doc.ReadTables().Single(section => section.Key == 87).Rows).Offset;

        var error = Assert.Throws<InvalidDataException>(() => doc.ReadTasks());
        Assert.Equal(offset + 10, error.Data["Offset"]);
    }

    [Theory]
    [InlineData(96, 80, 0, 0)]
    [InlineData(272, 256, 100, 100)]
    [InlineData(272, 256, 101, null)]
    public void BoundsScenarioNamesAndReportsCompletionWithinItsRange(int rowSize, int width, int completion, int? expected)
    {
        var task = Task(10, "Task");
        Put(task, 264, completion);
        var scenario = RowWithId(30, rowSize);
        string name = new('A', width - 1);
        Encoding.ASCII.GetBytes(name).CopyTo(scenario, 4);
        scenario[4 + width] = (byte)'!';
        var invalid = RowWithId(31, rowSize);
        invalid.AsSpan(4, width).Fill((byte)'X');
        var doc = Open(
            Db1Section(87, 332, [1], (4, task, 1, 8), (4, Task(11, "Second task"), 1, 8)),
            Db1Section(91, 224, [1], (4, Definition(20, 4), 1, 8)),
            Db1Section(92, rowSize, [1], (4, scenario, 1, 8), (4, invalid, 1, 8)),
            Db1Section(16, 60, [1], (4, Link(1, 86, 20, 30), 1, 8), (4, Link(2, 86, 20, 31), 1, 8),
                (4, Link(3, 87, 30, 10), 1, 8), (4, Link(4, 87, 31, 11), 1, 8)));

        var tasks = doc.ReadTasks();
        Assert.Equal(name, tasks[0].ScenarioName);
        Assert.Equal(expected, tasks[0].CompletionPercentage);
        Assert.Equal(31, tasks[1].ScenarioId);
        Assert.Null(tasks[1].ScenarioName);
    }

    [Fact]
    public void IgnoresUnsupportedOrAmbiguousTasksAndLeavesAmbiguousScenariosUnresolved()
    {
        var wrongType = Task(42, "Other class");
        Put(wrongType, 4, 81);
        var doc = Open(
            Db1Section(87, 100, [1], (4, RowWithId(44, 100), 1, 8)),
            Db1Section(87, 332, [1], (4, Task(40, "Known task"), 1, 8),
                (4, Task(41, "Duplicate one"), 1, 8), (4, Task(41, "Duplicate two"), 1, 8),
                (4, wrongType, 1, 8), (12, Task(43, "Deleted"), 1, 4)),
            Db1Section(91, 224, [1], (4, Definition(50, 4), 1, 8)),
            Db1Section(92, 96, [1], (4, RowWithId(60, 96), 1, 8), (4, RowWithId(61, 96), 1, 8)),
            Db1Section(16, 60, [1], (4, Link(1, 86, 50, 60), 1, 8), (4, Link(2, 86, 50, 61), 1, 8),
                (4, Link(3, 87, 60, 40), 1, 8), (4, Link(4, 87, 61, 40), 1, 8)));

        var task = Assert.Single(doc.ReadTasks());
        Assert.Equal(40, task.Id);
        Assert.Null(task.ScenarioId);
        Assert.Empty(task.MemberIds);
        Assert.Empty(Open().ReadTasks());
    }

    private static Db1Document Open(params byte[][] sections) =>
        Db1Document.Create(Db1TablesPayload([Db1Section(null, 4, [1]), .. sections]), Encoding.Latin1);

    private static byte[] Task(int id, string name,
        uint plannedStart = 0, uint plannedEnd = 0, uint actualStart = 0, uint actualEnd = 0)
    {
        byte[] row = RowWithId(id, 332);
        Put(row, 4, 80);
        Encoding.Latin1.GetBytes(name).CopyTo(row, 8);
        BinaryPrimitives.WriteUInt32LittleEndian(row.AsSpan(284), plannedStart);
        BinaryPrimitives.WriteUInt32LittleEndian(row.AsSpan(288), plannedEnd);
        BinaryPrimitives.WriteUInt32LittleEndian(row.AsSpan(292), actualStart);
        BinaryPrimitives.WriteUInt32LittleEndian(row.AsSpan(296), actualEnd);
        return row;
    }

    private static byte[] Definition(int id, int type)
    {
        byte[] row = RowWithId(id, 224);
        Put(row, 204, type);
        return row;
    }

    private static byte[] Link(int id, int type, int from, int to)
    {
        byte[] row = RowWithId(id, 60);
        Put(row, 4, type);
        Put(row, 8, from);
        Put(row, 12, to);
        return row;
    }

    private static byte[] RowWithId(int id, int size)
    {
        var row = new byte[size];
        Put(row, 0, id);
        return row;
    }

    private static void Put(byte[] row, int offset, int value) =>
        BinaryPrimitives.WriteInt32LittleEndian(row.AsSpan(offset), value);
}
