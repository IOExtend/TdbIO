using TdbIO.Internal;

namespace TdbIO;

public sealed partial class DrawingDocument
{
    private const int TextAnnotationSectionOrdinal = 0;
    private const int TextAnnotationRowSize = 620;
    private const uint TextAnnotationType = 254;
    private const int DetailMarkSectionOrdinal = 24;
    private const int DetailMarkRowSize = 876;
    private const uint DetailMarkType = 303;
    private const int AnnotationPlaneLinkSectionOrdinal = 31;
    private const int AnnotationPlaneLinkRowSize = 64;

    /// <summary>Reads stored type-254 text annotations in file order.</summary>
    /// <returns>The stored view numbers, text frame centers and text links.</returns>
    /// <exception cref="InvalidDataException">The annotation section or an annotation record is malformed.</exception>
    public IEnumerable<DrawingTextAnnotation> ReadTextAnnotations()
    {
        DrawingSection section = ReadSection(TextAnnotationSectionOrdinal, TextAnnotationRowSize, "text annotation");
        long start = section.Offset + SectionHeaderLength;
        for (int offset = 0; offset < section.Rows.Length; offset += TextAnnotationRowSize + 1)
        {
            long row = start + offset;
            if (Bytes.U32(_payload, row + 1) != TextAnnotationType)
                throw FormatError.At("unexpected drawing text annotation type", row + 1);

            yield return new DrawingTextAnnotation(row, Bytes.U32(_payload, row + 5), Bytes.U32(_payload, row + 9),
                Bytes.U32(_payload, row + 17), ReadAnnotationPoint(row + 25, "drawing text annotation center"),
                Bytes.U32(_payload, row + 521), Bytes.U32(_payload, row + 585),
                section.Rows.Slice(offset + 1, TextAnnotationRowSize));
        }
    }

    /// <summary>Reads stored type-303 detail marks in file order.</summary>
    /// <returns>Detail marks with their view numbers, geometry and text links.</returns>
    /// <exception cref="InvalidDataException">A section through the detail mark section or a detail mark record is malformed.</exception>
    public IEnumerable<DrawingDetailMark> ReadDetailMarks()
    {
        DrawingSection section = ReadSection(DetailMarkSectionOrdinal, DetailMarkRowSize, "detail mark");
        long start = section.Offset + SectionHeaderLength;
        for (int offset = 0; offset < section.Rows.Length; offset += DetailMarkRowSize + 1)
        {
            long row = start + offset;
            if (Bytes.U32(_payload, row + 1) != DetailMarkType)
                throw FormatError.At("unexpected drawing detail mark type", row + 1);

            const string coordinate = "drawing detail mark coordinate";
            yield return new DrawingDetailMark(row, Bytes.U32(_payload, row + 5), Bytes.U32(_payload, row + 9),
                Bytes.U32(_payload, row + 13), ReadAnnotationPoint(row + 33, coordinate),
                ReadAnnotationPoint(row + 49, coordinate), ReadAnnotationPoint(row + 65, coordinate),
                Bytes.U32(_payload, row + 297), Bytes.U32(_payload, row + 449), Bytes.U32(_payload, row + 453),
                section.Rows.Slice(offset + 1, DetailMarkRowSize));
        }
    }

    /// <summary>Reads the stored links from annotations to model plane names in file order.</summary>
    /// <returns>Annotation IDs, pairs of model GUIDs and plane name text links, and the raw fields.</returns>
    /// <exception cref="InvalidDataException">A section through the link section or a link record is malformed.</exception>
    public IEnumerable<DrawingAnnotationPlaneLink> ReadAnnotationPlaneLinks()
    {
        DrawingSection section = ReadSection(AnnotationPlaneLinkSectionOrdinal, AnnotationPlaneLinkRowSize,
            "annotation plane link");
        long start = section.Offset + SectionHeaderLength;
        for (int offset = 0; offset < section.Rows.Length; offset += AnnotationPlaneLinkRowSize + 1)
        {
            long row = start + offset;
            yield return new DrawingAnnotationPlaneLink(row, Bytes.U32(_payload, row + 1), Bytes.U32(_payload, row + 5),
                Bytes.U32(_payload, row + 9), DrawingAssociationReader.ReadModelObjectLabelReference(_payload, row + 13),
                DrawingAssociationReader.ReadModelObjectLabelReference(_payload, row + 33),
                Bytes.U32(_payload, row + 53), Bytes.F64(_payload, row + 57));
        }
    }

    private DrawingPoint2D ReadAnnotationPoint(long offset, string name) =>
        new(ReadFiniteCoordinate(offset, name), ReadFiniteCoordinate(offset + sizeof(double), name));
}
