namespace TdbIO;

/// <summary>The resolved parents of the source objects of a reference cache.</summary>
public sealed class TrimBimObjectHierarchy
{
    private const int NoParent = -1;
    private const int AmbiguousParent = -2;
    private readonly int[] _parents;
    private readonly int[] _spatialParents;

    private TrimBimObjectHierarchy(int[] parents, int[] spatialParents, int discardedParentCount)
    {
        _parents = parents;
        _spatialParents = spatialParents;
        DiscardedParentCount = discardedParentCount;
    }

    /// <summary>The number of source objects in vector order.</summary>
    public int ObjectCount => _parents.Length;

    /// <summary>The number of objects left without a hierarchy parent because of conflicts or cycles.</summary>
    public int DiscardedParentCount { get; }

    /// <summary>Gets the resolved hierarchy parent for the zero-based object index, or null.</summary>
    /// <remarks>Spatial containment supplies a parent when no other hierarchy relations exist for the object.</remarks>
    public int? GetParentIndex(int objectIndex) => ParentOrNull(_parents[objectIndex]);

    /// <summary>Gets the unique stored spatial parent for the zero-based object index, or null.</summary>
    public int? GetSpatialParentIndex(int objectIndex) => ParentOrNull(_spatialParents[objectIndex]);

    /// <summary>Gets the next object along the containment chain, or null when absent or ambiguous.</summary>
    /// <remarks>A unique spatial parent takes precedence. With no stored containment links, uses the resolved
    /// hierarchy parent. Callers walking the containment chain must account for cycles in stored containment.</remarks>
    public int? GetContainmentParentIndex(int objectIndex)
    {
        int spatial = _spatialParents[objectIndex];
        return ParentOrNull(spatial == NoParent ? _parents[objectIndex] : spatial);
    }

    private static int? ParentOrNull(int index) => index < 0 ? null : index;

    /// <summary>Resolves the hierarchy of stored objects from their relationship records.</summary>
    /// <param name="relations">The source relationships in saved order.</param>
    /// <param name="objectCount">The number of source objects indexed by the relationships.</param>
    /// <exception cref="ArgumentException">A relationship endpoint is outside the object vector.</exception>
    public static TrimBimObjectHierarchy Resolve(IEnumerable<TrimBimObjectRelation> relations, int objectCount)
    {
        ArgumentNullException.ThrowIfNull(relations);
        ArgumentOutOfRangeException.ThrowIfNegative(objectCount);
        var parent = new int[objectCount];
        var spatialParents = new int[objectCount];
        Array.Fill(parent, NoParent);
        Array.Fill(spatialParents, NoParent);
        foreach (var relation in relations)
        {
            int child = relation.ChildObjectIndex;
            if ((uint)child >= (uint)objectCount || (uint)relation.ParentObjectIndex >= (uint)objectCount)
                throw new ArgumentException("A relationship endpoint is outside the object vector.", nameof(relations));
            if (!relation.IsHierarchy) continue;
            var candidates = relation.IsSpatialContainment ? spatialParents : parent;
            int previous = candidates[child];
            if (previous == NoParent) candidates[child] = relation.ParentObjectIndex;
            else if (previous != relation.ParentObjectIndex) candidates[child] = AmbiguousParent;
        }

        var visited = new bool[objectCount];
        var onPath = new bool[objectCount];
        var path = new List<int>();
        int discarded = 0;
        // An element may be nested under another element and also contained in a storey.
        for (int i = 0; i < objectCount; i++)
            if (parent[i] == NoParent) parent[i] = spatialParents[i];
        for (int i = 0; i < objectCount; i++)
        {
            if (parent[i] == AmbiguousParent) discarded++;
            int index = i;
            while (index >= 0 && !visited[index] && !onPath[index])
            {
                path.Add(index);
                onPath[index] = true;
                index = parent[index];
            }
            if (index >= 0 && onPath[index])
            {
                parent[path[^1]] = NoParent;
                discarded++;
            }
            foreach (int node in path)
            {
                visited[node] = true;
                onPath[node] = false;
            }
            path.Clear();
        }
        return new(parent, spatialParents, discarded);
    }
}
