namespace TdbIO;

/// <summary>Represents a bolt group connecting two or more parts.</summary>
public sealed class ModelBolt : ModelObject
{
    internal ModelBolt(
        int id,
        Guid guid,
        int type,
        int subtype,
        int phase,
        int? parentId,
        int? assemblyId,
        ModelPoint? firstPoint,
        ModelPoint? secondPoint,
        IReadOnlyList<ModelBoltHole> holes,
        IReadOnlyList<ModelPoint> positions,
        IReadOnlyDictionary<string, string>? stringAttributes = null,
        IReadOnlyDictionary<string, double>? numericAttributes = null)
        : base(id, guid, type, subtype, phase, parentId, assemblyId, stringAttributes, numericAttributes)
    {
        FirstPoint = firstPoint;
        SecondPoint = secondPoint;
        Holes = holes ?? Array.Empty<ModelBoltHole>();
        Positions = positions ?? Array.Empty<ModelPoint>();
        ConnectedParts = Array.Empty<ModelPart>();
    }

    /// <summary>The first reference point / origin of the bolt group.</summary>
    public ModelPoint? FirstPoint { get; }

    /// <summary>The second reference point / direction of the bolt group.</summary>
    public ModelPoint? SecondPoint { get; }

    /// <summary>The parts connected through the bolt holes.</summary>
    public IReadOnlyList<ModelPart> ConnectedParts { get; internal set; }

    /// <summary>The individual holes penetrating the connected parts.</summary>
    public IReadOnlyList<ModelBoltHole> Holes { get; }

    /// <summary>The intermediate coordinates from table 142, in row and endpoint order.</summary>
    public IReadOnlyList<ModelPoint> Positions { get; }

    /// <summary>The stored intermediate point pairs and row counts, in table 142 order.</summary>
    public IReadOnlyList<ModelBoltHoleSpan> HoleSpans { get; internal init; } = [];

    /// <summary>The paired boundaries of part penetrations in hole-number order, when the stored rows agree.</summary>
    public IReadOnlyList<ModelBoltPenetration> Penetrations { get; internal init; } = [];

    internal (long Earliest, long Latest) HoleCreationTimeIds { get; init; }

    /// <summary>The saved table 36 point list reference, or null when the bolt row has no positive list identifier.</summary>
    public ModelBoltPointList? StoredPointList { get; internal init; }

    /// <summary>The unique active table 119 record referenced by the bolt group, or null when unavailable.</summary>
    public PositioningRow? StoredPositioning { get; internal init; }

    /// <summary>The unique active table 108 attribute record referenced by the bolt group, or null when unavailable.</summary>
    public BoltAttrRow? StoredAttributes { get; internal init; }

    /// <summary>The saved special hole settings in table 108 order, or an empty list when the record has no settings.</summary>
    public IReadOnlyList<ModelBoltHoleSetting> HoleSettings { get; internal init; } = [];

    /// <summary>Resolves the stored local frame when reference passages through supported part sections select one orientation.</summary>
    /// <returns>A model-space transform including the saved shifts, or null when the frame is unresolved.</returns>
    public ModelBoltFrame? ResolveLocalFrame() => Internal.BoltReferenceFrameReader.Resolve(this);

    /// <summary>Resolves the bolt frame, also checking linked I-sections and angles from the supplied profile catalog.</summary>
    public ModelBoltFrame? ResolveLocalFrame(ProfileCatalogDocument? profileCatalog) =>
        Internal.BoltReferenceFrameReader.Resolve(this, profileCatalog);

    /// <summary>Intersects the individual stored bolt axes with the linked, straight-edged base plates
    /// whose faces match the stored reference penetration.</summary>
    /// <remarks>The intersections describe the base plate contours before cuts and do not include hole diameters.
    /// Unresolved axes, unsupported points and contacts at the contour boundary are omitted.</remarks>
    /// <returns>The intersections in stored point order, then in first reference order within each point.</returns>
    public IReadOnlyList<ModelBoltPlatePassage> ResolvePlatePassages() =>
        Internal.BoltReferenceFrameReader.ResolvePlatePassages(this);

    /// <summary>Intersects individual stored bolt axes with the uncut geometry of supported linked parts.</summary>
    /// <remarks>Includes straight-edged plates, straight rectangular members and confirmed parametric angle members.
    /// Omits unsupported points, unresolved geometry and boundary-only contacts.</remarks>
    /// <returns>The intersections in stored point order, then in first confirmed reference order within each point.
    /// Separate segments through one part follow descending local Z.</returns>
    public IReadOnlyList<ModelBoltBasePassage> ResolveBasePassages() =>
        Internal.BoltReferenceFrameReader.ResolveBasePassages(this);

    /// <summary>Intersects individual bolt axes with supported base geometry, including exact catalog I-sections and angles.</summary>
    public IReadOnlyList<ModelBoltBasePassage> ResolveBasePassages(ProfileCatalogDocument? profileCatalog) =>
        Internal.BoltReferenceFrameReader.ResolveBasePassages(this, profileCatalog);

    /// <summary>Resolves material intervals through a split plate and its linked neighbour when the stored references
    /// confirm the axis and both mirrored frames produce the same world-space intervals.</summary>
    public IReadOnlyList<ModelBoltSplitPlatePassage> ResolveSplitPlatePassages() =>
        Internal.BoltReferenceFrameReader.ResolveSplitPlatePassages(this);

    /// <summary>Resolves the confirmed bolt passages using the supported base geometry or a split-plate layout.</summary>
    /// <param name="profileCatalog">An optional catalog for exact section geometry.</param>
    /// <returns>The base passages when available, otherwise the split-plate passages. Each set retains its native order.</returns>
    public IReadOnlyList<ModelBoltPassage> ResolvePassages(ProfileCatalogDocument? profileCatalog = null) =>
        Internal.BoltReferenceFrameReader.ResolvePassages(this, profileCatalog);

    /// <summary>Resolves the bolt passages and the analytic opening rims on supported planar faces.</summary>
    /// <remarks>Rims use the saved diameter and tolerance for round holes. Each rim is centred on the
    /// corresponding endpoint of the confirmed passage and uses its base or split-plate face before boundary clipping.
    /// Supported centered slots also use the saved X or Y extension.</remarks>
    /// <param name="profileCatalog">An optional catalog for exact section geometry.</param>
    public ModelBoltHoleGeometry ResolveHoleGeometry(ProfileCatalogDocument? profileCatalog = null) =>
        Internal.BoltReferenceFrameReader.ResolveHoleGeometry(this, profileCatalog);

    /// <summary>The assembly this bolt belongs to, or <c>null</c> if not set.</summary>
    public ModelAssembly? Assembly { get; internal set; }

    /// <inheritdoc/>
    public override string ToString() => $"Bolt #{Id} ({Guid}) Holes={Holes.Count} ConnectedParts={ConnectedParts.Count}";
}

/// <summary>A saved point list referenced by a bolt group.</summary>
/// <param name="Id">The list identifier stored in the bolt row.</param>
/// <param name="Points">The ordered points in their stored coordinate frame, or null when the list is unavailable.</param>
public readonly record struct ModelBoltPointList(int Id, IReadOnlyList<GeometryListPoint>? Points);

/// <summary>A single hole in a connected part penetrated by a bolt group.</summary>
/// <param name="No">The hole index in the group.</param>
/// <param name="PartId">The identifier of the penetrated part.</param>
/// <param name="Part">The resolved penetrated part, or <c>null</c> if not found.</param>
/// <param name="PointZ">The Z offset along the bolt axis.</param>
/// <param name="Length">The grip length in this part.</param>
/// <param name="LongHoleDir">Slotted hole direction.</param>
/// <param name="LongHoleType">Slotted hole type.</param>
/// <param name="ShorteningLength">Hole shortening length.</param>
public readonly record struct ModelBoltHole(
    int No,
    int PartId,
    ModelPart? Part,
    double PointZ,
    double Length,
    int LongHoleDir,
    int LongHoleType,
    double ShorteningLength)
{
    internal long Offset { get; init; }

    /// <inheritdoc/>
    public override string ToString() => $"Hole #{No} in Part #{PartId} Grip={Length:F1}";
}
