namespace TdbIO.Internal;

internal static class ComponentOwnership
{
    internal static IReadOnlyDictionary<int, ModelObject?> Resolve(IReadOnlyDictionary<int, ModelObject> objects)
    {
        var owners = new Dictionary<int, ModelObject?>(objects.Count);
        var path = new List<int>();

        foreach (int id in objects.Keys)
        {
            int currentId = id;
            ModelObject? owner = null;
            while (objects.TryGetValue(currentId, out var item) && !owners.TryGetValue(currentId, out owner))
            {
                // Mark the current path so a loop through unresolved objects terminates.
                owners.Add(currentId, null);
                path.Add(currentId);
                if (item.ParentId is not int parentId || parentId == currentId || !objects.TryGetValue(parentId, out var parent))
                    break;
                if (parent is ModelConnection or ModelMacroComponent)
                {
                    owner = parent;
                    break;
                }
                currentId = parentId;
            }

            foreach (int pathId in path) owners[pathId] = owner;
            path.Clear();
        }
        return owners;
    }
}
