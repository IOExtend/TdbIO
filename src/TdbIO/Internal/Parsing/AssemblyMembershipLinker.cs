namespace TdbIO.Internal;

internal static class AssemblyMembershipLinker
{
    internal static void LinkHierarchy(IReadOnlyList<ModelAssembly> assemblies,
        IReadOnlyDictionary<int, ModelAssembly> assembliesById)
    {
        var parents = new Dictionary<ModelAssembly, ModelAssembly>();
        foreach (var assembly in assemblies)
        {
            if (FindAssembly(assembliesById, assembly.ParentAssemblyId) is { } parent)
                parents.Add(assembly, parent);
        }
        if (parents.Count == 0) return;

        RemoveParentCycles(parents, assemblies);
        var children = new Dictionary<ModelAssembly, List<ModelAssembly>>();
        foreach (var assembly in assemblies)
        {
            if (!parents.TryGetValue(assembly, out var parent)) continue;

            assembly.ParentAssembly = parent;
            AddMember(children, parent, assembly);
        }

        foreach (var assembly in assemblies)
        {
            if (children.TryGetValue(assembly, out var members))
                assembly.Subassemblies = members.AsReadOnly();
        }
    }

    private static void RemoveParentCycles(Dictionary<ModelAssembly, ModelAssembly> parents,
        IReadOnlyList<ModelAssembly> assemblies)
    {
        var visited = new HashSet<ModelAssembly>();
        var indices = new Dictionary<ModelAssembly, int>();
        var path = new List<ModelAssembly>();
        foreach (var assembly in assemblies)
        {
            ModelAssembly? current = assembly;
            while (current is not null && !visited.Contains(current))
            {
                if (!indices.TryAdd(current, path.Count))
                {
                    // Keep the saved IDs, but remove the resolved links of every cycle member.
                    for (int i = indices[current]; i < path.Count; i++)
                        parents.Remove(path[i]);
                    break;
                }

                path.Add(current);
                current = parents.GetValueOrDefault(current);
            }

            visited.UnionWith(path);
            indices.Clear();
            path.Clear();
        }
    }

    internal static void LinkParts(IReadOnlyList<AssemblyRow> rows, IReadOnlyDictionary<int, ModelAssembly> assemblies,
        IReadOnlyList<ModelPart> parts, IReadOnlyDictionary<int, ModelPart> partsById)
    {
        var partsByAssembly = new Dictionary<int, List<ModelPart>>();
        foreach (var part in parts)
        {
            if (FindAssembly(assemblies, part.AssemblyId) is not { } assembly) continue;
            part.Assembly = assembly;
            AddMember(partsByAssembly, assembly.Id, part);
        }

        foreach (var row in rows)
        {
            if (!assemblies.TryGetValue(row.Id, out var assembly)) continue;

            assembly.Parts = partsByAssembly.TryGetValue(row.Id, out var members) ? members : [];
            ModelPart? main = row.MainPartId > 0 ? partsById.GetValueOrDefault(row.MainPartId) : null;
            assembly.MainPart = main;
            assembly.Secondaries = assembly.Parts.Where(part => part != main).ToList();
        }
    }

    internal static void LinkBolts(IReadOnlyList<ModelAssembly> assemblies, IReadOnlyDictionary<int, ModelAssembly> assembliesById,
        IReadOnlyList<ModelPart> parts, IReadOnlyList<ModelBolt> bolts)
    {
        var boltsByPart = new Dictionary<int, List<ModelBolt>>();
        var boltsByAssembly = new Dictionary<int, List<ModelBolt>>();
        var linkedAssemblies = new HashSet<int>();
        var linkedParts = new HashSet<ModelPart>();
        foreach (var bolt in bolts)
        {
            linkedAssemblies.Clear();
            linkedParts.Clear();
            bolt.Assembly = FindAssembly(assembliesById, bolt.AssemblyId);
            if (bolt.Assembly is { } storedAssembly)
            {
                linkedAssemblies.Add(storedAssembly.Id);
                AddMember(boltsByAssembly, storedAssembly.Id, bolt);
            }

            var connectedParts = new List<ModelPart>();
            foreach (var hole in bolt.Holes)
            {
                if (hole.Part is not { } part || !linkedParts.Add(part)) continue;

                connectedParts.Add(part);
                AddMember(boltsByPart, part.Id, bolt);
                if (part.Assembly is { } assembly && linkedAssemblies.Add(assembly.Id))
                    AddMember(boltsByAssembly, assembly.Id, bolt);
            }
            bolt.ConnectedParts = connectedParts;
        }

        foreach (var part in parts)
            part.Bolts = boltsByPart.TryGetValue(part.Id, out var partBolts) ? partBolts : [];
        foreach (var assembly in assemblies)
            assembly.Bolts = boltsByAssembly.TryGetValue(assembly.Id, out var assemblyBolts) ? assemblyBolts : [];
    }

    internal static void LinkWelds(IReadOnlyList<ModelAssembly> assemblies, IReadOnlyDictionary<int, ModelAssembly> assembliesById,
        IReadOnlyList<ModelWeld> welds, Func<int, ModelObject?> findObject)
    {
        var weldsByAssembly = new Dictionary<int, List<ModelWeld>>();
        foreach (var weld in welds)
        {
            weld.Parent = weld.ParentId is int parentId ? findObject(parentId) : null;
            weld.Assembly = FindAssembly(assembliesById, weld.AssemblyId) ?? (weld.Parent switch
            {
                ModelAssembly parentAssembly => parentAssembly,
                ModelPart parentPart => parentPart.Assembly,
                _ => FindAssembly(assembliesById, weld.Parent?.AssemblyId),
            });

            if (weld.Assembly is { } assembly)
                AddMember(weldsByAssembly, assembly.Id, weld);
        }

        foreach (var assembly in assemblies)
            assembly.Welds = weldsByAssembly.TryGetValue(assembly.Id, out var members) ? members : [];
    }

    internal static void LinkReinforcement(IReadOnlyDictionary<int, ModelAssembly> assemblies,
        IReadOnlyList<ModelReinforcement> reinforcements)
    {
        var byAssembly = new Dictionary<ModelAssembly, List<ModelReinforcement>>();
        foreach (var reinforcement in reinforcements)
        {
            if (FindAssembly(assemblies, reinforcement.AssemblyId) is not { } assembly) continue;
            reinforcement.Assembly = assembly;
            AddMember(byAssembly, assembly, reinforcement);
            if (assembly.MainObjectId == reinforcement.Id)
                assembly.MainReinforcement = reinforcement;
        }

        foreach (var (assembly, members) in byAssembly)
            assembly.Reinforcements = members.AsReadOnly();
    }

    private static ModelAssembly? FindAssembly(IReadOnlyDictionary<int, ModelAssembly> assemblies, int? id) =>
        id is int assemblyId ? assemblies.GetValueOrDefault(assemblyId) : null;

    private static void AddMember<TKey, TValue>(Dictionary<TKey, List<TValue>> groups, TKey key, TValue value)
        where TKey : notnull
    {
        if (!groups.TryGetValue(key, out var members))
            groups.Add(key, members = []);
        members.Add(value);
    }
}
