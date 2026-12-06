using System.Buffers.Binary;
using System.Text;
using IOScene;
using TdbIO.Tests;
using Xunit;

namespace TdbIO.Scene.Tests;

public sealed partial class TdbSceneReaderTests
{
    [Fact]
    public void MapsAnAssemblyAndANestedComponentToRealSceneElements()
    {
        var doc = ScheduledModel([(201, 301, [10, 12, 202, 9999]), (202, 301, [101])]);
        var assembly = new ModelAssembly(10, Guid.Empty, 1, 0, 1, null, "Assembly", "", 0, 0, 0, 0);
        var nested = new ModelAssembly(11, Guid.Empty, 1, 0, 1, null, "Nested", "", 0, 0, 0, 0)
        {
            ParentAssembly = assembly,
        };
        var part = new ModelPart(101, Guid.Empty, 2, 0, 1, null, 11, "BEAM", "HEA300", "S355", "B",
            1, 1, 1, "", new(1, 0, 0, 0), new(2, 1000, 0, 0), 1000, null) { Assembly = nested };
        var outer = Macro(12, 0);
        var inner = Macro(13, 12);
        var weld = new ModelWeld(102, Guid.Empty, 13, 0, 1, 13, null, 0);
        var unrelated = new ModelWeld(103, Guid.Empty, 13, 0, 1, null, null, 0);
        var model = new TeklaModel(doc, Guid.Empty, [assembly, nested], [part], [], [weld, unrelated],
            [assembly, nested, part, weld, unrelated, outer, inner]);

        Assert.Empty(TdbSceneReader.Read(model, new() { GenerateGeometry = false }).Document.Schedules);
        var result = TdbSceneReader.Read(model, new() { GenerateGeometry = false, IncludeTaskSchedule = true });
        var schedule = Assert.Single(result.Document.Schedules);
        Assert.Equal("Scenario 301", schedule.Name);
        var parent = Assert.Single(schedule.Tasks);
        Assert.Equal("201", parent.Id);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(120), parent.PlannedStart);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(360), parent.PlannedEnd);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(180), parent.ActualStart);
        Assert.Equal(0.37, parent.Progress, 12);
        var byId = result.Document.Elements.ToDictionary(element => element.Id);
        Assert.Equal(["asm:10", "asm:11", "part:101", "weld:102"],
            parent.ElementIds.Select(id => byId[id].SourceId));
        var child = Assert.Single(parent.Children);
        Assert.Equal("202", child.Id);
        Assert.Equal("part:101", byId[Assert.Single(child.ElementIds)].SourceId);
        Assert.Equal("task-schedule-member", Assert.Single(result.Diagnostics).Code);
        Assert.Empty(result.Document.Validate());
    }

    [Fact]
    public void ProjectsSavedDatesOnlyOntoAssignedSceneElements()
    {
        var workType = new byte[120];
        Synthetic.Le32(70).CopyTo(workType, 0);
        Synthetic.Le32(2).CopyTo(workType, 4);
        Synthetic.Ascii("TASK_WORKTYPE").CopyTo(workType, 8);
        Synthetic.Ascii("install").CopyTo(workType, 29);
        var doc = Db1Document.Create(Synthetic.Db1TablesPayload([
            Synthetic.Db1Section(null, 4, [1]),
            .. ScheduleSections([(201, 301, [10, 101, 102])]),
            Synthetic.Db1Section(39, 24, [1], Active(Assignment(1, 70, 201))),
            Synthetic.Db1Section(49, 120, [1], Active(workType)),
            Synthetic.Db1Section(38, 24, [1], Active(Assignment(1, 80, 10)), Active(Assignment(2, 81, 101)),
                Active(Assignment(3, 82, 102)), Active(Assignment(4, 83, 102))),
            Synthetic.Db1Section(48, 44, [1], Active(Date(80, "BEGIN", 150)), Active(Date(81, "BEGIN", 170)),
                Active(Date(82, "BEGIN", 220)), Active(Date(83, "ACT_DONE", 290))),
        ]));
        var assembly = new ModelAssembly(10, Guid.Empty, 1, 0, 1, null, "Assembly", "", 0, 0, 0, 0);
        var part = new ModelPart(101, Guid.Empty, 2, 0, 1, null, 10, "BEAM", "HEA300", "S355", "B",
            1, 1, 1, "", new(1, 0, 0, 0), new(2, 1000, 0, 0), 1000, null) { Assembly = assembly };
        var weld = new ModelWeld(102, Guid.Empty, 13, 0, 1, null, null, 0);
        var model = new TeklaModel(doc, Guid.Empty, [assembly], [part], [], [weld], [assembly, part, weld]);
        using var xml = new MemoryStream(Encoding.UTF8.GetBytes("""
            <WorktypesList><Worktype id="install" name="Install">
            <UdaNameForPlanned>BEGIN</UdaNameForPlanned>
            <UdaNameForActualEnd>ACT_DONE</UdaNameForActualEnd>
            </Worktype></WorktypesList>
            """));
        var catalog = TaskWorkTypeCatalog.Read(xml);

        var scene = TdbSceneReader.Read(model, new() { GenerateGeometry = false, TaskWorkTypes = catalog }).Document;

        Assert.Empty(scene.Validate());
        var task = Assert.Single(Assert.Single(scene.Schedules).Tasks);
        var elements = scene.Elements.ToDictionary(element => element.Id);
        Assert.Equal(["asm:10", "part:101", "weld:102"], task.ElementIds.Select(id => elements[id].SourceId));
        Assert.Equal(["asm:10", "weld:102"], task.ElementDates.Select(dates => elements[dates.ElementId].SourceId));
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(150), task.ElementDates[0].PlannedStart);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(220), task.ElementDates[1].PlannedStart);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(290), task.ElementDates[1].ActualEnd);
        Assert.Null(task.ElementDates[1].PlannedEnd);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(120), task.PlannedStart);

        static byte[] Assignment(int id, int value, int owner) =>
            [.. Synthetic.Le32(id), .. Synthetic.Le32(value), .. Synthetic.Le32(owner), .. new byte[12]];

        static byte[] Date(int id, string name, int seconds)
        {
            var row = new byte[44];
            Synthetic.Le32(id).CopyTo(row, 0);
            BinaryPrimitives.WriteDoubleLittleEndian(row.AsSpan(8), seconds);
            Synthetic.Ascii(name).CopyTo(row, 16);
            return row;
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ScheduleDiagnosticExplainsWhenReinforcementNeedsACatalog(bool generateGeometry)
    {
        var document = ScheduledModel([(201, 301, [101, 9999])]);
        var reinforcement = new ModelReinforcement(new ObjectRow(101, 0, 0, Guid.Empty,
            47, 1, Guid.Empty, 0, 0, 0, 0, 0), 1, null, null, null);
        var model = new TeklaModel(document, Guid.Empty, [], [], [], [], [reinforcement]);

        var result = TdbSceneReader.Read(model, new() { GenerateGeometry = generateGeometry, IncludeTaskSchedule = true });

        var diagnostic = Assert.Single(result.Diagnostics);
        Assert.Equal("task-schedule-member", diagnostic.Code);
        Assert.StartsWith("2 saved task assignments have no matching element in the scene.", diagnostic.Message);
        if (generateGeometry)
            Assert.Contains("1 of these assignments target reinforcement.", diagnostic.Message, StringComparison.Ordinal);
        else
            Assert.DoesNotContain("reinforcement catalog", diagnostic.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ExportsScenariosIndependentlyAndKeepsTasksInACyclicHierarchy(bool withSavedOrder)
    {
        var model = ScheduledModel([(201, 301, [202]), (202, 301, [201]), (203, 302, [202]),
            (204, 0, [])], withSavedOrder ? [(201, 11), (202, 10)] : []).ReadModel();
        var result = TdbSceneReader.Read(model, new() { IncludeTaskSchedule = true });
        Assert.Equal(["Scenario 301", "Scenario 302", "Tekla planning tasks"],
            result.Document.Schedules.Select(schedule => schedule.Name));
        var first = Assert.Single(result.Document.Schedules[0].Tasks);
        Assert.Equal("201", first.Id);
        Assert.Equal("202", Assert.Single(first.Children).Id);
        var second = Assert.Single(result.Document.Schedules[1].Tasks);
        Assert.Equal("203", second.Id);
        Assert.Empty(second.Children);
        Assert.Equal("task-schedule-hierarchy", Assert.Single(result.Diagnostics).Code);
        Assert.Empty(result.Document.Validate());

        var selected = TdbSceneReader.Read(model, new() { TaskScenarioId = 302 });
        Assert.Equal("Scenario 302", Assert.Single(selected.Document.Schedules).Name);
        var withoutScenario = TdbSceneReader.Read(model, new() { TaskScenarioId = 0 });
        Assert.Equal("204", Assert.Single(Assert.Single(withoutScenario.Document.Schedules).Tasks).Id);
    }

    [Fact]
    public void StartsTheNextRootAtTheDepthCutRatherThanAnEarlierStoredChild()
    {
        var tasks = Enumerable.Range(501, 32).Reverse()
            .Select(id => (id, 301, id < 532 ? new[] { id + 1 } : Array.Empty<int>())).ToArray();
        var model = ScheduledModel(tasks).ReadModel();
        var result = TdbSceneReader.Read(model, new() { IncludeTaskSchedule = true });

        var roots = Assert.Single(result.Document.Schedules).Tasks;
        Assert.Equal(["501", "531"], roots.Select(task => task.Id));
        Assert.Equal("532", Assert.Single(roots[1].Children).Id);
        Assert.Equal("task-schedule-hierarchy", Assert.Single(result.Diagnostics).Code);
        Assert.Empty(result.Document.Validate());
    }

    [Fact]
    public void UsesSavedOrderForRootsAndChildrenIndependentlyOfStoredRows()
    {
        var model = ScheduledModel([(205, 301, []), (204, 301, []), (203, 301, []), (201, 301, [204, 203])],
            [(205, 20), (204, 12), (203, 11), (201, 10)]).ReadModel();
        Assert.Equal([205, 204, 203, 201], model.Tasks.Select(task => task.Id));

        var scene = TdbSceneReader.Read(model, new() { IncludeTaskSchedule = true }).Document;

        var roots = Assert.Single(scene.Schedules).Tasks;
        Assert.Equal(["201", "205"], roots.Select(task => task.Id));
        Assert.Equal(["203", "204"], roots[0].Children.Select(task => task.Id));
        Assert.Empty(scene.Validate());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PreservesAGroupWithMissingOrRepeatedIndicesWithoutAffectingOtherGroups(bool duplicate)
    {
        (int Id, int Index)[] indices = [(201, 10), (202, 11), (205, 20), (206, 21)];
        if (duplicate) indices = [.. indices, (203, 11)];
        var model = ScheduledModel([(205, 301, [206]), (206, 301, []), (203, 301, []),
            (201, 301, [203, 202]), (202, 301, [])], indices).ReadModel();

        var scene = TdbSceneReader.Read(model, new() { IncludeTaskSchedule = true }).Document;

        var roots = Assert.Single(scene.Schedules).Tasks;
        Assert.Equal(["201", "205"], roots.Select(task => task.Id));
        Assert.Equal(["203", "202"], roots[0].Children.Select(task => task.Id));
        Assert.Equal("206", Assert.Single(roots[1].Children).Id);
        Assert.Empty(scene.Validate());
    }

    [Fact]
    public void ExportsDependenciesBetweenTasksAndScenariosInSavedOrder()
    {
        var model = Db1Document.Create(Synthetic.Db1TablesPayload(
            [Synthetic.Db1Section(null, 4, [1]),
                .. ScheduleSections([(201, 301, [202]), (202, 301, []), (203, 302, [])]),
                Synthetic.Db1Section(88, 36, [1],
                    Active(Dependency(901, 202, 201, 0, -1)),
                    Active(Dependency(902, 201, 202, 1, 0)),
                    Active(Dependency(903, 201, 203, 2, 2)),
                    Active(Dependency(904, 203, 202, 3, 1)),
                    Active(Dependency(905, 202, 203, 99, -3)),
                    Active(Dependency(906, 201, 999, 1, 0)),
                    Active(Dependency(907, 202, 202, 1, 0)))]))
            .ReadModel();
        Assert.Empty(TdbSceneReader.Read(model).Document.TaskDependencies);

        var all = TdbSceneReader.Read(model, new() { IncludeTaskSchedule = true });
        Assert.Collection(all.Document.TaskDependencies,
            item => AssertLink(item, "202", "201", SceneTaskDependencyType.FinishToFinish, -3600),
            item => AssertLink(item, "201", "202", SceneTaskDependencyType.FinishToStart, 0),
            item => AssertLink(item, "201", "203", SceneTaskDependencyType.StartToFinish, 7200),
            item => AssertLink(item, "203", "202", SceneTaskDependencyType.StartToStart, 3600),
            item => AssertLink(item, "202", "203", SceneTaskDependencyType.Unspecified, -10800));
        Assert.Empty(all.Document.Validate());
        Assert.Equal("task-schedule-dependency", Assert.Single(all.Diagnostics).Code);

        var filtered = TdbSceneReader.Read(model, new() { TaskScenarioId = 301 });
        Assert.Collection(filtered.Document.TaskDependencies,
            item => AssertLink(item, "202", "201", SceneTaskDependencyType.FinishToFinish, -3600),
            item => AssertLink(item, "201", "202", SceneTaskDependencyType.FinishToStart, 0));
        Assert.Empty(filtered.Document.Validate());
        Assert.Equal(99, (int)model.TaskDependencies[4].Type);

        static byte[] Dependency(int id, int from, int to, int type, int lag) =>
            [.. Synthetic.Le32(id), .. Synthetic.Le32(81), .. Synthetic.Le32(from), .. Synthetic.Le32(to),
                .. Synthetic.Le32(type), .. Synthetic.Le32(lag), .. new byte[12]];

        static void AssertLink(SceneTaskDependency item, string from, string to, SceneTaskDependencyType type, double seconds)
        {
            Assert.Equal((from, to, type, (double?)seconds),
                (item.PredecessorTaskId, item.SuccessorTaskId, item.Type, item.LagSeconds));
        }
    }

    private static ModelMacroComponent Macro(int id, int parent) => new(new ObjectRow(id, parent, 0, Guid.Empty,
        4, 0, Guid.Empty, 0, 0, 0, 0, 0), 1, 30_000_076, 897, null, null);

    private static Db1Document ScheduledModel((int Id, int Scenario, int[] Members)[] tasks,
        (int Id, int Index)[]? rowIndices = null) =>
        Db1Document.Create(Synthetic.Db1TablesPayload(
            [Synthetic.Db1Section(null, 4, [1]), .. ScheduleSections(tasks), .. IndexSections(rowIndices ?? [])]));

    private static byte[][] IndexSections((int Id, int Index)[] entries)
    {
        if (entries.Length == 0) return [];
        return
        [
            Synthetic.Db1Section(38, 24, [1], entries.Select((entry, i) => Active(
                [.. Synthetic.Le32(3000 + i), .. Synthetic.Le32(2000 + i), .. Synthetic.Le32(entry.Id), .. new byte[12]]))
                .ToArray()),
            Synthetic.Db1Section(48, 44, [1], entries.Select((entry, i) => Active(IndexValue(2000 + i, entry.Index))).ToArray()),
        ];

        static byte[] IndexValue(int id, int index)
        {
            var row = new byte[44];
            Synthetic.Le32(id).CopyTo(row, 0);
            BinaryPrimitives.WriteDoubleLittleEndian(row.AsSpan(8), index);
            Synthetic.Ascii("TaskRowIndex").CopyTo(row, 16);
            return row;
        }
    }

    internal static byte[][] ScheduleSections((int Id, int Scenario, int[] Members)[] tasks)
    {
        var links = new List<byte[]>();
        var groups = tasks.Select(task => task.Scenario).Where(id => id > 0).Distinct().ToArray();
        foreach (int group in groups) AddLink(86, 400, group);
        foreach (var task in tasks)
        {
            if (task.Scenario != 0) AddLink(87, task.Scenario, task.Id);
            foreach (int member in task.Members) AddLink(80, task.Id, member);
        }
        return
        [
            Synthetic.Db1Section(87, 332, [1], tasks.Select(task => Active(TaskRow(task.Id))).ToArray()),
            Synthetic.Db1Section(91, 224, [1], Active(DefinitionRow())),
            Synthetic.Db1Section(92, 96, [1], groups.Select(id => Active(ScenarioRow(id))).ToArray()),
            Synthetic.Db1Section(16, 60, [1], links.Select(Active).ToArray()),
        ];

        void AddLink(int kind, int from, int to) => links.Add(
            [.. Synthetic.Le32(1000 + links.Count), .. Synthetic.Le32(kind), .. Synthetic.Le32(from),
                .. Synthetic.Le32(to), .. new byte[44]]);
    }

    private static (byte, byte[], int, int) Active(byte[] row) => (4, row, 5, 8);

    private static byte[] TaskRow(int id)
    {
        var row = new byte[332];
        Synthetic.Le32(id).CopyTo(row, 0);
        Synthetic.Le32(80).CopyTo(row, 4);
        Synthetic.Ascii("Construction task").CopyTo(row, 8);
        Synthetic.Le32(37).CopyTo(row, 264);
        Synthetic.Le32(120).CopyTo(row, 284);
        Synthetic.Le32(360).CopyTo(row, 288);
        Synthetic.Le32(180).CopyTo(row, 292);
        return row;
    }

    private static byte[] DefinitionRow()
    {
        var row = new byte[224];
        Synthetic.Le32(400).CopyTo(row, 0);
        Synthetic.Le32(4).CopyTo(row, 204);
        return row;
    }

    private static byte[] ScenarioRow(int id)
    {
        var row = new byte[96];
        Synthetic.Le32(id).CopyTo(row, 0);
        Synthetic.Ascii($"Scenario {id}").CopyTo(row, 4);
        return row;
    }
}
