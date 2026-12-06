using TdbIO.Internal;

namespace TdbIO;

/// <summary>The saved layer table of an older reference cache, in file order.</summary>
public sealed class LegacyReferenceLayersDocument : TdbDocument
{
    internal LegacyReferenceLayersDocument(IReadOnlyList<LegacyReferenceLayer> layers)
        : base(TdbFileKind.LegacyReferenceLayers, []) => Layers = layers;

    /// <summary>The layer records, identified by their saved keys.</summary>
    public IReadOnlyList<LegacyReferenceLayer> Layers { get; }
}

/// <summary>The saved material palette of an older reference cache, in file order.</summary>
public sealed class LegacyReferenceMaterialsDocument : TdbDocument
{
    internal LegacyReferenceMaterialsDocument(IReadOnlyList<LegacyReferenceMaterial> materials)
        : base(TdbFileKind.LegacyReferenceMaterials, []) => Materials = materials;

    /// <summary>The material records, identified by their saved keys.</summary>
    public IReadOnlyList<LegacyReferenceMaterial> Materials { get; }
}

/// <summary>The saved geometry instances of an older reference cache, in file order.</summary>
public sealed class LegacyReferenceInstancesDocument : TdbDocument
{
    internal LegacyReferenceInstancesDocument(IReadOnlyList<LegacyReferenceInstance> instances)
        : base(TdbFileKind.LegacyReferenceInstances, []) => Instances = instances;

    /// <summary>The saved instances, including repeated uses of the same geometry.</summary>
    public IReadOnlyList<LegacyReferenceInstance> Instances { get; }
}

/// <summary>The saved foreign objects of an older reference cache, in file order.</summary>
public sealed class LegacyReferenceObjectsDocument : TdbDocument
{
    internal LegacyReferenceObjectsDocument(IReadOnlyList<LegacyReferenceObject> objects)
        : base(TdbFileKind.LegacyReferenceObjects, []) => Objects = objects;

    /// <summary>The object records, identified by their saved keys.</summary>
    public IReadOnlyList<LegacyReferenceObject> Objects { get; }
}

/// <summary>The saved relationships between foreign objects in an older reference cache, in file order.</summary>
public sealed class LegacyReferenceHierarchyDocument : TdbDocument
{
    internal LegacyReferenceHierarchyDocument(IReadOnlyList<LegacyReferenceRelation> relations)
        : base(TdbFileKind.LegacyReferenceHierarchy, []) => Relations = relations;

    /// <summary>The relationship records, including unrecognised relationship codes.</summary>
    public IReadOnlyList<LegacyReferenceRelation> Relations { get; }
}

/// <summary>A saved relationship between two foreign objects in an older reference cache.</summary>
/// <param name="Id">The key of the relationship record.</param>
/// <param name="ParentObjectId">The foreign object key of the parent or group.</param>
/// <param name="ChildObjectId">The foreign object key of the child or group member.</param>
/// <param name="KindCode">The raw saved relationship code.</param>
public readonly record struct LegacyReferenceRelation(uint Id, uint ParentObjectId, uint ChildObjectId, uint KindCode);

/// <summary>The saved object labels, material names and property sets from a legacy reference attribute table.</summary>
public sealed class LegacyReferenceAttributesDocument : TdbDocument
{
    internal LegacyReferenceAttributesDocument(IReadOnlyDictionary<uint, LegacyReferenceObjectLabel> labels,
        IReadOnlyDictionary<uint, string> materialNames, IReadOnlyList<LegacyReferencePropertySet> propertySets)
        : base(TdbFileKind.LegacyReferenceAttributes, [])
    {
        Labels = labels;
        MaterialNames = materialNames;
        PropertySets = propertySets;
    }

    /// <summary>Labels by saved foreign object key. Full metadata takes precedence over name-only attributes.</summary>
    public IReadOnlyDictionary<uint, LegacyReferenceObjectLabel> Labels { get; }

    /// <summary>Nonempty saved material names by foreign object key.</summary>
    public IReadOnlyDictionary<uint, string> MaterialNames { get; }

    /// <summary>Saved property sets in file order, including empty sets and sets with repeated names.</summary>
    public IReadOnlyList<LegacyReferencePropertySet> PropertySets { get; }

    /// <summary>Reads declared property units for the single IFC project in the same reference cache.</summary>
    public IEnumerable<TrimBimPropertyUnit> ReadPropertyUnits(LegacyReferenceObjectsDocument objects)
    {
        ArgumentNullException.ThrowIfNull(objects);
        var projects = objects.Objects.Where(item => item.IsIfcProject).Take(2).ToArray();
        if (projects.Length != 1) return [];
        var contexts = PropertySets.Where(set => set.ObjectId == projects[0].Id && set.Name == "UnitsInContext").Take(2).ToArray();
        return contexts.Length == 1 ? TrimBimPropertyUnitReader.Read(contexts[0].Properties) : [];
    }
}

/// <summary>A stored set of properties belonging to a foreign object in an older cache.</summary>
/// <param name="Id">The saved attribute table key.</param>
/// <param name="ObjectId">The key of the object in the same reference cache.</param>
/// <param name="Name">The saved set name.</param>
/// <param name="Description">The saved description, when present.</param>
/// <param name="Properties">The stored property values in file order.</param>
public sealed record LegacyReferencePropertySet(uint Id, uint ObjectId, string Name, string? Description,
    IReadOnlyList<TrimBimProperty> Properties);

/// <summary>The saved descriptive fields of a foreign object in an older reference cache.</summary>
/// <param name="Name">The saved object name, when present.</param>
/// <param name="Description">The saved object description, when present.</param>
/// <param name="ObjectType">The saved object type text, when present.</param>
public readonly record struct LegacyReferenceObjectLabel(string? Name, string? Description, string? ObjectType);

/// <summary>A saved foreign object in an older reference cache.</summary>
/// <param name="Id">The key referenced by geometry instances from the same cache.</param>
/// <param name="IfcGlobalId">The saved IFC GlobalId when present in a known identity record, otherwise null.</param>
public readonly record struct LegacyReferenceObject(uint Id, string? IfcGlobalId)
{
    /// <summary>Whether the cache identifies the object as an IFC project.</summary>
    public bool IsIfcProject { get; init; }

    /// <summary>The recognized IFC entity name in uppercase, or null for an unknown type.</summary>
    public string? IfcTypeName { get; init; }

    /// <summary>The saved storey origin's elevation in metres, when a distinct placement is available.</summary>
    public double? StoreyElevation { get; init; }
}

/// <summary>A named layer in an older reference cache.</summary>
/// <param name="Id">The key referenced by geometry instances from the same cache.</param>
/// <param name="Name">The saved layer name.</param>
/// <param name="StateCode">The raw saved layer state code.</param>
public readonly record struct LegacyReferenceLayer(uint Id, string Name, uint StateCode);

/// <summary>A saved material in an older reference cache.</summary>
/// <param name="Id">The key referenced by geometry instances from the same cache.</param>
/// <param name="Color">The saved RGBA channels.</param>
public readonly record struct LegacyReferenceMaterial(uint Id, TrimBimColor Color)
{
    /// <summary>The saved image key in the same cache, or null for an untextured material.</summary>
    public uint? TextureId { get; init; }
}

/// <summary>An older reference cache instance, placed in cache coordinates.</summary>
/// <param name="DefinitionId">The saved geometry definition key.</param>
/// <param name="MaterialId">The key in the same cache's material table.</param>
/// <param name="LayerId">The key in the same cache's layer table.</param>
/// <param name="ObjectId">The saved foreign object key in this reference cache.</param>
/// <param name="Origin">The instance origin in the reference cache's coordinates.</param>
/// <param name="AxisX">The instance X direction.</param>
/// <param name="AxisY">The instance Y direction.</param>
/// <param name="AxisZ">The instance Z direction.</param>
public readonly record struct LegacyReferenceInstance(uint DefinitionId, uint MaterialId, uint LayerId, uint ObjectId,
    ModelVector3D Origin, ModelVector3D AxisX, ModelVector3D AxisY, ModelVector3D AxisZ);
