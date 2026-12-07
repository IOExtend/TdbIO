using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public sealed partial class Db1TaskTests
{
    [Fact]
    public void ResolvesTaskHierarchyWithinScenariosAndDropsConflictingLinks()
    {
        var doc = Open(
            Db1Section(87, 332, [1], (4, Task(10, "First"), 1, 8), (4, Task(11, "Second"), 1, 8),
                (4, Task(12, "Two parents"), 1, 8), (4, Task(13, "Other scenario"), 1, 8),
                (4, Task(14, "Unassigned"), 1, 8), (4, Task(15, "Child"), 1, 8)),
            Db1Section(91, 224, [1], (4, Definition(20, 4), 1, 8)),
            Db1Section(92, 96, [1], (4, RowWithId(30, 96), 1, 8), (4, RowWithId(31, 96), 1, 8)),
            Db1Section(16, 60, [1],
                (4, Link(1, 86, 20, 30), 1, 8), (4, Link(2, 86, 20, 31), 1, 8),
                (4, Link(3, 87, 30, 10), 1, 8), (4, Link(4, 87, 30, 11), 1, 8),
                (4, Link(5, 87, 30, 12), 1, 8), (4, Link(6, 87, 31, 13), 1, 8),
                (4, Link(7, 87, 30, 15), 1, 8), (4, Link(8, 80, 10, 11), 1, 8),
                (4, Link(9, 80, 11, 10), 1, 8), (4, Link(10, 80, 10, 12), 1, 8),
                (4, Link(11, 80, 11, 12), 1, 8), (4, Link(12, 80, 10, 13), 1, 8),
                (4, Link(13, 80, 10, 10), 1, 8), (4, Link(14, 80, 10, 15), 1, 8),
                (4, Link(15, 80, 10, 15), 1, 8), (4, Link(16, 80, 10, 99), 1, 8)));
        var model = doc.ReadModel();

        var groups = model.ResolveTaskHierarchies();
        Assert.Equal(new int?[] { 30, 31, null }, groups.Select(group => group.ScenarioId));
        var hierarchy = groups[0];
        Assert.Equal([10, 11, 12, 15], hierarchy.Tasks.Select(task => task.Id));
        Assert.Equal([12, 10], hierarchy.Roots.Select(task => task.Id));
        Assert.Equal([11, 15], hierarchy.GetChildren(10).Select(task => task.Id));
        Assert.Empty(hierarchy.GetChildren(11));
        Assert.Empty(hierarchy.GetChildren(99));
        Assert.Equal(5, hierarchy.OmittedLinkCount);
        Assert.Equal(13, Assert.Single(Assert.Single(model.ResolveTaskHierarchies(31)).Roots).Id);
        Assert.Equal(14, Assert.Single(Assert.Single(model.ResolveTaskHierarchies(0)).Roots).Id);
        Assert.Empty(model.ResolveTaskHierarchies(32));
    }

    [Fact]
    public void ResolvesNativeTaskHierarchiesBeyondSceneDepthLimit()
    {
        const int depth = 200;
        var doc = Open(
            Db1Section(87, 332, [1], Enumerable.Range(1, depth).Reverse()
                .Select(id => ((byte)4, Task(id, "Task"), 1, 8)).ToArray()),
            Db1Section(16, 60, [1], Enumerable.Range(1, depth - 1)
                .Select(id => ((byte)4, Link(id, 80, id, id + 1), 1, 8)).ToArray()));
        var hierarchy = Assert.Single(doc.ReadModel().ResolveTaskHierarchies(0));
        int task = Assert.Single(hierarchy.Roots).Id;
        Assert.Equal(1, task);
        for (int id = 2; id <= depth; id++)
        {
            task = Assert.Single(hierarchy.GetChildren(task)).Id;
            Assert.Equal(id, task);
        }
        Assert.Empty(hierarchy.GetChildren(task));
        Assert.Equal(0, hierarchy.OmittedLinkCount);
    }
}
