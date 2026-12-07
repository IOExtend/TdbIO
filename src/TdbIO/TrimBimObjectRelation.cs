namespace TdbIO;

/// <summary>A stored relationship between two objects in a TrimBIM cache.</summary>
/// <param name="ParentObjectIndex">The parent index in the placement vector.</param>
/// <param name="ChildObjectIndex">The child index in the placement vector.</param>
/// <param name="KindCode">The stored relationship code.</param>
public readonly record struct TrimBimObjectRelation(int ParentObjectIndex, int ChildObjectIndex, int KindCode)
{
    /// <summary>Whether the stored relation describes hierarchy. This includes decomposition, spatial containment,
    /// nesting and assembly aggregation.</summary>
    public bool IsHierarchy => KindCode is >= 1 and <= 4;

    /// <summary>Whether the relation stores spatial containment.</summary>
    public bool IsSpatialContainment => KindCode == 2;

    /// <summary>Whether the stored relation describes membership in a group or system.</summary>
    public bool IsGroupMembership => KindCode is 5 or 6;
}
