using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public sealed partial class Db1TaskTests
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
        Assert.Equal([11], model.GetTaskMembers(10).ChildTaskIds);
        Assert.Equal([61], model.GetTaskMembers(10).AssignedObjectIds);
        Assert.Equal(tasks[0].ScenarioId, model.Tasks[0].ScenarioId);
        Assert.Same(model.Tasks, model.Tasks);
    }

    [Fact]
    public void ReadsSavedScenariosIncludingEmptyAndSharedMembership()
    {
        byte[] first = RowWithId(31, 96);
        Ascii("Erection").CopyTo(first, 4);
        byte[] empty = RowWithId(30, 272);
        Encoding.UTF8.GetBytes("Préparation").CopyTo(empty, 4);
        var doc = OpenUtf8(
            Db1Section(87, 332, [1], (4, Task(10, "First"), 1, 8), (4, Task(11, "Second"), 1, 8),
                (12, Task(12, "Deleted"), 1, 4)),
            Db1Section(91, 224, [1], (4, Definition(20, 4), 1, 8), (4, Definition(21, 1), 1, 8)),
            Db1Section(92, 96, [1], (4, first, 1, 8), (4, RowWithId(32, 96), 1, 8),
                (4, RowWithId(33, 96), 1, 8), (12, RowWithId(34, 96), 1, 4), (4, RowWithId(35, 96), 1, 8)),
            Db1Section(92, 272, [1], (4, empty, 1, 8)),
            Db1Section(16, 60, [1], (4, Link(1, 86, 20, 31), 1, 8), (4, Link(2, 86, 20, 30), 1, 8),
                (4, Link(3, 86, 20, 32), 1, 8), (4, Link(4, 86, 21, 33), 1, 8), (4, Link(5, 86, 20, 34), 1, 8),
                (4, Link(6, 86, 20, 35), 1, 8), (4, Link(7, 86, 21, 35), 1, 8),
                (4, Link(8, 87, 31, 11), 1, 8), (4, Link(9, 87, 31, 10), 1, 8), (4, Link(10, 87, 31, 11), 1, 8),
                (4, Link(11, 87, 32, 10), 1, 8), (4, Link(12, 87, 31, 12), 1, 8), (4, Link(13, 87, 31, 99), 1, 8),
                (12, Link(14, 87, 30, 11), 1, 4)));

        var scenarios = doc.ReadTaskScenarios();
        Assert.Equal([31, 32, 30], scenarios.Select(scenario => scenario.Id));
        Assert.Equal(["Erection", null, "Préparation"], scenarios.Select(scenario => scenario.Name));
        Assert.Equal([11, 10], scenarios[0].TaskIds);
        Assert.Equal([10], scenarios[1].TaskIds);
        Assert.Empty(scenarios[2].TaskIds);

        var model = doc.ReadModel();
        Assert.Same(model.TaskScenarios, model.TaskScenarios);
        Assert.Equal(scenarios.Select(scenario => scenario.Id), model.TaskScenarios.Select(scenario => scenario.Id));
        Assert.Null(model.Tasks[0].ScenarioId);
        Assert.Equal(31, model.Tasks[1].ScenarioId);
        Assert.Equal("Erection", model.Tasks[1].ScenarioName);
    }

    [Fact]
    public void ReadsScenarioNameAttributeIndependentlyOfMembership()
    {
        byte[] scenario = RowWithId(30, 96);
        Ascii("Current name").CopyTo(scenario, 4);
        byte[] savedName = TaskTextValue(50, "SCENARIO_UDANAME", "");
        Encoding.UTF8.GetBytes("Имя сценария").CopyTo(savedName, 29);
        var doc = OpenUtf8(
            Db1Section(87, 332, [1], (4, Task(10, "Linked"), 1, 8), (4, Task(11, "Unlinked"), 1, 8),
                (4, Task(12, "Conflicting"), 1, 8), (4, Task(13, "Empty attribute"), 1, 8)),
            Db1Section(91, 224, [1], (4, Definition(20, 4), 1, 8)),
            Db1Section(92, 96, [1], (4, scenario, 1, 8)),
            Db1Section(16, 60, [1], (4, Link(1, 86, 20, 30), 1, 8), (4, Link(2, 87, 30, 10), 1, 8)),
            Db1Section(39, 24, [1], (4, Assignment(1, 50, 10), 1, 8), (4, Assignment(2, 50, 11), 1, 8),
                (4, Assignment(3, 50, 12), 1, 8), (4, Assignment(4, 51, 12), 1, 8),
                (4, Assignment(5, 52, 13), 1, 8)),
            Db1Section(49, 120, [1], (4, savedName, 1, 8),
                (4, TaskTextValue(51, "SCENARIO_UDANAME", "Conflicting name"), 1, 8),
                (4, TaskTextValue(52, "SCENARIO_UDANAME", ""), 1, 8)));

        var tasks = doc.ReadTasks();
        Assert.Equal(new[] { "Имя сценария", "Имя сценария", null, null },
            tasks.Select(task => task.ScenarioNameAttribute));
        Assert.Equal("Current name", tasks[0].ScenarioName);
        Assert.Null(tasks[1].ScenarioName);

        var model = doc.ReadModel();
        Assert.Equal(tasks.Select(task => task.ScenarioNameAttribute), model.Tasks.Select(task => task.ScenarioNameAttribute));
        using var json = JsonDocument.Parse(model.ToJson(indented: false, includeProjectMetadata: true));
        var exported = json.RootElement.GetProperty("planning").GetProperty("tasks");
        Assert.Equal("Имя сценария", exported[1].GetProperty("scenarioNameAttribute").GetString());
        Assert.False(exported[1].TryGetProperty("scenarioId", out _));
        Assert.False(exported[2].TryGetProperty("scenarioNameAttribute", out _));
    }

    [Fact]
    public void ExportsScenarioMetadataWhenNoTasksHaveBeenSaved()
    {
        byte[] row = RowWithId(30, 96);
        Ascii("Empty scenario").CopyTo(row, 4);
        var doc = Open(
            Db1Section(91, 224, [1], (4, Definition(20, 4), 1, 8)),
            Db1Section(92, 96, [1], (4, row, 1, 8)),
            Db1Section(16, 60, [1], (4, Link(1, 86, 20, 30), 1, 8)));
        Assert.Empty(doc.ReadTasks());
        Assert.Empty(Open().ReadTaskScenarios());

        var model = doc.ReadModel();
        using var ordinary = JsonDocument.Parse(model.ToJson());
        Assert.False(ordinary.RootElement.TryGetProperty("planning", out _));
        using var metadata = JsonDocument.Parse(model.ToJson(indented: false, includeProjectMetadata: true));
        var planning = metadata.RootElement.GetProperty("planning");
        Assert.Empty(planning.GetProperty("tasks").EnumerateArray());
        var scenario = Assert.Single(planning.GetProperty("scenarios").EnumerateArray());
        Assert.Equal(30, scenario.GetProperty("id").GetInt32());
        Assert.Equal("Empty scenario", scenario.GetProperty("name").GetString());
        Assert.Empty(scenario.GetProperty("taskIds").EnumerateArray());
        Assert.False(scenario.TryGetProperty("row", out _));
    }

    [Fact]
    public void ReadsSavedObjectDatesUsingTheTasksConfiguredAttributes()
    {
        var doc = Open(
            Db1Section(87, 332, [1], (4, Task(10, "Parent", plannedStart: 9), 1, 8), (4, Task(11, "Child"), 1, 8)),
            Db1Section(16, 60, [1], (4, Link(1, 80, 10, 22), 1, 8), (4, Link(2, 80, 10, 21), 1, 8),
                (4, Link(3, 80, 10, 22), 1, 8), (4, Link(4, 80, 10, 11), 1, 8),
                (4, Link(5, 80, 10, 23), 1, 8), (12, Link(6, 80, 10, 24), 1, 8), (4, Link(7, 80, 10, 11), 1, 8)),
            Db1Section(39, 24, [1], (4, Assignment(1, 70, 10), 1, 8)),
            Db1Section(49, 120, [1], (4, TaskTextValue(70, "TASK_WORKTYPE", "erect"), 1, 8)),
            Db1Section(38, 24, [1],
                (4, Assignment(1, 80, 21), 1, 8), (4, Assignment(2, 81, 21), 1, 8),
                (4, Assignment(3, 82, 21), 1, 8), (4, Assignment(4, 83, 21), 1, 8),
                (4, Assignment(5, 84, 21), 1, 8), (4, Assignment(6, 85, 21), 1, 8),
                (4, Assignment(7, 83, 22), 1, 8), (4, Assignment(8, 83, 22), 1, 8),
                (4, Assignment(9, 86, 22), 1, 8), (4, Assignment(10, 87, 22), 1, 8),
                (4, Assignment(11, 81, 23), 1, 8), (4, Assignment(12, 88, 23), 1, 8),
                (4, Assignment(13, 80, 11), 1, 8), (4, Assignment(14, 80, 24), 1, 8)),
            Db1Section(48, 44, [1],
                (4, TaskNumberValue(80, "ERECT_START", 123, type: 0), 1, 8),
                (4, TaskNumberValue(81, "ERECT_END", 0, type: 0), 1, 8),
                (4, TaskNumberValue(82, "REAL_START", 150, type: 1), 1, 8),
                (4, TaskNumberValue(83, "REAL_END", 2_200_000_000, type: 0), 1, 8),
                (12, TaskNumberValue(84, "ERECT_START", 7, type: 0), 1, 8),
                (4, TaskNumberValue(85, "PLANNED_END_E", 246, type: 0), 1, 8),
                (4, TaskNumberValue(86, "ERECT_START", 150, type: 0), 1, 8),
                (4, TaskNumberValue(87, "ERECT_START", 151, type: 0), 1, 8),
                (4, TaskNumberValue(88, "ERECT_START", 12.5, type: 0), 1, 8)));
        using var catalog = new MemoryStream(Encoding.UTF8.GetBytes("""
            <WorktypesList>
              <Worktype id="erect" name="Erect">
                <UdaNameForPlanned>ERECT_START</UdaNameForPlanned>
                <UdaNameForPlannedEnd>ERECT_END</UdaNameForPlannedEnd>
                <UdaNameForActual>REAL_START</UdaNameForActual>
                <UdaNameForActualEnd>REAL_END</UdaNameForActualEnd>
              </Worktype>
            </WorktypesList>
            """));
        var workTypes = TaskWorkTypeCatalog.Read(catalog);

        var model = doc.ReadModel();
        Assert.Equal([22, 21, 22, 11, 23, 11], model.Tasks[0].MemberIds);
        Assert.Equal([11], model.GetTaskMembers(10).ChildTaskIds);
        Assert.Equal([22, 21, 23], model.GetTaskMembers(10).AssignedObjectIds);
        Assert.Empty(model.GetTaskMembers(99).ChildTaskIds);
        Assert.Empty(model.GetTaskMembers(99).AssignedObjectIds);
        var actualEnd = DateTimeOffset.FromUnixTimeSeconds(2_200_000_000);
        Assert.Equal([
            new Db1TaskObjectDates(22, null, null, null, actualEnd),
            new Db1TaskObjectDates(21, DateTimeOffset.FromUnixTimeSeconds(123), null, null, actualEnd),
        ], model.GetTaskObjectDates(10, workTypes));
        Assert.Empty(model.GetTaskObjectDates(11, workTypes));
        Assert.Empty(model.GetTaskObjectDates(99, workTypes));
    }

    [Fact]
    public void ExportsPlanningMetadataWithSavedIdentityDatesAndRelationships()
    {
        var guid = new Guid("12345678-9abc-def0-1234-56789abcdef0");
        var task = Task(10, "Parent", plannedStart: 120, plannedEnd: 360, actualStart: 180);
        Put(task, 264, 25);
        var dependency = RowWithId(40, 36);
        Put(dependency, 4, 81);
        Put(dependency, 8, 10);
        Put(dependency, 12, 99);
        Put(dependency, 16, 12);
        Put(dependency, 20, -3);
        var workType = RowWithId(50, 276);
        Put(workType, 4, 83);
        Ascii("Example work").CopyTo(workType, 8);
        var doc = Open(
            Db1Section(1, 72, [1], (4, [.. Le32(10), .. new byte[8], .. guid.ToByteArray(bigEndian: true),
                .. Le32(80), .. new byte[40]], 1, 8)),
            Db1Section(16, 60, [1], (4, Link(1, 80, 10, 22), 1, 8), (4, Link(2, 80, 10, 11), 1, 8)),
            Db1Section(38, 24, [1], (4, Assignment(3, 61, 10), 1, 8), (4, Assignment(4, 62, 10), 1, 8)),
            Db1Section(39, 24, [1], (4, Assignment(5, 63, 10), 1, 8), (4, Assignment(6, 64, 10), 1, 8)),
            Db1Section(48, 44, [1], (4, TaskNumberValue(61, "TaskRowIndex", 0, type: 0), 1, 8),
                (4, TaskNumberValue(62, "ACT_P_WORK", 1.5), 1, 8)),
            Db1Section(49, 120, [1], (4, TaskTextValue(63, "EXTERNAL_IDS", "MSP:008;PP:cut"), 1, 8),
                (4, TaskTextValue(64, "TASK_IS_LOCKED", "False"), 1, 8)),
            Db1Section(87, 332, [1], (4, Task(11, "Child"), 1, 8), (4, task, 1, 8)),
            Db1Section(88, 36, [1], (4, dependency, 1, 8)),
            Db1Section(90, 276, [1], (4, workType, 1, 8)));
        var model = doc.ReadModel();

        using var ordinary = JsonDocument.Parse(model.ToJson());
        Assert.False(ordinary.RootElement.TryGetProperty("planning", out _));
        using var metadata = JsonDocument.Parse(model.ToJson(indented: false, includeProjectMetadata: true));
        var planning = metadata.RootElement.GetProperty("planning");
        var exported = planning.GetProperty("tasks").EnumerateArray().ToArray();
        Assert.Equal([11, 10], exported.Select(item => item.GetProperty("id").GetInt32()));
        Assert.False(exported[0].TryGetProperty("objectGuid", out _));
        Assert.False(exported[0].TryGetProperty("plannedStart", out _));
        var parent = exported[1];
        Assert.Equal(guid, parent.GetProperty("objectGuid").GetGuid());
        Assert.Equal([22, 11], parent.GetProperty("memberIds").EnumerateArray().Select(id => id.GetInt32()));
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(120), parent.GetProperty("plannedStart").GetDateTimeOffset());
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(180), parent.GetProperty("actualStart").GetDateTimeOffset());
        Assert.Equal(25, parent.GetProperty("completionPercentage").GetInt32());
        Assert.Equal(0, parent.GetProperty("scheduleRowIndex").GetInt32());
        Assert.False(parent.GetProperty("isScheduleLocked").GetBoolean());
        Assert.Equal(1.5, parent.GetProperty("actualPartsWorkHours").GetDouble());
        Assert.Equal("MSP:008;PP:cut", parent.GetProperty("externalIdText").GetString());
        var external = Assert.Single(parent.GetProperty("externalIds").EnumerateArray());
        Assert.Equal("MSP", external.GetProperty("systemCode").GetString());
        Assert.Equal("008", external.GetProperty("id").GetString());
        Assert.False(parent.TryGetProperty("row", out _));
        var link = Assert.Single(planning.GetProperty("dependencies").EnumerateArray());
        Assert.Equal(10, link.GetProperty("primaryTaskId").GetInt32());
        Assert.Equal(99, link.GetProperty("secondaryTaskId").GetInt32());
        Assert.Equal(12, link.GetProperty("type").GetInt32());
        Assert.Equal(-3, link.GetProperty("lagHours").GetInt32());
        Assert.Equal("Example work", Assert.Single(planning.GetProperty("workTypes").EnumerateArray())
            .GetProperty("name").GetString());
    }

    [Fact]
    public void ResolvesTaskGuidOnlyFromTheUniqueActiveTaskObject()
    {
        var guid = new Guid("12345678-9abc-def0-1234-56789abcdef0");
        var other = new Guid("00000000-0000-0000-0000-000000000001");
        var doc = Open(
            Db1Section(87, 332, [1], (4, Task(10, "Valid"), 1, 8), (4, Task(11, "Missing"), 1, 8),
                (4, Task(12, "Wrong type"), 1, 8), (4, Task(13, "Wrong subtype"), 1, 8),
                (4, Task(14, "Empty GUID"), 1, 8), (4, Task(15, "Duplicate ID"), 1, 8)),
            Db1Section(1, 72, [1], (12, TaskObject(10, other), 1, 4), (4, TaskObject(10, guid), 4, 8),
                (4, TaskObject(12, other, type: 81), 1, 8), (4, TaskObject(13, other, subtype: 1), 1, 8),
                (4, TaskObject(14, Guid.Empty), 1, 8), (4, TaskObject(15, guid), 1, 8),
                (4, TaskObject(15, other, type: 81), 1, 8), (4, TaskObject(90, other), 1, 8)));

        var tasks = doc.ReadTasks();
        Assert.Equal<Guid?>([guid, null, null, null, null, null], tasks.Select(task => task.ObjectGuid));
        Assert.Equal(tasks.Select(task => task.ObjectGuid), doc.ReadModel().Tasks.Select(task => task.ObjectGuid));

        static byte[] TaskObject(int id, Guid guid, int type = 80, int subtype = 0) =>
            [.. Le32(id), .. new byte[8], .. guid.ToByteArray(bigEndian: true), .. Le32(type),
                .. Le32(subtype), .. new byte[36]];
    }

    [Fact]
    public void PreservesExternalIdTextAndReturnsCompleteIdentitiesInOrder()
    {
        const string ids = "MSP:00012;PP:P6:alpha;CUSTOM:A;MSP:34;:missing;PP:;MSP:34;PP:cut";
        var doc = Open(
            Db1Section(87, 332, [1], (4, Task(10, "Known"), 1, 8), (4, Task(11, "Missing"), 1, 8),
                (4, Task(12, "Conflicting"), 1, 8)),
            Db1Section(39, 24, [1], (4, Assignment(1, 51, 10), 1, 8), (4, Assignment(2, 52, 10), 1, 8),
                (4, Assignment(3, 53, 12), 1, 8), (4, Assignment(4, 54, 12), 1, 8)),
            Db1Section(49, 120, [1], (4, TaskTextValue(51, "EXTERNAL_IDS", ids), 1, 8),
                (4, TaskTextValue(52, "TM_ACTIVITYCODE", "ACT-42"), 1, 8),
                (4, TaskTextValue(53, "EXTERNAL_IDS", "MSP:42;"), 1, 8),
                (4, TaskTextValue(54, "EXTERNAL_IDS", "MSP:43;"), 1, 8)));

        foreach (var tasks in new[] { doc.ReadTasks(), doc.ReadModel().Tasks })
        {
            Assert.Equal(ids, tasks[0].ExternalIdText);
            Assert.Equal("ACT-42", tasks[0].ActivityCode);
            Assert.Equal(
                [new("MSP", "00012"), new("PP", "P6:alpha"), new("CUSTOM", "A"), new("MSP", "34"), new("MSP", "34")],
                tasks[0].ExternalIds);
            Assert.Null(tasks[1].ActivityCode);
            Assert.All(tasks.Skip(1), task =>
            {
                Assert.Null(task.ExternalIdText);
                Assert.Empty(task.ExternalIds);
            });
        }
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

    [Fact]
    public void ReadsCodesFromActiveStringAssignmentsByFatherId()
    {
        var doc = Open(
            Db1Section(87, 332, [1],
                (4, Task(10, "Resolved"), 1, 8), (4, Task(11, "Conflicting"), 1, 8),
                (4, Task(12, "Duplicate definition"), 1, 8), (4, Task(13, "Deleted"), 1, 8)),
            Db1Section(39, 24, [1],
                (4, Assignment(30, 51, 10), 1, 8), (12, Assignment(31, 52, 10), 1, 8),
                (4, Assignment(32, 53, 10), 1, 8), (4, Assignment(33, 54, 10), 1, 8),
                (4, Assignment(34, 51, 11), 1, 8), (4, Assignment(35, 52, 11), 1, 8),
                (4, Assignment(36, 55, 12), 1, 8), (4, Assignment(37, 56, 13), 1, 8)),
            Db1Section(49, 120, [1],
                (4, Value(51, "TASK_WORKTYPE", "Work10"), 1, 8),
                (4, Value(52, "TASK_WORKTYPE", "Work11"), 1, 8),
                (4, Value(53, "TASK_WORKTYPE_OTHER", "Wrong attribute"), 1, 8),
                (4, Value(54, "TASK_WORKTYPE", "Wrong type", type: 1), 1, 8),
                (4, Value(55, "TASK_WORKTYPE", "Duplicate one"), 1, 8),
                (4, Value(55, "TASK_WORKTYPE", "Duplicate two"), 1, 8),
                (12, Value(56, "TASK_WORKTYPE", "Deleted definition"), 1, 8)));

        Assert.Equal(["Work10", null, null, null], doc.ReadTasks().Select(task => task.WorkTypeCode));
        Assert.Equal("Work10", doc.ReadModel().Tasks[0].WorkTypeCode);

        static byte[] Assignment(int id, int value, int father) =>
            [.. Le32(id), .. Le32(value), .. Le32(father), .. Le32(11), .. new byte[8]];

        static byte[] Value(int id, string name, string code, int type = 2)
        {
            byte[] row = RowWithId(id, 120);
            Put(row, 4, type);
            Encoding.ASCII.GetBytes(name).CopyTo(row, 8);
            Encoding.ASCII.GetBytes(code).CopyTo(row, 29);
            return row;
        }
    }

    [Fact]
    public void ReadsWorkTypeObjectsInFileOrderAndBoundsTheName()
    {
        string name = new('x', 60);
        var guid = new Guid("ac135f77-9389-413f-886f-d609032e281d");
        var doc = Open(
            Db1Section(90, 276, [1], (4, WorkType(20, name), 1, 8), (4, WorkType(10, "Second"), 4, 8),
                (4, WorkType(30, "Duplicate"), 4, 8), (4, WorkType(30, "Duplicate"), 4, 8),
                (12, WorkType(40, "Deleted"), 1, 8), (4, WorkType(50, "Wrong class", 84), 1, 8)),
            Db1Section(1, 72, [1], (4, Object(20, 83, guid), 1, 8), (4, Object(10, 80, guid), 1, 8)));

        var workTypes = doc.ReadTaskWorkTypes();
        Assert.Equal([20, 10], workTypes.Select(item => item.Id));
        Assert.Equal(name, workTypes[0].Name);
        Assert.Equal(guid, workTypes[0].ObjectGuid);
        Assert.Null(workTypes[1].ObjectGuid);
        Assert.Equal(workTypes, doc.ReadModel().TaskWorkTypes);
        Assert.Empty(Open().ReadTaskWorkTypes());

        static byte[] WorkType(int id, string name, int type = 83)
        {
            byte[] row = RowWithId(id, 276);
            Put(row, 4, type);
            Encoding.ASCII.GetBytes(name).CopyTo(row, 8);
            row[68] = (byte)'!';
            return row;
        }

        static byte[] Object(int id, int type, Guid guid) =>
            [.. Le32(id), .. new byte[8], .. guid.ToByteArray(bigEndian: true), .. Le32(type), .. new byte[40]];
    }

    [Fact]
    public void ReportsInvalidWorkTypeNamesAtTheirPayloadOffset()
    {
        var body = RowWithId(51, 276);
        Put(body, 4, 83);
        body[8] = 0xff;
        var doc = OpenUtf8(Db1Section(90, 276, [1], (4, body, 1, 8)));
        var row = Assert.Single(doc.ReadTables().Single(section => section.Key == 90).Rows);

        var error = Assert.Throws<InvalidDataException>(() => doc.ReadTaskWorkTypes());
        Assert.Equal(row.Offset + 1 + 8, error.Data["Offset"]);
    }

    [Theory]
    [InlineData(10, true)]
    [InlineData(11, false)]
    [InlineData(12, false)]
    public void ReportsInvalidWorkTypeCodesOnlyForResolvedTasks(int father, bool reportsError)
    {
        var value = RowWithId(51, 120);
        Put(value, 4, 2);
        "TASK_WORKTYPE"u8.CopyTo(value.AsSpan(8));
        value[29] = 0xff;
        var other = Task(12, "Wrong class");
        Put(other, 4, 82);
        byte[] link = [.. Le32(31), .. Le32(51), .. Le32(father), .. new byte[12]];
        var doc = OpenUtf8(
            Db1Section(87, 332, [1], (4, Task(10, "Valid"), 1, 8),
                (4, Task(11, "Duplicate"), 1, 8), (4, Task(11, "Duplicate"), 1, 8), (4, other, 1, 8)),
            Db1Section(39, 24, [1], (4, link, 1, 8)),
            Db1Section(49, 120, [1], (4, value, 1, 8)));
        if (reportsError)
        {
            var row = Assert.Single(doc.ReadTables().Single(section => section.Key == 49).Rows);
            var error = Assert.Throws<InvalidDataException>(() => doc.ReadTasks());
            Assert.Equal(row.Offset + 1 + 29, error.Data["Offset"]);
        }
        else
        {
            Assert.Null(Assert.Single(doc.ReadTasks()).WorkTypeCode);
        }
    }

    [Fact]
    public void ReadsWorkAmountsAndTheTaskManagersSavedWorkValues()
    {
        var task = Task(10, "Task");
        BinaryPrimitives.WriteDoubleLittleEndian(task.AsSpan(304), 1234.5);
        BinaryPrimitives.WriteDoubleLittleEndian(task.AsSpan(312), 987.25);
        var doc = Open(
            Db1Section(87, 332, [1], (4, task, 1, 8)),
            Db1Section(39, 24, [1], (4, Assignment(1, 51, 10), 1, 8)),
            Db1Section(49, 120, [1], (4, TaskTextValue(51, "TASKTYPE_UDANAME", "Saved concrete work"), 1, 8)),
            Db1Section(38, 24, [1], (4, Assignment(2, 61, 10), 1, 8),
                (4, Assignment(3, 62, 10), 1, 8), (4, Assignment(4, 63, 10), 1, 8),
                (12, Assignment(5, 64, 10), 1, 8), (4, Assignment(6, 64, 99), 1, 8)),
            Db1Section(48, 44, [1], (4, TaskNumberValue(61, "QUANTITY", 50), 1, 8),
                (4, TaskNumberValue(62, "CONSUMPTION_RATE", 8), 1, 8),
                (4, TaskNumberValue(63, "PLAN_WORK", 6.25), 1, 8),
                (4, TaskNumberValue(64, "CONSUMPTION_RATE", 4.75), 1, 8)));

        var decoded = Assert.Single(doc.ReadTasks());
        Assert.Equal("Saved concrete work", decoded.WorkTypeName);
        Assert.Null(decoded.WorkTypeCode);
        Assert.Equal(1234.5, decoded.PlannedWorkAmount);
        Assert.Equal(987.25, decoded.ActualWorkAmount);
        Assert.Equal(50, decoded.WorkQuantity);
        Assert.Equal(8, decoded.PlannedProductionRate);
        Assert.Equal(6.25, decoded.PlannedWorkDuration);
        var modelTask = Assert.Single(doc.ReadModel().Tasks);
        Assert.Equal(decoded.PlannedWorkAmount, modelTask.PlannedWorkAmount);
        Assert.Equal(decoded.ActualWorkAmount, modelTask.ActualWorkAmount);
        Assert.Equal(decoded.WorkTypeName, modelTask.WorkTypeName);
        Assert.Equal(decoded.WorkQuantity, modelTask.WorkQuantity);
        Assert.Equal(decoded.PlannedProductionRate, modelTask.PlannedProductionRate);
        Assert.Equal(decoded.PlannedWorkDuration, modelTask.PlannedWorkDuration);
    }

    [Fact]
    public void LeavesConflictingTrackingAndScheduleAttributesUnresolved()
    {
        var doc = Open(
            Db1Section(87, 332, [1], (4, Task(10, "Task"), 1, 8)),
            Db1Section(39, 24, [1], (4, Assignment(1, 51, 10), 1, 8), (4, Assignment(2, 52, 10), 1, 8),
                (4, Assignment(3, 53, 10), 1, 8), (4, Assignment(4, 54, 10), 1, 8)),
            Db1Section(49, 120, [1],
                (4, TaskTextValue(51, "TRACKING_MODE", "Automatic"), 1, 8),
                (4, TaskTextValue(52, "TRACKING_MODE", "LinkedToObjects"), 1, 8),
                (4, TaskTextValue(53, "TM_PERCENT_AUTO", "true"), 1, 8),
                (4, TaskTextValue(54, "TASK_IS_LOCKED", "False"), 1, 8),
                (4, TaskTextValue(54, "TASK_IS_LOCKED", "True"), 1, 8)),
            Db1Section(38, 24, [1], (4, Assignment(5, 55, 10), 1, 8)),
            Db1Section(48, 44, [1], (4, TaskNumberValue(55, "DEP_BEHAVIOUR", 1, type: 1), 1, 8)));

        var task = Assert.Single(doc.ReadTasks());
        Assert.Null(task.TrackingMode);
        Assert.True(task.LegacyAutomaticCompletion);
        Assert.Null(task.IsScheduleLocked);
        Assert.Null(task.DependencyBehavior);
    }

    [Theory]
    [InlineData("Automatic", "true", "FALSE", "true", 0.0, Db1TaskTrackingMode.Automatic, true, false, true,
        Db1TaskDependencyBehavior.ForwardOnly)]
    [InlineData("Manual", "False", "true", "false", 1.0, Db1TaskTrackingMode.Manual, false, true, false,
        Db1TaskDependencyBehavior.ForwardAndBackward)]
    [InlineData("LinkedToObjects", null, null, null, null, Db1TaskTrackingMode.LinkedToObjects, null, null, null, null)]
    [InlineData("automatic", "1", "yes", "locked", 1.5, null, null, null, null, null)]
    [InlineData(null, "true", null, null, null, null, true, null, null, null)]
    public void ReadsIndependentSavedTrackingAndScheduleAttributes(string? mode, string? legacy,
        string? fixedEnd, string? locked, double? dependency, Db1TaskTrackingMode? expectedMode,
        bool? expectedLegacy, bool? expectedFixedEnd, bool? expectedLocked, Db1TaskDependencyBehavior? expectedDependency)
    {
        var text = new List<(byte Marker, byte[] Body, int A, int B)>();
        var links = new List<(byte Marker, byte[] Body, int A, int B)>();
        foreach (var (key, value) in new[]
                 {
                     ("TRACKING_MODE", mode), ("TM_PERCENT_AUTO", legacy),
                     ("SCHEDULING_MODE", fixedEnd), ("TASK_IS_LOCKED", locked),
                 })
        {
            if (value is null) continue;
            int id = text.Count + 51;
            text.Add((4, TaskTextValue(id, key, value), 1, 8));
            links.Add((4, Assignment(id - 50, id, 10), 1, 8));
        }
        var sections = new List<byte[]>
        {
            Db1Section(87, 332, [1], (4, Task(10, "Task"), 1, 8)),
            Db1Section(39, 24, [1], links.ToArray()),
            Db1Section(49, 120, [1], text.ToArray()),
        };
        if (dependency is double number)
        {
            sections.Add(Db1Section(38, 24, [1], (4, Assignment(5, 55, 10), 1, 8)));
            sections.Add(Db1Section(48, 44, [1], (4, TaskNumberValue(55, "DEP_BEHAVIOUR", number, type: 0), 1, 8)));
        }

        var doc = Open(sections.ToArray());
        foreach (var task in new[] { Assert.Single(doc.ReadTasks()), Assert.Single(doc.ReadModel().Tasks) })
        {
            Assert.Equal(expectedMode, task.TrackingMode);
            Assert.Equal(expectedLegacy, task.LegacyAutomaticCompletion);
            Assert.Equal(expectedFixedEnd, task.HasFixedScheduleEnd);
            Assert.Equal(expectedLocked, task.IsScheduleLocked);
            Assert.Equal(expectedDependency, task.DependencyBehavior);
        }
    }

    [Fact]
    public void ReadsSavedPartWorkHoursAndWorkloadsSeparatelyFromTaskTracking()
    {
        var doc = Open(
            Db1Section(87, 332, [1], (4, Task(10, "Tracked"), 1, 8), (4, Task(11, "Unresolved"), 1, 8)),
            Db1Section(38, 24, [1],
                (4, Assignment(1, 51, 10), 1, 8), (4, Assignment(2, 52, 10), 1, 8),
                (4, Assignment(3, 53, 10), 1, 8), (4, Assignment(4, 54, 10), 1, 8),
                (4, Assignment(5, 55, 10), 1, 8), (4, Assignment(6, 56, 10), 1, 8),
                (4, Assignment(7, 57, 11), 1, 8), (4, Assignment(8, 58, 11), 1, 8),
                (4, Assignment(9, 59, 11), 1, 8), (4, Assignment(10, 60, 11), 1, 8)),
            Db1Section(48, 44, [1],
                (4, TaskNumberValue(51, "ACT_CONSUMP_RATE", 3.25), 1, 8),
                (4, TaskNumberValue(52, "AC_COMP_WORKLOAD", 16.25), 1, 8),
                (4, TaskNumberValue(53, "PLAN_P_WORK", 12.5), 1, 8),
                (4, TaskNumberValue(54, "ACT_P_WORK", 7.75), 1, 8),
                (4, TaskNumberValue(55, "PLAN_P_WORKLOAD", 28), 1, 8),
                (4, TaskNumberValue(56, "ACT_P_WORKLOAD", 0), 1, 8),
                (4, TaskNumberValue(57, "ACT_CONSUMP_RATE", 10, type: 0), 1, 8),
                (4, TaskNumberValue(58, "PLAN_P_WORKLOAD", double.NaN), 1, 8),
                (4, TaskNumberValue(59, "ACT_P_WORK", 24), 1, 8),
                (4, TaskNumberValue(60, "ACT_P_WORK", 26), 1, 8)));

        var tasks = doc.ReadTasks();
        Assert.Equal<double?>([3.25, 16.25, 12.5, 7.75, 28, 0], WorkValues(tasks[0]));
        Assert.All(WorkValues(tasks[1]), value => Assert.Null(value));
        Assert.Equal(tasks.SelectMany(WorkValues), doc.ReadModel().Tasks.SelectMany(WorkValues));

        static double?[] WorkValues(Db1Task task) =>
            [task.ActualProductionRate, task.ActualCompletedWorkload, task.PlannedPartsWorkHours,
                task.ActualPartsWorkHours, task.PlannedPartsWorkload, task.CompletedPartsWorkload];
    }

    [Fact]
    public void LeavesAmbiguousAndNonFiniteWorkValuesUnresolved()
    {
        var task = Task(10, "Task");
        BinaryPrimitives.WriteDoubleLittleEndian(task.AsSpan(304), double.NaN);
        var doc = Open(
            Db1Section(87, 332, [1], (4, task, 1, 8)),
            Db1Section(38, 24, [1], (4, Assignment(4, 62, 10), 1, 8),
                (4, Assignment(5, 61, 10), 1, 8), (4, Assignment(6, 63, 10), 1, 8),
                (4, Assignment(7, 64, 10), 1, 8), (4, Assignment(8, 65, 10), 1, 8),
                (4, Assignment(9, 66, 10), 1, 8)),
            Db1Section(48, 44, [1], (4, TaskNumberValue(61, "CONSUMPTION_RATE", 8), 1, 8),
                (4, TaskNumberValue(62, "CONSUMPTION_RATE", 4.75), 1, 8),
                (4, TaskNumberValue(63, "CONSUMPTION_RATE", 8), 1, 8),
                (4, TaskNumberValue(64, "QUANTITY", double.PositiveInfinity), 1, 8),
                (4, TaskNumberValue(65, "PLAN_WORK", 3), 1, 8),
                (4, TaskNumberValue(65, "PLAN_WORK", 4), 1, 8),
                (4, TaskNumberValue(66, "PLAN_WORK", 5), 1, 8)));

        var decoded = Assert.Single(doc.ReadTasks());
        Assert.Null(decoded.PlannedWorkAmount);
        Assert.Equal(0, decoded.ActualWorkAmount);
        Assert.Null(decoded.WorkQuantity);
        Assert.Null(decoded.PlannedProductionRate);
        Assert.Null(decoded.PlannedWorkDuration);
    }

    [Fact]
    public void ReadsTextThroughThePoolAndKeepsTheSavedFlagsIndependent()
    {
        const string url = "https://example.invalid/1234é/finish";
        byte[] urlBytes = Encoding.UTF8.GetBytes(url);
        var doc = OpenUtf8(
            Db1Section(87, 332, [1],
                (4, TaskWithProperties(10, description: 51, url: 52, critical: 1, local: 0), 1, 8),
                (4, TaskWithProperties(11, description: 54, url: 99, critical: 0, local: 1), 1, 8),
                (4, TaskWithProperties(12, description: 0, url: -1, critical: 2, local: -1), 1, 8)),
            Db1Section(50, 45, [1], (4, StringPoolChunk(51, 0, "Description"u8), 1, 8),
                (4, StringPoolChunk(53, 0, urlBytes.AsSpan(29)), 1, 8),
                (4, StringPoolChunk(52, 53, urlBytes.AsSpan(0, 29)), 1, 8),
                (4, StringPoolChunk(54, 0, []), 1, 8),
                (12, StringPoolChunk(99, 0, "Deleted URL"u8), 1, 8)));

        var tasks = doc.ReadTasks();
        Assert.Collection(tasks,
            task => Assert.Equal(("Description", url, (bool?)true, (bool?)false), Properties(task)),
            task => Assert.Equal((string.Empty, null, (bool?)false, (bool?)true), Properties(task)),
            task => Assert.Equal((null, null, null, null), Properties(task)));
        Assert.Equal(tasks.Select(Properties), doc.ReadModel().Tasks.Select(Properties));

        static (string?, string?, bool?, bool?) Properties(Db1Task task) =>
            (task.Description, task.Url, task.IsCritical, task.IsLocal);
    }

    [Theory]
    [InlineData(51, "Cycle")]
    [InlineData(53, "Missing")]
    public void BrokenReferencedTextNamesThePoolLinkField(int next, string message)
    {
        var doc = Open(
            Db1Section(87, 332, [1], (4, TaskWithProperties(10, description: 51), 1, 8)),
            Db1Section(50, 45, [1], (4, StringPoolChunk(51, next, "First"u8), 1, 8)));
        long field = Assert.Single(doc.ReadTables().Single(table => table.Key == 50).Rows).Offset + 5;
        var error = Assert.Throws<InvalidDataException>(() => doc.ReadTasks());
        Assert.Contains(message, error.Message);
        Assert.Equal(field, error.Data["Offset"]);
    }

    [Fact]
    public void RejectsAmbiguousChunksOnlyInTheReferencedText()
    {
        var pool = Db1Section(50, 45, [1],
            (4, StringPoolChunk(51, 52, "First"u8), 1, 8),
            (4, StringPoolChunk(52, 0, "Second"u8), 1, 8),
            (4, StringPoolChunk(52, 0, "Ambiguous"u8), 1, 8),
            (4, StringPoolChunk(53, 0, "Separate"u8), 1, 8));
        var ambiguous = Open(Db1Section(87, 332, [1], (4, TaskWithProperties(10, description: 51), 1, 8)), pool);
        Assert.Contains("duplicate active string pool chunk ID",
            Assert.Throws<InvalidDataException>(() => ambiguous.ReadTasks()).Message);
        var separate = Open(Db1Section(87, 332, [1], (4, TaskWithProperties(10, description: 53), 1, 8)), pool);
        Assert.Equal("Separate", Assert.Single(separate.ReadTasks()).Description);
    }

    [Fact]
    public void ReadsTheSavedContractorAssignmentIndependentlyOfWorkTypesAndCatalogs()
    {
        var name = TaskTextValue(61, "CONTRACTOR_UDANAME", "");
        Encoding.UTF8.GetBytes("Подрядчик").CopyTo(name, 29);
        var doc = OpenUtf8(
            Db1Section(87, 332, [1], (4, Task(10, "Assigned"), 1, 8), (4, Task(11, "Without contractor"), 1, 8),
                (4, Task(12, "Conflicting names"), 1, 8)),
            Db1Section(39, 24, [1], (4, Assignment(1, 60, 10), 1, 8), (4, Assignment(2, 61, 10), 1, 8),
                (4, Assignment(3, 62, 10), 1, 8), (12, Assignment(4, 60, 11), 1, 8),
                (4, Assignment(5, 60, 12), 1, 8), (4, Assignment(6, 61, 12), 1, 8),
                (4, Assignment(7, 63, 12), 1, 8)),
            Db1Section(49, 120, [1], (4, TaskTextValue(60, "TASK_CONTRACTOR", "Contractor11"), 1, 8),
                (4, name, 1, 8), (4, TaskTextValue(62, "TASK_WORKTYPE", "Work32"), 1, 8),
                (4, TaskTextValue(63, "CONTRACTOR_UDANAME", "Another name"), 1, 8)));

        var tasks = doc.ReadTasks();
        Assert.Collection(tasks,
            task => Assert.Equal(("Contractor11", "Подрядчик", "Work32"), SavedValues(task)),
            task => Assert.Equal((null, null, null), SavedValues(task)),
            task => Assert.Equal(("Contractor11", null, null), SavedValues(task)));
        Assert.Equal(tasks.Select(SavedValues), doc.ReadModel().Tasks.Select(SavedValues));

        static (string?, string?, string?) SavedValues(Db1Task task) =>
            (task.ContractorCode, task.ContractorName, task.WorkTypeCode);
    }

    private static byte[] TaskWithProperties(int id, int description, int url = 0, int critical = 0, int local = 0)
    {
        byte[] row = Task(id, "Task");
        Put(row, 268, critical);
        Put(row, 272, local);
        Put(row, 276, description);
        Put(row, 280, url);
        return row;
    }

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(0, int.MaxValue, int.MaxValue)]
    [InlineData(0, -1, null)]
    [InlineData(0, 1.5, null)]
    [InlineData(0, 2147483648d, null)]
    [InlineData(0, double.NaN, null)]
    [InlineData(1, 3, null)]
    public void ReadsOnlyValidSavedScheduleRowIndices(int type, double number, int? expected)
    {
        var doc = Open(
            Db1Section(87, 332, [1], (4, Task(11, "First in file"), 1, 8), (4, Task(10, "Second in file"), 1, 8)),
            Db1Section(38, 24, [1], (4, Assignment(1, 51, 11), 1, 8), (4, Assignment(2, 52, 10), 1, 8)),
            Db1Section(48, 44, [1], (4, TaskNumberValue(51, "TaskRowIndex", number, type), 1, 8),
                (4, TaskNumberValue(52, "TaskRowIndex", 1, 0), 1, 8)));

        var tasks = doc.ReadTasks();
        Assert.Equal([11, 10], tasks.Select(task => task.Id));
        Assert.Equal(expected, tasks[0].ScheduleRowIndex);
        Assert.Equal(1, tasks[1].ScheduleRowIndex);
        Assert.Equal(tasks.Select(task => task.ScheduleRowIndex), doc.ReadModel().Tasks.Select(task => task.ScheduleRowIndex));
    }

    private static byte[] Assignment(int id, int value, int father) =>
        [.. Le32(id), .. Le32(value), .. Le32(father), .. Le32(11), .. new byte[8]];

    private static byte[] TaskTextValue(int id, string name, string value)
    {
        byte[] row = RowWithId(id, 120);
        Put(row, 4, 2);
        Encoding.ASCII.GetBytes(name).CopyTo(row, 8);
        Encoding.ASCII.GetBytes(value).CopyTo(row, 29);
        return row;
    }

    private static byte[] TaskNumberValue(int id, string name, double value, int type = 1)
    {
        byte[] row = RowWithId(id, 44);
        Put(row, 4, type);
        BinaryPrimitives.WriteDoubleLittleEndian(row.AsSpan(8), value);
        Encoding.ASCII.GetBytes(name).CopyTo(row, 16);
        return row;
    }

    private static Db1Document OpenUtf8(params byte[][] sections) =>
        Db1Document.Create(Db1TablesPayload([Db1Section(null, 4, [1]), .. sections]),
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true));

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
