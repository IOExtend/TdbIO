using System.Globalization;
using IOScene;

namespace TdbIO.Scene;

public static partial class TdbSceneReader
{
    private static void AddTaskSchedules(SceneDocument scene, TeklaModel model, IReadOnlyList<Db1TaskHierarchy> hierarchies,
        IReadOnlyDictionary<long, ModelObject> nativeElements, IReadOnlyDictionary<int, long> assemblies,
        IReadOnlyList<(int ObjectId, long ElementId)>? linkedElements, bool missingReinforcementCatalog,
        List<SceneDiagnostic> diagnostics)
    {
        var assignments = hierarchies.SelectMany(hierarchy => hierarchy.Tasks)
            .ToDictionary(task => task.Id, task => model.GetTaskMembers(task.Id).AssignedObjectIds);
        var members = assignments.Values.SelectMany(ids => ids).ToHashSet();
        var attachments = TaskAttachments(scene, model, nativeElements, assemblies, linkedElements, members);
        int unresolved = 0;
        int unresolvedReinforcement = 0;
        int omittedParents = 0;
        foreach (var hierarchy in hierarchies)
        {
            var schedule = new SceneSchedule
            {
                Name = hierarchy.Tasks[0].ScenarioName ?? (hierarchy.ScenarioId is int id
                    ? string.Create(CultureInfo.InvariantCulture, $"Tekla scenario {id}") : "Tekla planning tasks"),
            };
            var deferred = new Queue<Db1Task>();
            omittedParents += hierarchy.OmittedLinkCount;
            foreach (var root in hierarchy.Roots)
            {
                schedule.Tasks.Add(Convert(root, 1));
                while (deferred.TryDequeue(out var child))
                    schedule.Tasks.Add(Convert(child, 1));
            }
            scene.Schedules.Add(schedule);

            SceneTask Convert(Db1Task task, int depth)
            {
                var elementIds = new SortedSet<long>();
                foreach (int member in assignments[task.Id])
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
                // IOScene counts the root as the first of its 30 supported levels.
                foreach (var child in hierarchy.GetChildren(task.Id))
                {
                    if (depth == 30)
                    {
                        deferred.Enqueue(child);
                        omittedParents++;
                        continue;
                    }
                    result.Children.Add(Convert(child, depth + 1));
                }
                return result;
            }
        }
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
