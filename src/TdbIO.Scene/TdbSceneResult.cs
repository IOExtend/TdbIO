using IOScene;

namespace TdbIO.Scene;

/// <summary>
/// The result of <see cref="TdbSceneReader"/>: the scene and what happened to the model's data.
/// </summary>
public sealed class TdbSceneResult
{
    internal TdbSceneResult(
        SceneDocument document,
        IReadOnlyList<SceneDiagnostic> diagnostics,
        IReadOnlyList<TdbGeometryDiagnostic> geometryDiagnostics,
        int elementCount,
        int elementsWithGeometry,
        int partCount,
        int centeredPlateCount,
        int catalogISectionCount,
        int roundSectionCount,
        int rectangularHollowSectionCount,
        int catalogAngleSectionCount,
        int rectangularSectionCount,
        int catalogChannelSectionCount,
        int taperedISectionCount,
        int catalogShapeCount,
        int parametricAngleSectionCount,
        int catalogOutlineCount,
        int straightReinforcementCount,
        int bentReinforcementCount,
        int straightReinforcementGroupCount,
        int bentReinforcementGroupCount,
        int boltPassageGroupCount)
    {
        Document = document;
        Diagnostics = diagnostics;
        GeometryDiagnostics = geometryDiagnostics;
        ElementCount = elementCount;
        ElementsWithGeometry = elementsWithGeometry;
        PartCount = partCount;
        CenteredPlateCount = centeredPlateCount;
        CatalogISectionCount = catalogISectionCount;
        RoundSectionCount = roundSectionCount;
        RectangularHollowSectionCount = rectangularHollowSectionCount;
        CatalogAngleSectionCount = catalogAngleSectionCount;
        RectangularSectionCount = rectangularSectionCount;
        CatalogChannelSectionCount = catalogChannelSectionCount;
        TaperedISectionCount = taperedISectionCount;
        CatalogShapeCount = catalogShapeCount;
        ParametricAngleSectionCount = parametricAngleSectionCount;
        CatalogOutlineCount = catalogOutlineCount;
        StraightReinforcementCount = straightReinforcementCount;
        BentReinforcementCount = bentReinforcementCount;
        StraightReinforcementGroupCount = straightReinforcementGroupCount;
        BentReinforcementGroupCount = bentReinforcementGroupCount;
        BoltPassageGroupCount = boltPassageGroupCount;
    }

    /// <summary>The scene, in metres with Z up.</summary>
    public SceneDocument Document { get; }

    /// <summary>Saved viewpoint clipping bounds in metres, keyed by scene viewpoint ID.</summary>
    public IReadOnlyDictionary<string, BoundingBox3d> ViewpointBounds { get; internal init; } =
        System.Collections.ObjectModel.ReadOnlyDictionary<string, BoundingBox3d>.Empty;

    /// <summary>Hidden native scene element IDs, keyed by the saved viewpoint ID.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<long>> ViewpointHiddenElements { get; internal init; } =
        System.Collections.ObjectModel.ReadOnlyDictionary<string, IReadOnlyList<long>>.Empty;

    /// <summary>Findings of the conversion.</summary>
    public IReadOnlyList<SceneDiagnostic> Diagnostics { get; }

    /// <summary>Findings about the geometry of the parts: the proxy boxes with default dimensions and the parts that got
    /// no mesh.</summary>
    public IReadOnlyList<TdbGeometryDiagnostic> GeometryDiagnostics { get; }

    /// <summary>The exact factor applied to every coordinate: Tekla millimetres to metres (0.001).</summary>
    public double MetresPerUnit => 0.001;

    /// <summary>Number of converted Tekla model elements, with or without geometry (excluding model root).</summary>
    public int ElementCount { get; }

    /// <summary>Number of converted elements that have geometry, including reconstructed parts and proxy boxes.</summary>
    public int ElementsWithGeometry { get; }

    /// <summary>Number of parts with meshes reconstructed from their centered base plate contours.</summary>
    public int CenteredPlateCount { get; }

    /// <summary>Number of parts extruded from a supported I-section of the supplied profile catalog.</summary>
    public int CatalogISectionCount { get; }

    /// <summary>Number of parts with reconstructed solid or hollow circular sections.</summary>
    public int RoundSectionCount { get; }

    /// <summary>Number of parts extruded from a rectangular hollow section of the supplied profile catalog.</summary>
    public int RectangularHollowSectionCount { get; }

    /// <summary>Number of parts extruded from a supported angle section of the supplied profile catalog.</summary>
    public int CatalogAngleSectionCount { get; }

    /// <summary>Number of parts extruded from a supported parametric angle without catalog radii.</summary>
    public int ParametricAngleSectionCount { get; }

    /// <summary>Number of parts whose native solid rectangular sections were extruded or swept.</summary>
    public int RectangularSectionCount { get; }

    /// <summary>Number of parts extruded from a parallel channel of the supplied profile catalog.</summary>
    public int CatalogChannelSectionCount { get; }

    /// <summary>Number of parts extruded from a supported native tapered I-section.</summary>
    public int TaperedISectionCount { get; }

    /// <summary>Number of parts drawn from their catalog shape geometry.</summary>
    public int CatalogShapeCount { get; }

    /// <summary>Number of parts extruded from a fixed outline of the supplied profile catalogue.</summary>
    public int CatalogOutlineCount { get; }

    /// <summary>Number of straight single bars drawn using an actual catalog diameter.</summary>
    public int StraightReinforcementCount { get; }

    /// <summary>Number of supported bent single bars drawn using an actual catalog diameter.</summary>
    public int BentReinforcementCount { get; }

    /// <summary>Number of supported straight reinforcement groups drawn using an actual catalog diameter.</summary>
    public int StraightReinforcementGroupCount { get; }

    /// <summary>Number of supported bent reinforcement groups drawn using an actual catalog diameter.</summary>
    public int BentReinforcementGroupCount { get; }

    /// <summary>Number of bolt groups drawn with line segments along confirmed base-geometry passages.</summary>
    public int BoltPassageGroupCount { get; }

    /// <summary>Number of parts represented by rectangular proxy boxes.</summary>
    public int ProxyBoxCount =>
        ElementsWithGeometry - CenteredPlateCount - CatalogISectionCount - RoundSectionCount
            - RectangularHollowSectionCount - CatalogAngleSectionCount - RectangularSectionCount - CatalogChannelSectionCount
            - TaperedISectionCount - CatalogShapeCount - ParametricAngleSectionCount - CatalogOutlineCount
            - StraightReinforcementCount - BentReinforcementCount - StraightReinforcementGroupCount - BentReinforcementGroupCount
            - BoltPassageGroupCount;

    /// <summary>Number of converted parts, with or without geometry.</summary>
    public int PartCount { get; }

    /// <summary>Number of unique geometries in the scene.</summary>
    public int GeometryCount => Document.Geometries.Count;
}
