using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public sealed class Db1TaskDependencyTests
{
    [Theory]
    [InlineData(0, Db1TaskDependencyType.FinishToFinish)]
    [InlineData(1, Db1TaskDependencyType.FinishToStart)]
    [InlineData(2, Db1TaskDependencyType.StartToFinish)]
    [InlineData(3, Db1TaskDependencyType.StartToStart)]
    public void ReadsTheConstraintAndSignedLagInStoredTaskOrder(int code, Db1TaskDependencyType expected)
    {
        var guid = new Guid("d9c74848-b98b-4512-9323-c360d6ad9f24");
        var doc = Open(
            Db1Section(88, 36, [1], (4, Dependency(24, 81, 20, 10, code, -31, 1), 4, 8),
                (4, Dependency(22, 81, 10, 20, 58, 7, 0), 4, 8)),
            Db1Section(1, 72, [1], (4, Object(24, 81, guid), 1, 8), (4, Object(22, 80, guid), 1, 8)));

        var links = doc.ReadTaskDependencies();
        Assert.Equal([24, 22], links.Select(link => link.Id));
        Assert.Equal(guid, links[0].ObjectGuid);
        Assert.Equal(20, links[0].PrimaryTaskId);
        Assert.Equal(10, links[0].SecondaryTaskId);
        Assert.Equal(expected, links[0].Type);
        Assert.Equal(-31, links[0].LagHours);
        Assert.True(links[0].IsLocal);
        Assert.Equal(8, links[0].Row.DeletionTimeId);
        Assert.Null(links[1].ObjectGuid);
        Assert.Equal(58, (int)links[1].Type);
        Assert.Equal(7, links[1].LagHours);
        Assert.False(links[1].IsLocal);
        var model = doc.ReadModel();
        Assert.Equal(links, model.TaskDependencies);
        Assert.Same(model.TaskDependencies, model.TaskDependencies);
    }

    [Fact]
    public void IgnoresDeletedUnsupportedAndAmbiguousDependencyRows()
    {
        var doc = Open(
            Db1Section(88, 20, [1], (4, new byte[20], 1, 8)),
            Db1Section(88, 36, [1], (12, Dependency(1, 81, 20, 10, 0, 0, 0), 1, 8),
                (4, Dependency(2, 81, 20, 10, 0, 0, 0), 1, 8), (4, Dependency(2, 81, 20, 10, 3, 0, 0), 1, 8),
                (4, Dependency(3, 83, 20, 10, 0, 0, 0), 1, 8),
                (4, Dependency(4, 81, 90, 91, 1, 0, 0), 1, 8)));

        var link = Assert.Single(doc.ReadTaskDependencies());
        Assert.Equal(4, link.Id);
        Assert.Equal(90, link.PrimaryTaskId);
        Assert.Equal(91, link.SecondaryTaskId);
        Assert.Empty(Open().ReadTaskDependencies());
    }

    [Theory]
    [InlineData(87, 332, 80)]
    [InlineData(88, 36, 81)]
    [InlineData(90, 276, 83)]
    public void LinksOnlyMatchingActivePlanningRowsInTheModificationJournal(int key, int size, int type)
    {
        var doc = Open(
            Db1Section(key, size, [1], (4, PlanningRow(10, type, size), 4, 8),
                (4, PlanningRow(11, type, size), 4, 8), (4, PlanningRow(12, type, size), 4, 7),
                (4, PlanningRow(13, 84, size), 4, 8), (12, PlanningRow(14, type, size), 4, 8),
                (4, PlanningRow(15, type, size), 4, 8), (4, PlanningRow(15, type, size), 5, 8),
                (4, PlanningRow(0, type, size), 4, 8), (4, PlanningRow(16, type, size), 9, 8),
                (4, PlanningRow(17, type, size), 4, 8), (4, PlanningRow(18, type, size), 8, 8)),
            Db1Section(1, 72, [1], (4, Object(10, type, Guid.Empty), 1, 2), (4, Object(11, 84, Guid.Empty), 1, 2),
                (4, Object(12, type, Guid.Empty), 1, 2), (4, Object(13, type, Guid.Empty), 1, 2),
                (12, Object(14, type, Guid.Empty), 1, 4), (4, Object(15, type, Guid.Empty), 1, 2),
                (4, Object(0, type, Guid.Empty), 1, 2), (4, Object(16, type, Guid.Empty), 1, 2),
                (4, Object(17, type, Guid.Empty), 1, 2), (4, Object(18, type, Guid.Empty), 1, 2)),
            Db1Section(132, 20, [1], (4, Event(100, 10), 10, 10), (4, Event(101, 11), 10, 10),
                (4, Event(102, 12), 10, 10), (4, Event(103, 13), 10, 10),
                (12, Event(104, 14), 10, 12), (4, Event(105, 15), 10, 10),
                (4, Event(106, 0), 10, 10), (4, Event(107, 16), 10, 10),
                (4, Event(108, 17, dependency: 500), 10, 10), (4, Event(109, 18), 10, 10)));

        var events = doc.ReadModificationEvents().ToList();
        var reference = Assert.IsType<Db1ModificationTimeReference>(events[0].TimeReference);
        Assert.Equal(key, reference.TableKey);
        Assert.Equal(8, reference.Row.DeletionTimeId);
        Assert.All(events.Skip(1).SkipLast(1), item => Assert.Null(item.TimeReference));
        var inserted = Assert.IsType<Db1ModificationTimeReference>(events[^1].TimeReference);
        Assert.Equal(key, inserted.TableKey);
        Assert.Equal(8, inserted.Row.CreationTimeId);
    }

    private static Db1Document Open(params byte[][] tables) =>
        Db1Document.Create(Db1TablesPayload([Db1Section(null, 4, [1]), .. tables]));

    private static byte[] Dependency(int id, int objectType, int primary, int secondary, int type, int lag, int local) =>
        [.. Le32(id), .. Le32(objectType), .. Le32(primary), .. Le32(secondary), .. Le32(type),
            .. Le32(lag), .. Le32(local), .. new byte[8]];

    private static byte[] PlanningRow(int id, int type, int size) =>
        [.. Le32(id), .. Le32(type), .. new byte[size - 8]];

    private static byte[] Object(int id, int type, Guid guid) =>
        [.. Le32(id), .. new byte[8], .. guid.ToByteArray(bigEndian: true), .. Le32(type), .. new byte[40]];

    private static byte[] Event(int id, int task, int dependency = 0) =>
        [.. Le32(id), .. Le32(task), .. Le32(98), .. Le32(dependency), .. Le32(9)];
}
