using System.Globalization;
using IOScene;

namespace TdbIO.Scene;

public static partial class TdbSceneReader
{
    private static void AddTaskSchedules(SceneDocument scene, TeklaModel model, IReadOnlyList<Db1Task> tasks,
        IReadOnlyDictionary<long, ModelObject> nativeElements, IReadOnlyDictionary<int, long> assemblies,
        IReadOnlyList<(int ObjectId, long ElementId)>? linkedElements, TaskWorkTypeCatalog? workTypes,
        bool missingReinforcementCatalog, List<SceneDiagnostic> diagnostics)
    {
        var taskIds = model.Tasks.Select(task => task.Id).ToHashSet();
        var members = tasks.SelectMany(task => task.MemberIds).Where(id => !taskIds.Contains(id)).ToHashSet();
        var attachments = TaskAttachments(scene, model, nativeElements, assemblies, linkedElements, members);
        int unresolved = 0;
        int unresolvedReinforcement = 0;
        int omittedParents = 0;
        foreach (var group in tasks.GroupBy(task => task.ScenarioId))
        {
            var schedule = new SceneSchedule
            {
                Name = group.First().ScenarioName ?? (group.Key is int id
                    ? string.Create(CultureInfo.InvariantCulture, $"Tekla scenario {id}") : "Tekla planning tasks"),
            };
            var byId = group.ToDictionary(task => task.Id);
            var parentLinks = group.SelectMany(parent => parent.MemberIds.Distinct()
                .Where(taskIds.Contains).Select(child => (Parent: parent.Id, Child: child))).ToArray();
            var parents = parentLinks.Where(link => link.Parent != link.Child && byId.ContainsKey(link.Child))
                .GroupBy(link => link.Child).Where(links => links.Count() == 1)
                .ToDictionary(links => links.Key, links => links.First().Parent);
            var children = parentLinks.Where(link => parents.TryGetValue(link.Child, out int parent) && link.Parent == parent)
                .ToLookup(link => link.Parent, link => link.Child);
            var emitted = new HashSet<int>();
            var deferred = new Queue<int>();
            int nested = 0;
            foreach (var task in InScheduleOrder(group.Where(task => !parents.ContainsKey(task.Id))))
                AddRoot(task);
            foreach (var task in group)
                if (!emitted.Contains(task.Id))
                    AddRoot(task);
            omittedParents += parentLinks.Length - nested;
            scene.Schedules.Add(schedule);

            void AddRoot(Db1Task task)
            {
                schedule.Tasks.Add(Convert(task, 1));
                while (deferred.TryDequeue(out int child))
                    if (!emitted.Contains(child))
                        schedule.Tasks.Add(Convert(byId[child], 1));
            }

            SceneTask Convert(Db1Task task, int depth)
            {
                emitted.Add(task.Id);
                var elementIds = new SortedSet<long>();
                foreach (int member in task.MemberIds.Distinct().Where(id => !taskIds.Contains(id)))
                {
                    if (attachments.TryGetValue(member, out var elements))
                        elementIds.UnionWith(elements);
                    else
                    {
                        unresolved++;
                        if (missingReinforcementCatalog && model.FindReinforcement(member) is not null)
                            unresolvedReinforcement++;
                    }
                }
                var result = new SceneTask
                {
                    Id = task.Id.ToString(CultureInfo.InvariantCulture), Name = task.Name,
                    PlannedStart = task.PlannedStart.GetValueOrDefault(), PlannedEnd = task.PlannedEnd.GetValueOrDefault(),
                    ActualStart = task.ActualStart, ActualEnd = task.ActualEnd,
                    Progress = task.CompletionPercentage.GetValueOrDefault() / 100.0,
                    ElementIds = elementIds.ToList(),
                };
                if (workTypes is not null)
                    AddElementDates(result, model.GetTaskObjectDates(task.Id, workTypes), attachments);
                // IOScene counts the root as the first of its 30 supported levels.
                foreach (var child in InScheduleOrder(children[task.Id].Select(id => byId[id])))
                {
                    if (emitted.Contains(child.Id)) continue;
                    if (depth == 30)
                    {
                        deferred.Enqueue(child.Id);
                        continue;
                    }
                    result.Children.Add(Convert(child, depth + 1));
                    nested++;
                }
                return result;
            }
        }
        AddTaskDependencies(scene, model.TaskDependencies, tasks, taskIds, diagnostics);
        if (unresolved > 0)
        {
            string message = string.Create(CultureInfo.InvariantCulture,
                $"{unresolved} saved task assignments have no matching element in the scene.");
            if (unresolvedReinforcement > 0)
                message += string.Create(CultureInfo.InvariantCulture,
                    $" {unresolvedReinforcement} of these assignments target reinforcement. Supply the model's reinforcement catalog to include supported geometry.");
            diagnostics.Add(new(SceneSeverity.Warning, "task-schedule-member", message));
        }
        if (omittedParents > 0)
            diagnostics.Add(new(SceneSeverity.Warning, "task-schedule-hierarchy", string.Create(CultureInfo.InvariantCulture,
                $"{omittedParents} saved task hierarchy links could not be represented in the schedule tree.")));
    }

    private static void AddElementDates(SceneTask task, IReadOnlyList<Db1TaskObjectDates> dates,
        Dictionary<int, HashSet<long>> attachments)
    {
        if (dates.Count == 0) return;
        var byElement = new Dictionary<long, Db1TaskObjectDates?>();
        foreach (var entry in dates)
        {
            if (!attachments.TryGetValue(entry.ObjectId, out var elements)) continue;
            // A scene element can be assigned directly and through an assembly or component.
            var timing = entry with { ObjectId = 0 };
            foreach (long element in elements)
                if (!byElement.TryAdd(element, timing) && byElement[element] != timing)
                    byElement[element] = null;
        }
        foreach (var (id, saved) in byElement.OrderBy(item => item.Key))
            if (saved is { } value)
                task.ElementDates.Add(new()
                {
                    ElementId = id, PlannedStart = value.PlannedStart, PlannedEnd = value.PlannedEnd,
                    ActualStart = value.ActualStart, ActualEnd = value.ActualEnd,
                });
    }

    private static void AddTaskDependencies(SceneDocument scene, IReadOnlyList<Db1TaskDependency> dependencies,
        IReadOnlyList<Db1Task> tasks, HashSet<int> modelTaskIds, List<SceneDiagnostic> diagnostics)
    {
        if (dependencies.Count == 0) return;
        var selected = tasks.Count == modelTaskIds.Count ? modelTaskIds : tasks.Select(task => task.Id).ToHashSet();
        int unresolved = 0;
        foreach (var dependency in dependencies)
        {
            int from = dependency.PrimaryTaskId, to = dependency.SecondaryTaskId;
            bool fromSelected = selected.Contains(from);
            bool toSelected = selected.Contains(to);
            if (!fromSelected || !toSelected || from == to)
            {
                if ((fromSelected || toSelected) && (from == to || !modelTaskIds.Contains(from) || !modelTaskIds.Contains(to)))
                    unresolved++;
                continue;
            }

            scene.TaskDependencies.Add(new SceneTaskDependency
            {
                PredecessorTaskId = from.ToString(CultureInfo.InvariantCulture),
                SuccessorTaskId = to.ToString(CultureInfo.InvariantCulture),
                Type = dependency.Type switch
                {
                    Db1TaskDependencyType.FinishToStart => SceneTaskDependencyType.FinishToStart,
                    Db1TaskDependencyType.StartToStart => SceneTaskDependencyType.StartToStart,
                    Db1TaskDependencyType.FinishToFinish => SceneTaskDependencyType.FinishToFinish,
                    Db1TaskDependencyType.StartToFinish => SceneTaskDependencyType.StartToFinish,
                    _ => SceneTaskDependencyType.Unspecified,
                },
                LagSeconds = dependency.LagHours * 3600d,
            });
        }
        if (unresolved > 0)
            diagnostics.Add(new(SceneSeverity.Warning, "task-schedule-dependency", string.Create(CultureInfo.InvariantCulture,
                $"{unresolved} saved task dependencies have a missing endpoint or refer to the same task twice.")));
    }

    private static IEnumerable<Db1Task> InScheduleOrder(IEnumerable<Db1Task> tasks)
    {
        var siblings = tasks.ToArray();
        if (siblings.Length < 2) return siblings;

        var indices = new HashSet<int>();
        foreach (var task in siblings)
            if (task.ScheduleRowIndex is not int index || !indices.Add(index))
                return siblings;

        return siblings.OrderBy(task => task.ScheduleRowIndex);
    }

    private static Dictionary<int, HashSet<long>> TaskAttachments(SceneDocument scene, TeklaModel model,
        IReadOnlyDictionary<long, ModelObject> nativeElements, IReadOnlyDictionary<int, long> assemblies,
        IReadOnlyList<(int ObjectId, long ElementId)>? linkedElements, HashSet<int> members)
    {
        var result = new Dictionary<int, HashSet<long>>();
        var components = members.Where(id => model.FindObject(id) is ModelMacroComponent or ModelConnection).ToHashSet();
        var visitedOwners = new HashSet<int>();
        var assemblyIds = assemblies.Values.ToHashSet();
        var children = scene.Elements.ToLookup(element => element.ParentId, element => element.Id);
        var expanded = new Dictionary<long, HashSet<long>>();
        foreach (var (id, element) in nativeElements)
            AddNative(element.Id, id);
        foreach (var (id, element) in assemblies)
            AddNative(id, element);
        if (linkedElements is not null)
            foreach (var (id, element) in linkedElements)
                if (members.Contains(id))
                    Add(id, element);
        return result;

        void AddNative(int id, long element)
        {
            if (members.Contains(id))
                Add(id, element);
            if (components.Count == 0) return;
            visitedOwners.Clear();
            for (var owner = model.FindOwningComponent(id); owner is not null && visitedOwners.Add(owner.Id);
                owner = model.FindOwningComponent(owner.Id))
                if (components.Contains(owner.Id))
                    Add(owner.Id, element);
        }

        void Add(int id, long element)
        {
            if (!result.TryGetValue(id, out var targets))
                result.Add(id, targets = []);
            if (!assemblyIds.Contains(element))
            {
                targets.Add(element);
                return;
            }
            if (!expanded.TryGetValue(element, out var descendants))
            {
                expanded.Add(element, descendants = []);
                var pending = new Stack<long>();
                pending.Push(element);
                while (pending.TryPop(out long current))
                    if (descendants.Add(current))
                        foreach (long child in children[current])
                            pending.Push(child);
            }
            targets.UnionWith(descendants);
        }
    }
}
