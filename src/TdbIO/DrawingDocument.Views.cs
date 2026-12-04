using TdbIO.Internal;

namespace TdbIO;

public sealed partial class DrawingDocument
{
    private const int ModelObjectReferenceSectionOrdinal = 3;
    private const int ModelObjectReferenceRowSize = 664;
    private const int ViewSectionOrdinal = 4;
    private const int ViewRowSize = 4740;
    private const int ViewModelObjectGuidOffset = 25;
    private const int FirstViewCoordinateSystemOffset = 49;
    private const int FirstViewPlanarBoundsOffset = 121;
    private const int SecondViewCoordinateSystemOffset = 169;
    private const int SecondViewPlanarBoundsOffset = 241;
    private const int FirstViewPositionOffset = 353;
    private const int ViewScaleOffset = 385;
    private const int ViewShorteningGapOffset = 409;
    private const int SecondViewPositionOffset = 1337;
    private const int MarkSectionOrdinal = 6;
    private const int MarkRowSize = 584;
    private const int ViewShorteningSectionOrdinal = 8;
    private const int ViewShorteningRowSize = 32;
    private const int ViewPlacementLinkSectionOrdinal = 45;
    private const int ViewPlacementLinkRowSize = 60;
    private const string ViewPropertyPresetKey = "gr_cl_view_prop";
    private static readonly int[] MarkTextOffsets = [409, 413, 417, 429, 433];
    private static readonly int[] ViewLabelTextOffsets = [2793, 2797, 2801, 2805];

    /// <summary>Reads model object references from drawing records with type code 259.</summary>
    /// <returns>References in file order, with the stored view numbers and object GUIDs.</returns>
    /// <exception cref="InvalidDataException">A section through the model object reference section or one of its records is malformed.</exception>
    public IEnumerable<DrawingModelObjectReference> ReadModelObjectReferences()
    {
        DrawingSection section = ReadSection(ModelObjectReferenceSectionOrdinal, ModelObjectReferenceRowSize,
            "model object reference");
        long start = section.Offset + SectionHeaderLength;
        for (int offset = 0; offset < section.Rows.Length; offset += ModelObjectReferenceRowSize + 1)
        {
            long row = start + offset;
            if (Bytes.U32(_payload, row + 1) != 259)
                throw FormatError.At("unexpected drawing model object reference type", row + 1);
            yield return new DrawingModelObjectReference(row, Bytes.U32(_payload, row + 5), Bytes.U32(_payload, row + 9),
                Bytes.Guid(_payload, row + 17));
        }
    }

    /// <summary>Reads the drawing views in file order.</summary>
    /// <returns>The stored view identifiers and numbers.</returns>
    /// <exception cref="InvalidDataException">A section through the view section or one of its records is malformed.</exception>
    public IEnumerable<DrawingView> ReadViews()
    {
        DrawingSection section = ReadSection(ViewSectionOrdinal, ViewRowSize, "view");
        long start = section.Offset + SectionHeaderLength;
        for (int offset = 0; offset < section.Rows.Length; offset += ViewRowSize + 1)
        {
            long row = start + offset;
            if (Bytes.U32(_payload, row + 1) != 260)
                throw FormatError.At("unexpected drawing view type", row + 1);
            yield return new DrawingView(row, Bytes.U32(_payload, row + 5), Bytes.U32(_payload, row + 9));
        }
    }

    /// <summary>Reads the view placement links stored in drawing section 45 in file order.</summary>
    /// <returns>View numbers, relative directions on paper, and the original trailing bytes.</returns>
    /// <exception cref="InvalidDataException">A section through the view placement section or one of its rows is malformed.</exception>
    public IEnumerable<DrawingViewPlacementLink> ReadViewPlacementLinks()
    {
        DrawingSection section = ReadSection(ViewPlacementLinkSectionOrdinal, ViewPlacementLinkRowSize, "view placement link");
        const int prefixSize = 5 * sizeof(uint);
        long start = section.Offset + SectionHeaderLength;
        for (int offset = 0; offset < section.Rows.Length; offset += ViewPlacementLinkRowSize + 1)
        {
            long row = start + offset;
            yield return new DrawingViewPlacementLink(row, Bytes.U32(_payload, row + 1), Bytes.U32(_payload, row + 5),
                Bytes.U32(_payload, row + 9), (DrawingViewPlacementDirection)Bytes.U32(_payload, row + 13),
                Bytes.U32(_payload, row + 17),
                section.Rows.Slice(offset + 1 + prefixSize, ViewPlacementLinkRowSize - prefixSize));
        }
    }

    /// <summary>Reads the stored X-axis shortening intervals in drawing section 8 in file order.</summary>
    /// <returns>View numbers, interval boundaries in view coordinates and the original reserved fields.</returns>
    /// <exception cref="InvalidDataException">A section through the shortening section or one of its records is malformed.</exception>
    public IEnumerable<DrawingViewShorteningInterval> ReadViewShorteningIntervals()
    {
        DrawingSection section = ReadSection(ViewShorteningSectionOrdinal, ViewShorteningRowSize, "view shortening");
        long start = section.Offset + SectionHeaderLength;
        for (int offset = 0; offset < section.Rows.Length; offset += ViewShorteningRowSize + 1)
        {
            long row = start + offset;
            double startX = ReadFiniteCoordinate(row + 17, "drawing view shortening start");
            double endX = ReadFiniteCoordinate(row + 25, "drawing view shortening end");
            if (endX < startX)
                throw FormatError.At("drawing view shortening end precedes start", row + 25);

            yield return new DrawingViewShorteningInterval(row, Bytes.U32(_payload, row + 1),
                Bytes.U32(_payload, row + 5), Bytes.U32(_payload, row + 9), Bytes.U32(_payload, row + 13),
                startX, endX);
        }
    }

    /// <summary>Reads the stored links from views to the text chains that describe their labels.</summary>
    /// <returns>Nonzero text links in view and field order.</returns>
    /// <exception cref="InvalidDataException">A section through the view section or a view record is malformed.</exception>
    public IEnumerable<DrawingViewLabelLink> ReadViewLabelLinks()
    {
        foreach (DrawingView view in ReadViews())
        {
            foreach (int field in ViewLabelTextOffsets)
            {
                uint head = Bytes.U32(_payload, view.Offset + field);
                if (head != 0)
                    yield return new DrawingViewLabelLink(view, field, head);
            }
        }
    }

    /// <summary>Reads the stored view geometry and associated model object GUIDs in view order.</summary>
    /// <returns>View records with coordinate systems, planar bounds, scale, stored positions and shortening gaps.</returns>
    /// <exception cref="InvalidDataException">The view section, a view record, or a stored geometry field is malformed.</exception>
    public IEnumerable<DrawingViewGeometry> ReadViewGeometry()
    {
        foreach (DrawingView view in ReadViews())
        {
            long scaleOffset = view.Offset + ViewScaleOffset;
            double scale = Bytes.F64(_payload, scaleOffset);
            if (!double.IsFinite(scale) || scale <= 0)
                throw FormatError.At("drawing view scale must be positive and finite", scaleOffset);

            Guid modelObjectGuid = Bytes.Guid(_payload, view.Offset + ViewModelObjectGuidOffset);
            yield return new DrawingViewGeometry(view, ReadViewCoordinateSystem(view.Offset + FirstViewCoordinateSystemOffset),
                ReadViewCoordinateSystem(view.Offset + SecondViewCoordinateSystemOffset), scale)
            {
                FirstPlanarBounds = ReadViewPlanarBounds(view.Offset + FirstViewPlanarBoundsOffset),
                SecondPlanarBounds = ReadViewPlanarBounds(view.Offset + SecondViewPlanarBoundsOffset),
                ModelObjectGuid = modelObjectGuid == Guid.Empty ? null : modelObjectGuid,
                Field353 = ReadViewPosition(view.Offset + FirstViewPositionOffset),
                Field1337 = ReadViewPosition(view.Offset + SecondViewPositionOffset),
                StoredShorteningGap = Bytes.F64(_payload, view.Offset + ViewShorteningGapOffset),
            };
        }
    }

    private DrawingViewCoordinateSystem? ReadViewCoordinateSystem(long offset)
    {
        var frame = ReadCoordinateSystem(offset, "drawing view coordinate");
        return frame == default ? null : frame;
    }

    private DrawingPoint2D ReadViewPosition(long offset) =>
        new(ReadFiniteViewCoordinate(offset), ReadFiniteViewCoordinate(offset + sizeof(double)));

    private DrawingPlanarBounds? ReadViewPlanarBounds(long offset)
    {
        long maxXOffset = offset + sizeof(double);
        long maxYOffset = offset + 3 * sizeof(double);
        double minX = ReadFiniteViewCoordinate(offset);
        double maxX = ReadFiniteViewCoordinate(maxXOffset);
        double minY = ReadFiniteViewCoordinate(offset + 2 * sizeof(double));
        double maxY = ReadFiniteViewCoordinate(maxYOffset);
        if (maxX < minX) throw FormatError.At("drawing view maximum X precedes minimum X", maxXOffset);
        if (maxY < minY) throw FormatError.At("drawing view maximum Y precedes minimum Y", maxYOffset);

        var bounds = new DrawingPlanarBounds(minX, maxX, minY, maxY);
        return bounds == default ? null : bounds;
    }

    private double ReadFiniteViewCoordinate(long offset) => ReadFiniteCoordinate(offset, "drawing view coordinate");

    /// <summary>Reads the stored property preset names assigned to drawing views.</summary>
    /// <returns>Assignments in text property link order. Only links with a nonzero view number are eligible.</returns>
    /// <exception cref="InvalidDataException">The view or text property data is malformed, IDs are ambiguous,
    /// or a link to a text property or preset view is missing its target.</exception>
    public IEnumerable<DrawingViewPropertyPreset> ReadViewPropertyPresets()
    {
        var properties = new Dictionary<uint, DrawingTextProperty>();
        foreach (DrawingTextProperty property in ReadTextProperties())
        {
            if (!properties.TryAdd(property.Id, property))
                throw FormatError.At("repeated drawing text property identifier", property.Offset + 1);
        }

        var views = new Dictionary<uint, DrawingView>();
        foreach (DrawingView view in ReadViews())
        {
            if (!views.TryAdd(view.Number, view))
                throw FormatError.At("repeated drawing view number", view.Offset + 9);
        }

        foreach (DrawingPropertyLink link in ReadTextPropertyLinks())
        {
            if (!properties.TryGetValue(link.PropertyId, out DrawingTextProperty property))
                throw FormatError.At("drawing text property link has no target", link.Offset + 5);
            if (property.Name != ViewPropertyPresetKey || link.ScopeId == 0) continue;
            if (!views.TryGetValue(link.ScopeId, out DrawingView view))
                throw FormatError.At("drawing view property preset has no view", link.Offset + 9);

            yield return new DrawingViewPropertyPreset(view, link, property.Value);
        }
    }

    /// <summary>Reads the stored text links of drawing records with type code 264.</summary>
    /// <returns>The links in row and field order. Resolve their view numbers and text IDs within this drawing.</returns>
    /// <exception cref="InvalidDataException">A section through the mark section or one of its records is malformed.</exception>
    public IEnumerable<DrawingMarkTextLink> ReadMarkTextLinks()
    {
        DrawingSection section = ReadSection(MarkSectionOrdinal, MarkRowSize, "mark");
        long start = section.Offset + SectionHeaderLength;
        for (int offset = 0; offset < section.Rows.Length; offset += MarkRowSize + 1)
        {
            long row = start + offset;
            if (Bytes.U32(_payload, row + 1) != 264)
                throw FormatError.At("unexpected drawing mark type", row + 1);

            uint id = Bytes.U32(_payload, row + 5);
            uint view = Bytes.U32(_payload, row + 9);
            foreach (int field in MarkTextOffsets)
                yield return new DrawingMarkTextLink(row, field, id, view, Bytes.U32(_payload, row + field));
        }
    }
}
