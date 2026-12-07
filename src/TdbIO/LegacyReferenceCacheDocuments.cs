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
    internal LegacyReferenceObjectsDocument(IReadOnlyList<LegacyReferenceObject> objects,
        IReadOnlyDictionary<uint, LegacyReferenceOrientedBounds> orientedBounds,
        IReadOnlyDictionary<uint, LegacyReferenceObjectMeasurements> measurements,
        IReadOnlyDictionary<uint, LegacyReferenceDiagonalBounds> diagonalBounds)
        : base(TdbFileKind.LegacyReferenceObjects, [])
    {
        Objects = objects;
        OrientedBounds = orientedBounds;
        Measurements = measurements;
        DiagonalBounds = diagonalBounds;
    }

    /// <summary>The object records, identified by their saved keys.</summary>
    public IReadOnlyList<LegacyReferenceObject> Objects { get; }

    /// <summary>Valid nonempty saved oriented bounds, keyed by foreign object.</summary>
    public IReadOnlyDictionary<uint, LegacyReferenceOrientedBounds> OrientedBounds { get; }

    /// <summary>Measurements from extended foreign object records, keyed by foreign object.</summary>
    public IReadOnlyDictionary<uint, LegacyReferenceObjectMeasurements> Measurements { get; }

    /// <summary>Saved diagonal bounds from extended records, keyed by foreign object.</summary>
    public IReadOnlyDictionary<uint, LegacyReferenceDiagonalBounds> DiagonalBounds { get; }
}

/// <summary>The saved relationships between foreign objects in an older reference cache, in file order.</summary>
public sealed class LegacyReferenceHierarchyDocument : TdbDocument
{
    internal LegacyReferenceHierarchyDocument(IReadOnlyList<LegacyReferenceRelation> relations)
        : base(TdbFileKind.LegacyReferenceHierarchy, []) => Relations = relations;

    /// <summary>The relationship records, including unrecognised relationship codes.</summary>
    public IReadOnlyList<LegacyReferenceRelation> Relations { get; }

    /// <summary>Reads recognized distribution port attachments and connections in saved record order.</summary>
    /// <param name="objects">The foreign objects table from the same cache.</param>
    /// <remarks>Records with missing endpoints, unknown classes or a self-connection remain available in <see cref="Relations"/>.</remarks>
    public IEnumerable<LegacyReferencePortRelation> ReadPortRelations(LegacyReferenceObjectsDocument objects)
    {
        ArgumentNullException.ThrowIfNull(objects);
        Dictionary<uint, LegacyReferenceObject>? byId = null;
        foreach (var relation in Relations)
        {
            if (relation.KindCode != 0 || relation.ParentObjectId == relation.ChildObjectId) continue;
            byId ??= objects.Objects.ToDictionary(item => item.Id);
            if (!byId.TryGetValue(relation.ParentObjectId, out var first) ||
                !byId.TryGetValue(relation.ChildObjectId, out var second) ||
                second.IfcTypeName != "IFCDISTRIBUTIONPORT")
                continue;

            // The cache stores RelatedPort before RelatingPort for IfcRelConnectsPorts.
            if (first.IfcTypeName == "IFCDISTRIBUTIONPORT")
                yield return new LegacyReferencePortRelation(relation.Id, second.Id, first.Id, LegacyReferencePortRelationKind.PortConnection);
            else if (IsIfcElement(first.IfcTypeName))
                yield return new LegacyReferencePortRelation(relation.Id, first.Id, second.Id, LegacyReferencePortRelationKind.ElementAttachment);
        }
    }

    private static bool IsIfcElement(string? typeName) => typeName is "IFCBEAM" or "IFCBUILDINGELEMENTPROXY" or "IFCCOLUMN"
        or "IFCCURTAINWALL" or "IFCDOOR" or "IFCELEMENTASSEMBLY" or "IFCENERGYCONVERSIONDEVICE" or "IFCFLOWFITTING"
        or "IFCFLOWSEGMENT" or "IFCFLOWTERMINAL" or "IFCFURNISHINGELEMENT" or "IFCMEMBER" or "IFCPLATE"
        or "IFCSLAB" or "IFCSTAIR" or "IFCTRANSPORTELEMENT" or "IFCWALL" or "IFCWINDOW";
}

/// <summary>A saved relationship between two foreign objects in an older reference cache.</summary>
/// <param name="Id">The key of the relationship record.</param>
/// <param name="ParentObjectId">The first foreign object key in the saved record.</param>
/// <param name="ChildObjectId">The second foreign object key in the saved record.</param>
/// <param name="KindCode">The raw saved relationship code.</param>
public readonly record struct LegacyReferenceRelation(uint Id, uint ParentObjectId, uint ChildObjectId, uint KindCode);

/// <summary>An IFC distribution port relationship decoded from an older reference cache.</summary>
/// <param name="Id">The key of the saved relationship record.</param>
/// <param name="FromObjectId">The owning element for an attachment, or the IFC RelatingPort for a connection.</param>
/// <param name="ToObjectId">The attached port for an attachment, or the IFC RelatedPort for a connection.</param>
/// <param name="Kind">The meaning of the relationship.</param>
public readonly record struct LegacyReferencePortRelation(uint Id, uint FromObjectId, uint ToObjectId, LegacyReferencePortRelationKind Kind);

/// <summary>The supported kinds of distribution port relationship.</summary>
public enum LegacyReferencePortRelationKind
{
    /// <summary>A port attached to an element.</summary>
    ElementAttachment,

    /// <summary>A connection between two ports, in IFC relationship order.</summary>
    PortConnection,
}

/// <summary>The saved object metadata, property sets and geometry attributes from a legacy reference attribute table.</summary>
public sealed class LegacyReferenceAttributesDocument : TdbDocument
{
    internal LegacyReferenceAttributesDocument(IReadOnlyDictionary<uint, LegacyReferenceObjectLabel> labels,
        IReadOnlyDictionary<uint, string> materialNames, IReadOnlyList<LegacyReferencePropertySet> propertySets,
        IReadOnlyDictionary<uint, LegacyReferenceGeometryValues> calculatedGeometryValues,
        IReadOnlyDictionary<uint, LegacyReferenceCircularHollowExtrusion> circularHollowExtrusions,
        IReadOnlyDictionary<uint, LegacyReferenceCircularExtrusion> circularExtrusions,
        IReadOnlyDictionary<uint, LegacyReferenceRectangularExtrusion> rectangularExtrusions,
        IReadOnlyDictionary<uint, LegacyReferenceISectionExtrusion> iSectionExtrusions,
        IReadOnlyDictionary<uint, LegacyReferenceAngleExtrusion> angleExtrusions,
        IReadOnlyDictionary<uint, LegacyReferenceChannelExtrusion> channelExtrusions,
        IReadOnlyDictionary<uint, LegacyReferenceCustomExtrusion> customExtrusions,
        IReadOnlyList<LegacyReferenceCoordinateReference> coordinateReferences, IReadOnlyList<LegacyReferenceGridAxis> gridAxes)
        : base(TdbFileKind.LegacyReferenceAttributes, [])
    {
        Labels = labels;
        MaterialNames = materialNames;
        PropertySets = propertySets;
        CalculatedGeometryValues = calculatedGeometryValues;
        CircularHollowExtrusions = circularHollowExtrusions;
        CircularExtrusions = circularExtrusions;
        RectangularExtrusions = rectangularExtrusions;
        ISectionExtrusions = iSectionExtrusions;
        AngleExtrusions = angleExtrusions;
        ChannelExtrusions = channelExtrusions;
        CustomExtrusions = customExtrusions;
        CoordinateReferences = coordinateReferences;
        GridAxes = gridAxes;
    }

    /// <summary>Labels by saved foreign object key. Full metadata takes precedence over name-only attributes.</summary>
    public IReadOnlyDictionary<uint, LegacyReferenceObjectLabel> Labels { get; }

    /// <summary>Nonempty saved material names by foreign object key.</summary>
    public IReadOnlyDictionary<uint, string> MaterialNames { get; }

    /// <summary>Saved property sets in file order, including empty sets and sets with repeated names.</summary>
    public IReadOnlyList<LegacyReferencePropertySet> PropertySets { get; }

    /// <summary>Geometry measurements written by the importer, keyed by foreign object.</summary>
    public IReadOnlyDictionary<uint, LegacyReferenceGeometryValues> CalculatedGeometryValues { get; }

    /// <summary>Recognized circular hollow extrusions, keyed by foreign object.</summary>
    public IReadOnlyDictionary<uint, LegacyReferenceCircularHollowExtrusion> CircularHollowExtrusions { get; }

    /// <summary>Saved extrusions of solid circular profiles, keyed by foreign object.</summary>
    public IReadOnlyDictionary<uint, LegacyReferenceCircularExtrusion> CircularExtrusions { get; }

    /// <summary>Saved rectangular extrusions, keyed by foreign object.</summary>
    public IReadOnlyDictionary<uint, LegacyReferenceRectangularExtrusion> RectangularExtrusions { get; }

    /// <summary>Saved doubly symmetric I-section extrusions, keyed by foreign object.</summary>
    public IReadOnlyDictionary<uint, LegacyReferenceISectionExtrusion> ISectionExtrusions { get; }

    /// <summary>Saved angle section extrusions, keyed by foreign object.</summary>
    public IReadOnlyDictionary<uint, LegacyReferenceAngleExtrusion> AngleExtrusions { get; }

    /// <summary>Saved channel section extrusions, keyed by foreign object.</summary>
    public IReadOnlyDictionary<uint, LegacyReferenceChannelExtrusion> ChannelExtrusions { get; }

    /// <summary>Saved custom profile extrusions, keyed by foreign object.</summary>
    public IReadOnlyDictionary<uint, LegacyReferenceCustomExtrusion> CustomExtrusions { get; }

    /// <summary>Saved project coordinate references in attribute table order.</summary>
    public IReadOnlyList<LegacyReferenceCoordinateReference> CoordinateReferences { get; }

    /// <summary>Saved straight grid axes in attribute table order.</summary>
    public IReadOnlyList<LegacyReferenceGridAxis> GridAxes { get; }

    /// <summary>Matches saved grid axes to complete straight-line instances from the same reference cache.</summary>
    /// <param name="instances">The instances in saved order.</param>
    /// <param name="definitions">The available curve definitions with unique definition keys.</param>
    /// <returns>Distinct matching instances in first occurrence order, with axes in attribute order.</returns>
    /// <remarks>Both endpoints must match in either direction, after expressing the coordinates in metres
    /// and rounding them to nine decimal places. Axis coordinates in the result remain local millimetres.</remarks>
    public IEnumerable<LegacyReferenceGridPlacement> ResolveGridPlacements(IEnumerable<LegacyReferenceInstance> instances,
        IEnumerable<LegacyReferenceCurveSet> definitions)
    {
        ArgumentNullException.ThrowIfNull(instances);
        ArgumentNullException.ThrowIfNull(definitions);
        if (GridAxes.Count == 0) yield break;

        var curvesById = definitions.ToDictionary(curve => curve.Id);
        var axesByObject = GridAxes.GroupBy(axis => axis.ObjectId)
            .ToDictionary(group => group.Key, group => group.ToList().AsReadOnly());
        var matched = new HashSet<LegacyReferenceInstance>();
        foreach (var instance in instances)
        {
            if (axesByObject.TryGetValue(instance.ObjectId, out var axes) &&
                curvesById.TryGetValue(instance.DefinitionId, out var definition) &&
                MatchesGridDefinition(axes, definition) && matched.Add(instance))
                yield return new(instance, axes);
        }
    }

    private static bool MatchesGridDefinition(IReadOnlyList<LegacyReferenceGridAxis> axes, LegacyReferenceCurveSet definition)
    {
        if (definition.EnvelopeRadius.HasValue || definition.Arcs.Count != 0 || definition.Segments.Count != axes.Count)
            return false;

        var segments = new HashSet<TrimBimLineSegment>();
        foreach (var segment in definition.Segments)
        {
            var start = GridMatchPoint(segment.Start, 1);
            var end = GridMatchPoint(segment.End, 1);
            if (start == end || segments.Contains(new(end, start)) || !segments.Add(new(start, end))) return false;
        }
        foreach (var axis in axes)
        {
            const double metresPerMillimetre = 0.001;
            var start = GridMatchPoint(axis.Start, metresPerMillimetre);
            var end = GridMatchPoint(axis.End, metresPerMillimetre);
            if (!segments.Remove(new(start, end)) && !segments.Remove(new(end, start))) return false;
        }
        return true;
    }

    private static ModelVector3D GridMatchPoint(ModelVector3D point, double metresPerUnit) =>
        new(Math.Round(point.X * metresPerUnit, 9), Math.Round(point.Y * metresPerUnit, 9),
            Math.Round(point.Z * metresPerUnit, 9));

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

/// <summary>The stored CalculatedGeometryValues fields for an object in an older reference cache.</summary>
/// <param name="Volume">The stored volume in cubic metres.</param>
/// <param name="Area">The stored surface area in square metres.</param>
/// <param name="CenterOfGravity">The stored center in cache coordinates, in millimetres.</param>
/// <param name="IsSolid">The importer's saved solid classification.</param>
public readonly record struct LegacyReferenceGeometryValues(double Volume, double Area, ModelVector3D CenterOfGravity, bool IsSolid);

/// <summary>The stored placement and section of a circular hollow extrusion in an older reference cache.</summary>
/// <param name="Origin">Center of the starting profile in cache coordinates, in millimetres.</param>
/// <param name="AxisX">The stored local X direction of the profile.</param>
/// <param name="Displacement">The vector from the start to the end of the extrusion, in millimetres.</param>
/// <param name="Radius">The outer profile radius in millimetres.</param>
/// <param name="WallThickness">The profile wall thickness in millimetres.</param>
/// <param name="ProfileName">The saved profile name, when present.</param>
public readonly record struct LegacyReferenceCircularHollowExtrusion(ModelVector3D Origin, ModelVector3D AxisX,
    ModelVector3D Displacement, double Radius, double WallThickness, string? ProfileName = null);

/// <summary>The saved placement and radius of a solid circular extrusion in an older reference cache.</summary>
/// <param name="Origin">Center of the starting profile in cache coordinates, in millimetres.</param>
/// <param name="AxisX">The stored local X direction of the profile.</param>
/// <param name="Displacement">The nominal extrusion vector in millimetres. End cuts can change the saved mesh.</param>
/// <param name="Radius">The profile radius in millimetres.</param>
/// <param name="ProfileName">The saved profile name, when present.</param>
public readonly record struct LegacyReferenceCircularExtrusion(ModelVector3D Origin, ModelVector3D AxisX,
    ModelVector3D Displacement, double Radius, string? ProfileName = null);

/// <summary>The saved placement and nominal dimensions of a rectangular extrusion in an older reference cache.</summary>
/// <param name="Origin">The stored profile origin in cache coordinates, in millimetres.</param>
/// <param name="AxisX">The stored local X direction of the profile.</param>
/// <param name="Displacement">The nominal extrusion vector in millimetres.</param>
/// <param name="XDimension">The stored profile X dimension in millimetres.</param>
/// <param name="YDimension">The stored profile Y dimension in millimetres.</param>
/// <param name="ProfileName">The saved profile name, when present.</param>
public readonly record struct LegacyReferenceRectangularExtrusion(ModelVector3D Origin, ModelVector3D AxisX,
    ModelVector3D Displacement, double XDimension, double YDimension, string? ProfileName = null);

/// <summary>The saved placement and nominal profile of an I-section extrusion in an older reference cache.</summary>
/// <param name="Origin">The stored profile origin in cache coordinates, in millimetres.</param>
/// <param name="AxisX">The stored local X direction of the profile.</param>
/// <param name="Displacement">The nominal extrusion vector in millimetres.</param>
/// <param name="Section">The stored I-section dimensions in millimetres.</param>
/// <param name="ProfileName">The saved profile name, when present.</param>
public readonly record struct LegacyReferenceISectionExtrusion(ModelVector3D Origin, ModelVector3D AxisX,
    ModelVector3D Displacement, ProfileCatalogISection Section, string? ProfileName = null);

/// <summary>The saved placement and nominal profile of an angle extrusion in an older reference cache.</summary>
/// <param name="Origin">The stored profile origin in cache coordinates, in millimetres.</param>
/// <param name="AxisX">The stored local X direction of the profile.</param>
/// <param name="Displacement">The nominal extrusion vector in millimetres.</param>
/// <param name="Section">The stored angle dimensions in millimetres.</param>
/// <param name="RootRadius">The inside radius between the legs, in millimetres.</param>
/// <param name="ProfileName">The saved profile name, when present.</param>
public readonly record struct LegacyReferenceAngleExtrusion(ModelVector3D Origin, ModelVector3D AxisX,
    ModelVector3D Displacement, ModelAngleSection Section, double RootRadius, string? ProfileName = null);

/// <summary>The saved placement and nominal dimensions of a channel extrusion in an older reference cache.</summary>
/// <param name="Origin">The stored profile origin in cache coordinates, in millimetres.</param>
/// <param name="AxisX">The stored local X direction of the profile.</param>
/// <param name="Displacement">The nominal extrusion vector in millimetres.</param>
/// <param name="Depth">The overall profile depth in millimetres.</param>
/// <param name="FlangeWidth">The overall profile width in millimetres.</param>
/// <param name="WebThickness">The web thickness in millimetres.</param>
/// <param name="FlangeThickness">The stored nominal flange thickness in millimetres.</param>
/// <param name="RootRadius">The inside radius between the flanges and the web, in millimetres.</param>
/// <param name="ProfileName">The saved profile name, when present.</param>
public readonly record struct LegacyReferenceChannelExtrusion(ModelVector3D Origin, ModelVector3D AxisX,
    ModelVector3D Displacement, double Depth, double FlangeWidth, double WebThickness, double FlangeThickness,
    double RootRadius, string? ProfileName = null);

/// <summary>The saved placement and name of a custom profile extrusion in an older reference cache.</summary>
/// <remarks>The corresponding geometry and its face contours are available through the instance and definition tables.</remarks>
/// <param name="Origin">The stored profile origin in cache coordinates, in millimetres.</param>
/// <param name="AxisX">The stored local X direction of the profile.</param>
/// <param name="Displacement">The nominal extrusion vector in millimetres.</param>
/// <param name="ProfileName">The saved profile name, when present.</param>
public readonly record struct LegacyReferenceCustomExtrusion(ModelVector3D Origin, ModelVector3D AxisX,
    ModelVector3D Displacement, string? ProfileName = null);

/// <summary>The saved coordinate reference of a project in an older reference cache.</summary>
/// <param name="ObjectId">The saved foreign object key of the project.</param>
/// <param name="Reference">The saved world origin and map coordinates, including the stored axis components.</param>
public readonly record struct LegacyReferenceCoordinateReference(uint ObjectId, TrimBimCoordinateReference Reference);

/// <summary>One labeled straight axis in an older reference cache.</summary>
/// <param name="ObjectId">The saved foreign object key shared by the grid's axes.</param>
/// <param name="Label">The saved axis label, when present.</param>
/// <param name="Start">The start in the geometry definition's local coordinates, in millimetres.</param>
/// <param name="End">The end in the geometry definition's local coordinates, in millimetres.</param>
public readonly record struct LegacyReferenceGridAxis(uint ObjectId, string? Label, ModelVector3D Start, ModelVector3D End);

/// <summary>A reference cache instance whose line definition matches all of its labeled axes.</summary>
/// <param name="Instance">The matched instance, with its placement in cache coordinates.</param>
/// <param name="Axes">The saved axes in attribute order and local millimetres.</param>
public readonly record struct LegacyReferenceGridPlacement(LegacyReferenceInstance Instance, IReadOnlyList<LegacyReferenceGridAxis> Axes);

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

/// <summary>A saved oriented bounding box of a foreign object in an older reference cache.</summary>
/// <param name="Origin">The box frame origin in reference cache coordinates, in metres.</param>
/// <param name="AxisX">The saved X direction in reference cache coordinates.</param>
/// <param name="AxisZ">The saved Z direction in reference cache coordinates.</param>
/// <param name="Minimum">The lower values along the three local axes, in metres.</param>
/// <param name="Maximum">The upper values along the three local axes, in metres.</param>
public readonly record struct LegacyReferenceOrientedBounds(ModelVector3D Origin, ModelVector3D AxisX,
    ModelVector3D AxisZ, ModelVector3D Minimum, ModelVector3D Maximum)
{
    /// <summary>The local Y direction in reference cache coordinates, computed as X crossed with Z.</summary>
    public ModelVector3D AxisY => AxisX.Cross(AxisZ);

    /// <summary>The dimensions along the three local axes, in metres.</summary>
    public ModelVector3D Size => new(Maximum.X - Minimum.X, Maximum.Y - Minimum.Y, Maximum.Z - Minimum.Z);
}

/// <summary>The measurements saved with a foreign object's geometry in an older reference cache.</summary>
/// <param name="Volume">The stored volume in cubic metres.</param>
/// <param name="VolumeCentroid">The stored volume centroid in cache coordinates, in metres.</param>
/// <param name="AxisAlignedBoundsCenter">The center of the cache-aligned bounds, in metres.</param>
public readonly record struct LegacyReferenceObjectMeasurements(double Volume, ModelVector3D VolumeCentroid,
    ModelVector3D AxisAlignedBoundsCenter);

/// <summary>Eight diagonal support planes saved for a foreign object, in cache coordinates.</summary>
/// <remarks>
/// For each outward unit direction n, a plane contains points p for which
/// dot(p - Center, n) equals the corresponding signed offset.
/// Each direction is the indicated triple of signs divided by the square root of three.
/// </remarks>
/// <param name="Center">The center of the axis-aligned bounds, in metres.</param>
/// <param name="PositiveXPositiveYPositiveZ">The +++ plane offset, in metres.</param>
/// <param name="NegativeXPositiveYPositiveZ">The -++ plane offset, in metres.</param>
/// <param name="PositiveXNegativeYPositiveZ">The +-+ plane offset, in metres.</param>
/// <param name="NegativeXNegativeYPositiveZ">The --+ plane offset, in metres.</param>
/// <param name="PositiveXPositiveYNegativeZ">The ++- plane offset, in metres.</param>
/// <param name="NegativeXPositiveYNegativeZ">The -+- plane offset, in metres.</param>
/// <param name="PositiveXNegativeYNegativeZ">The +-- plane offset, in metres.</param>
/// <param name="NegativeXNegativeYNegativeZ">The --- plane offset, in metres.</param>
public readonly record struct LegacyReferenceDiagonalBounds(ModelVector3D Center,
    double PositiveXPositiveYPositiveZ, double NegativeXPositiveYPositiveZ,
    double PositiveXNegativeYPositiveZ, double NegativeXNegativeYPositiveZ,
    double PositiveXPositiveYNegativeZ, double NegativeXPositiveYNegativeZ,
    double PositiveXNegativeYNegativeZ, double NegativeXNegativeYNegativeZ);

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
