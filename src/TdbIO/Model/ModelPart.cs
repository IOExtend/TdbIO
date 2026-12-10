using System.Globalization;

namespace TdbIO;

/// <summary>Represents an individual structural part (steel beam, column, plate, concrete slab, wall, etc.).</summary>
public sealed class ModelPart : ModelObject
{
    internal ModelPart(
        int id,
        Guid guid,
        int type,
        int subtype,
        int phase,
        int? parentId,
        int? assemblyId,
        string name,
        string profile,
        string material,
        string prefix,
        int startNumber,
        int positionNumber,
        int @class,
        string finish,
        ModelPoint? startPoint,
        ModelPoint? endPoint,
        double length,
        ModelCoordsys? coordinateSystem,
        IReadOnlyDictionary<string, string>? stringAttributes = null,
        IReadOnlyDictionary<string, double>? numericAttributes = null,
        long lengthOffset = 0)
        : base(id, guid, type, subtype, phase, parentId, assemblyId, stringAttributes, numericAttributes)
    {
        Name = name ?? string.Empty;
        Profile = profile ?? string.Empty;
        Material = material ?? string.Empty;
        Prefix = prefix ?? string.Empty;
        StartNumber = startNumber;
        PositionNumber = positionNumber;
        Class = @class;
        Finish = finish ?? string.Empty;
        StartPoint = startPoint;
        EndPoint = endPoint;
        Length = length;
        CoordinateSystem = coordinateSystem;
        LengthOffset = lengthOffset;
        Bolts = Array.Empty<ModelBolt>();
        Welds = Array.Empty<ModelWeld>();
    }

    internal long LengthOffset { get; init; }

    /// <summary>The part name (e.g. "BEAM", "COLUMN", "PLATE").</summary>
    public string Name { get; }

    /// <summary>The resolved profile name (e.g. "HEA300", "IPE200", "PL10*150").</summary>
    public string Profile { get; }

    /// <summary>The material grade name (e.g. "S355J2", "S235JR", "C30/37").</summary>
    public string Material { get; }

    /// <summary>The part numbering prefix (e.g. "b", "p").</summary>
    public string Prefix { get; }

    /// <summary>The start number for part numbering.</summary>
    public int StartNumber { get; }

    /// <summary>The stored one-based position within the numbering series.</summary>
    public int PositionNumber { get; }

    /// <summary>The fabrication position used in the part mark, when the series start and stored position are positive.</summary>
    public long? FabricationPositionNumber => StartNumber > 0 && PositionNumber > 0
        ? (long)StartNumber + PositionNumber - 1
        : null;

    /// <summary>The numbering prefix followed by the fabrication position, or the stored position if it cannot be resolved.</summary>
    public string Mark => Prefix + (FabricationPositionNumber ?? PositionNumber).ToString(CultureInfo.InvariantCulture);

    /// <summary>The part display class / color index.</summary>
    public int Class { get; }

    /// <summary>The surface finish description.</summary>
    public string Finish { get; }

    /// <summary>The parent assembly this part belongs to, or <c>null</c> if standalone.</summary>
    public ModelAssembly? Assembly { get; internal set; }

    /// <summary>Whether this part is the main part of its assembly.</summary>
    public bool IsMainPart => Assembly?.MainPart == this;

    /// <summary>The start point coordinate in model space.</summary>
    public ModelPoint? StartPoint { get; }

    /// <summary>The end point coordinate in model space.</summary>
    public ModelPoint? EndPoint { get; }

    /// <summary>The geometric length of the part.</summary>
    public double Length { get; }

    /// <summary>The legacy table 3 lookup by coordinate system identifier. Use <see cref="LocalFrame"/> for the part's frame.</summary>
    public ModelCoordsys? CoordinateSystem { get; }

    /// <summary>The origin and stored axes of the part, or null when the directions could not be resolved.</summary>
    public ModelPartFrame? LocalFrame { get; internal init; }

    internal long? LocalAxesCreationTimeId { get; init; }

    internal long PartRecordTimeId { get; init; }

    /// <summary>True when one active table 119 positioning record resolves and all fields after its ID are zero.</summary>
    public bool HasDefaultPositioning { get; internal init; }

    /// <summary>The unique active table 119 record referenced by the part, or null when unavailable.</summary>
    public PositioningRow? StoredPositioning { get; internal init; }

    internal long? PositioningCreationTimeId { get; init; }

    /// <summary>The center shift for supported positioning of a straight symmetric I-section, or null if unresolved.</summary>
    public ModelISectionPlacement? ISectionPlacement { get; internal init; }

    /// <summary>Resolves the positioned base geometry of an exact parallel-flange I-section from the supplied catalog.</summary>
    public ModelISectionMemberGeometry? ResolveISectionMemberGeometry(ProfileCatalogDocument? profileCatalog) =>
        Internal.StraightMemberFrameReader.ReadISection(this, profileCatalog);

    /// <summary>The dimensions and lower flange placement of a supported tapered PHI section.</summary>
    public ModelTaperedISection? TaperedISection { get; internal init; }

    /// <summary>Resolves the base end contours of a supported straight tapered I-section in model millimetres.</summary>
    public ModelTaperedSectionGeometry? ResolveTaperedISectionGeometry() => Internal.StraightMemberFrameReader.ReadTaperedI(this);

    /// <summary>Resolves the end contours and outward normals after applying supported fittings to a tapered I-section.</summary>
    public ModelFittedTaperedSectionGeometry? ResolveFittedTaperedISectionGeometry() =>
        Internal.SectionEndFittingReader.ReadTaperedI(this);

    /// <summary>The shape catalog GUID of a supported item, when the model stores one.</summary>
    public Guid? CatalogShapeId { get; internal init; }

    /// <summary>The local frame for an unshifted catalog item, when its saved placement is supported.</summary>
    public ModelPartFrame? CatalogShapeFrame { get; internal init; }

    internal bool HasCatalogShapeDepthTwo { get; init; }

    internal (double HeightFactor, double WidthFactor)? CatalogOutlinePosition { get; init; }

    /// <summary>Gets the supported fixed profile cross section when the stored placement agrees with the supplied catalogue.</summary>
    /// <remarks>The local frame origin is the placed start of the section axis.</remarks>
    public ProfileCatalogOutline? GetCatalogOutline(ProfileCatalogDocument? catalog) =>
        Internal.CatalogOutlineMemberReader.Resolve(this, catalog);

    /// <summary>Resolves the supported fixed catalog outline and its extrusion frame in model millimetres.</summary>
    public ModelCatalogOutlineMemberGeometry? ResolveCatalogOutlineMemberGeometry(ProfileCatalogDocument? catalog) =>
        Internal.CatalogOutlineMemberReader.ResolveMember(this, catalog);

    /// <summary>The parsed parametric profile of a straight part whose stored profile prefix names a supported family.</summary>
    /// <remarks>See <see cref="ModelParametricProfile"/> for the supported name forms.</remarks>
    public ModelParametricProfile? ParametricProfile { get; internal init; }

    internal ModelRectangularSectionPlacement? ParametricProfilePlacement { get; init; }

    /// <summary>Resolves the parametric profile outline and its extrusion frame in model millimetres.</summary>
    /// <remarks>
    /// The stored K10 origin must agree with the section envelope centre given by the K13 reference axis and the
    /// positioning record. The outline is returned in <see cref="ModelCatalogOutlineMemberGeometry.Outline"/>.
    /// </remarks>
    public ModelCatalogOutlineMemberGeometry? ResolveParametricProfileMemberGeometry() =>
        Internal.StraightMemberFrameReader.ReadParametricProfile(this);

    /// <summary>The circular dimensions of a supported straight section or centered round polybeam.</summary>
    public ModelRoundSection? RoundSection { get; internal init; }

    /// <summary>The verified signed center offset along local Z in millimetres for a depth-shifted solid round part.</summary>
    public double? RoundSectionDepthOffset { get; internal init; }

    /// <summary>Resolves the base geometry of a supported straight round member in model millimetres.</summary>
    /// <param name="profileCatalog">An optional catalog for exact circular hollow sections when the part has no saved section.</param>
    /// <returns>The positioned circular section and centers, or null when the section or its placement is unsupported.</returns>
    public ModelRoundMemberGeometry? ResolveRoundMemberGeometry(ProfileCatalogDocument? profileCatalog = null) =>
        Internal.StraightMemberFrameReader.ReadRound(this, profileCatalog);

    /// <summary>Resolves both end faces of a straight circular member with effective fittings.</summary>
    public ModelFittedRoundMemberGeometry? ResolveFittedRoundMemberGeometry(ProfileCatalogDocument? profileCatalog = null) =>
        Internal.SectionEndFittingReader.ReadRound(this, profileCatalog);

    /// <summary>Assigns unambiguous fitting planes to the ends of the saved straight reference axis.</summary>
    /// <remarks>The newest saved fitting relationship takes precedence at each end.
    /// Fittings with indistinguishable creation times must describe the same plane.
    /// The assignment precedes the section geometry checks needed to apply the fittings.</remarks>
    /// <returns>The start and end operations, or null when the reference axis or assignment is unresolved.</returns>
    public ModelEndFittings? ResolveEndFittings() => Internal.SectionEndFittingReader.Read(this);

    /// <summary>Resolves displacements for both ends of a placed straight polygonal extrusion.</summary>
    /// <param name="endVertices">All boundary vertices of both base end faces in model millimetres, including inner
    /// contours if present. Vertices may repeat or be supplied in any order.</param>
    /// <returns>The fit if the vertices lie on two end faces and the assigned planes move them without crossing;
    /// otherwise null.</returns>
    public ModelStraightSectionFit? ResolveStraightSectionFit(IReadOnlyList<ModelVector3D> endVertices) =>
        Internal.SectionEndFittingReader.ReadStraightSection(this, endVertices);

    /// <summary>The nominal dimensions of a supported parametric L section on a straight part.</summary>
    public ModelAngleSection? AngleSection { get; internal init; }

    /// <summary>Offsets of the outside corner and end faces for a supported angle section placement.</summary>
    public ModelAngleSectionPlacement? AngleSectionPlacement { get; internal init; }

    /// <summary>Resolves the nominal positioned section of a supported straight angle member before cuts and fittings.</summary>
    public ModelAngleMemberGeometry? ResolveAngleMemberGeometry() => Internal.StraightMemberFrameReader.ReadAngle(this);

    /// <summary>Resolves the positioned angle and its root and toe arcs before cuts and fittings.</summary>
    /// <param name="profileCatalog">An optional catalog matched by exact profile name. For parametric angles,
    /// the catalog section must also match the saved dimensions.</param>
    /// <returns>The geometry from the matching catalog or a confirmed parametric profile,
    /// or null when placement or corner geometry is unresolved.</returns>
    public ModelAngleProfileGeometry? ResolveAngleProfileGeometry(ProfileCatalogDocument? profileCatalog = null) =>
        Internal.StraightMemberFrameReader.ReadAngleProfile(this, profileCatalog);

    /// <summary>The positioned stock of a supported PCTRI footing, before cuts and fittings.</summary>
    public ModelFlaredFootingGeometry? FlaredFootingGeometry { get; internal init; }

    /// <summary>The dimensions of a supported straight or swept solid rectangular section.</summary>
    public ModelRectangularSection? RectangularSection { get; internal init; }

    /// <summary>The two rectangular end sections of a supported PRMD cutting operand.</summary>
    public ModelTaperedRectangularSection? TaperedRectangularSection { get; internal init; }

    /// <summary>Resolves the placed end contours of a supported tapered rectangular cutting operand in model millimetres.</summary>
    public ModelTaperedSectionGeometry? ResolveTaperedRectangularCutGeometry() =>
        Internal.StraightMemberFrameReader.ReadTaperedRectangularCut(this);

    /// <summary>Offsets of the center and end faces for a supported rectangular section placement.</summary>
    public ModelRectangularSectionPlacement? RectangularSectionPlacement { get; internal init; }

    /// <summary>Resolves the base geometry of a supported straight rectangular member before cuts and fittings.</summary>
    public ModelRectangularMemberGeometry? ResolveRectangularMemberGeometry() => Internal.StraightMemberFrameReader.ReadRectangle(this);

    /// <summary>Resolves the end contours and outward normals of a straight rectangular section with effective fittings.</summary>
    public ModelFittedRectangularMemberGeometry? ResolveFittedRectangularMemberGeometry() =>
        Internal.SectionEndFittingReader.ReadRectangle(this);

    /// <summary>Resolves the finite prism of a supported straight rectangular cutting operand in model millimetres.</summary>
    /// <returns>The placed prism, or null when the stored section and reference geometry do not agree.</returns>
    public ModelRectangularMemberGeometry? ResolveRectangularCutGeometry() => Internal.StraightMemberFrameReader.ReadRectangularCut(this);

    /// <summary>Resolves a centered straight rectangular tube using an exact section from the supplied catalog.</summary>
    /// <returns>The base geometry in model millimetres, or null when the section or placement is unresolved.</returns>
    public ModelRectangularHollowMemberGeometry? ResolveRectangularHollowMemberGeometry(ProfileCatalogDocument? profileCatalog) =>
        Internal.StraightMemberFrameReader.ReadRectangularHollow(this, profileCatalog);

    /// <summary>The center offsets for a supported rectangular section on a horizontal polybeam arc.</summary>
    public ModelPolybeamRectangularPlacement? PolybeamRectangularPlacement { get; internal init; }

    /// <summary>Resolves the two circular boundaries of a supported horizontal rectangular polybeam.</summary>
    /// <param name="applyFittings">Whether to resolve the stored vertical fittings at the reference endpoints.</param>
    /// <returns>The geometry in model millimetres, or null when the path or placement is unsupported.
    /// An unresolved fit leaves the boundaries at their reference angles.</returns>
    public ModelRectangularPolybeamGeometry? ResolveRectangularPolybeamGeometry(bool applyFittings = true) =>
        Internal.RectangularPolybeamGeometryReader.Read(this, applyFittings);

    /// <summary>The supported placement of a straight UPE or MC channel, or null when unresolved.</summary>
    public ModelChannelSectionPlacement? ChannelSectionPlacement { get; internal init; }

    /// <summary>Resolves a straight channel using an exact section from the supplied catalog.</summary>
    /// <returns>The base geometry in model millimetres, or null when the section or placement is unresolved.</returns>
    public ModelChannelMemberGeometry? ResolveChannelMemberGeometry(ProfileCatalogDocument? profileCatalog) =>
        Internal.StraightMemberFrameReader.ReadChannel(this, profileCatalog);

    /// <summary>The resolved geometry root and its stored point list, when available.</summary>
    public ModelPartGeometry? StoredGeometry { get; internal init; }

    /// <summary>The open reference path of a supported polybeam or cut operand, when resolved.</summary>
    public ModelPolybeamPath? PolybeamPath { get; internal init; }

    /// <summary>Resolves the circular sweep and any tangent legs of a supported round polybeam.</summary>
    /// <returns>The stock geometry in model millimetres, or null when the path and section do not define a supported sweep.</returns>
    public ModelRoundPolybeamGeometry? ResolveRoundPolybeamGeometry()
    {
        if (PolybeamPath is not { } path || RoundSection is not { InnerDiameter: >= 0 } section ||
            !(path.Arc.Radius > section.OuterDiameter / 2 && section.OuterDiameter > section.InnerDiameter) ||
            !double.IsFinite(path.Arc.Radius) || path.Arc.SweepRadians is not (> 0 and <= Math.Tau))
            return null;

        if (section.InnerDiameter == 0 && (Type != 2 || Subtype != 2 ||
            Math.Abs(path.Arc.SweepRadians - Math.PI / 2) > 1e-8))
            return null;

        int first = path.Arc.StartVertexIndex;
        if (first < 0 || first >= path.Vertices.Count - 1)
            return null;

        return new ModelRoundPolybeamGeometry(section, path.Arc, path.Vertices[first], path.Vertices[first + 1],
            first > 0 ? path.Vertices[0] : null, path.Vertices.Count > first + 2 ? path.Vertices[^1] : null);
    }

    /// <summary>The resolved solid operations that target this part in relation row order.</summary>
    public IReadOnlyList<ModelPartGeometryOperation> GeometryOperations { get; internal set; } = [];

    /// <summary>Whether this part record is the operand of a resolved part cut.</summary>
    public bool IsCuttingOperand { get; internal set; }

    /// <summary>The face contours of a supported base plate or plate-shaped cut operand.</summary>
    public ModelPlateGeometry? CenteredPlateGeometry { get; internal init; }

    /// <summary>The reconstructed stock of a supported sharp bent plate.</summary>
    public ModelBentPlateGeometry? BentPlateGeometry { get; internal init; }

    /// <summary>Whether the inner miter of a supported sharp fold extends beyond the outgoing leg.</summary>
    public bool HasOverlappingBentPlateFold { get; internal init; }

    internal ModelPlateGeometry? NumericPlateGeometry { get; init; }

    /// <summary>
    /// Returns the reconstructed base plate or plate-shaped cut operand. For supported plates with an exact numeric profile,
    /// the number is treated as thickness when it is absent from the supplied model catalog.
    /// </summary>
    public ModelPlateGeometry? GetCenteredPlateGeometry(ProfileCatalogDocument? profileCatalog) =>
        CenteredPlateGeometry ??
        (NumericPlateGeometry is { } slab && profileCatalog?.ContainsExactName(Profile) == false ? slab : null);

    /// <summary>All bolts connected to this part.</summary>
    public IReadOnlyList<ModelBolt> Bolts { get; internal set; }

    /// <summary>All welds connected to this part.</summary>
    public IReadOnlyList<ModelWeld> Welds { get; internal set; }

    /// <inheritdoc/>
    public override string ToString() => $"Part #{Id} '{Name}' {Profile} ({Material}) Mark={Mark}";
}

/// <summary>The coordinate frame stored for a model part.</summary>
/// <param name="Origin">The position of the local origin in model millimetres.</param>
/// <param name="Axes">The two stored axis vectors and their attribute identifier.</param>
public readonly record struct ModelPartFrame(ModelVector3D Origin, CoordsysAxesRow Axes);
