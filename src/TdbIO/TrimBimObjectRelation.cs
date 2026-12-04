namespace TdbIO;

/// <summary>A stored relationship between two objects in a TrimBIM cache.</summary>
/// <param name="ParentObjectIndex">The parent index in the placement vector.</param>
/// <param name="ChildObjectIndex">The child index in the placement vector.</param>
/// <param name="KindCode">The stored relationship code.</param>
public readonly record struct TrimBimObjectRelation(int ParentObjectIndex, int ChildObjectIndex, int KindCode);
