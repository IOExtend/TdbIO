using TdbIO.Internal;

namespace TdbIO;

public sealed partial class DrawingDocument
{
    private const int ModelObjectReferenceSectionOrdinal = 3;
    private const int ViewSectionOrdinal = 4;
    private const int MarkSectionOrdinal = 6;
    private const int ViewShorteningSectionOrdinal = 8;
    private const int ViewPlacementLinkSectionOrdinal = 45;
    private const string ViewPropertyPresetKey = "gr_cl_view_prop";

    /// <summary>Reads model object references from drawing records with type code 259.</summary>
    /// <returns>References in file order, with the stored view numbers and object GUIDs.</returns>
    /// <exception cref="InvalidDataException">A section through the model object reference section or one of its records is malformed.</exception>
    public IEnumerable<DrawingModelObjectReference> ReadModelObjectReferences() =>
        ReadDrawingRowOffsets(ModelObjectReferenceSectionOrdinal, DrawingRecordReader.ModelObjectReferenceRowSize,
            "model object reference").Select(row => DrawingRecordReader.ReadModelObjectReference(_payload, row));

    /// <summary>Reads the drawing views in file order.</summary>
    /// <returns>The stored view identifiers and numbers.</returns>
    /// <exception cref="InvalidDataException">A section through the view section or one of its records is malformed.</exception>
    public IEnumerable<DrawingView> ReadViews() =>
        ReadDrawingRowOffsets(ViewSectionOrdinal, DrawingRecordReader.ViewRowSize, "view")
            .Select(row => DrawingRecordReader.ReadView(_payload, row));

    /// <summary>Reads the view placement links stored in drawing section 45 in file order.</summary>
    /// <returns>View numbers, relative directions on paper, and the original trailing bytes.</returns>
    /// <exception cref="InvalidDataException">A section through the view placement section or one of its rows is malformed.</exception>
    public IEnumerable<DrawingViewPlacementLink> ReadViewPlacementLinks() =>
        ReadDrawingRowOffsets(ViewPlacementLinkSectionOrdinal, DrawingRecordReader.ViewPlacementLinkRowSize,
            "view placement link").Select(row => DrawingRecordReader.ReadViewPlacementLink(_payload, row));

    /// <summary>Reads the stored X-axis shortening intervals in drawing section 8 in file order.</summary>
    /// <returns>View numbers, interval boundaries in view coordinates and the original reserved fields.</returns>
    /// <exception cref="InvalidDataException">A section through the shortening section or one of its records is malformed.</exception>
    public IEnumerable<DrawingViewShorteningInterval> ReadViewShorteningIntervals() =>
        ReadDrawingRowOffsets(ViewShorteningSectionOrdinal, DrawingRecordReader.ViewShorteningRowSize, "view shortening")
            .Select(row => DrawingRecordReader.ReadViewShorteningInterval(_payload, row));

    /// <summary>Reads the stored links from views to the text chains that describe their labels.</summary>
    /// <returns>Nonzero text links in view and field order.</returns>
    /// <exception cref="InvalidDataException">A section through the view section or a view record is malformed.</exception>
    public IEnumerable<DrawingViewLabelLink> ReadViewLabelLinks() =>
        DrawingRecordReader.ReadViewLabelLinks(_payload, ReadViews());

    /// <summary>Reads the stored view geometry and associated model object GUIDs in view order.</summary>
    /// <returns>View records with coordinate systems, planar bounds, scale, stored positions and shortening gaps.</returns>
    /// <exception cref="InvalidDataException">The view section, a view record, or a stored geometry field is malformed.</exception>
    public IEnumerable<DrawingViewGeometry> ReadViewGeometry() =>
        ReadViews().Select(view => DrawingRecordReader.ReadViewGeometry(_payload, view));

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
    public IEnumerable<DrawingMarkTextLink> ReadMarkTextLinks() =>
        DrawingRecordReader.ReadMarkTextLinks(_payload,
            ReadDrawingRowOffsets(MarkSectionOrdinal, DrawingRecordReader.MarkRowSize, "mark"));

    private IEnumerable<long> ReadDrawingRowOffsets(int ordinal, int rowSize, string name)
    {
        DrawingSection section = ReadSection(ordinal, (uint)rowSize, name);
        long start = section.Offset + SectionHeaderLength;
        for (int offset = 0; offset < section.Rows.Length; offset += rowSize + 1)
            yield return start + offset;
    }
}
