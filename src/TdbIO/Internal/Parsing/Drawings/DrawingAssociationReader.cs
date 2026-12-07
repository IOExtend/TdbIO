namespace TdbIO.Internal;

internal static class DrawingAssociationReader
{
    internal const int AssociationRowSize = 32;
    internal const int ModelObjectLabelRowSize = 72;
    internal const int MarkPositionRowSize = 120;
    internal const int PlaneLabelRowSize = 56;

    private const uint MarkModelObjectLinkType = 264;
    private const uint MarkPositionLinkType = 311;
    private const uint PluginObjectLinkType = 100006;

    public static IEnumerable<DrawingModelObjectAssociation> ReadModelObjectAssociations(ReadOnlyMemory<byte> payload,
        IEnumerable<long> rows)
    {
        foreach (long row in rows)
        {
            uint type = Bytes.U32(payload.Span, row + 5);
            int drawingObjectOffset;
            switch (type)
            {
                case MarkModelObjectLinkType:
                    drawingObjectOffset = 29;
                    break;
                case 100010 or 100011:
                    drawingObjectOffset = 9;
                    break;
                default:
                    continue;
            }

            yield return new DrawingModelObjectAssociation(row, Bytes.U32(payload.Span, row + 1), type,
                Bytes.U32(payload.Span, row + drawingObjectOffset), Bytes.Guid(payload.Span, row + 13));
        }
    }

    public static IEnumerable<DrawingPluginObjectLink> ReadPluginObjectLinks(ReadOnlyMemory<byte> payload,
        IEnumerable<long> rows)
    {
        foreach (long row in rows)
        {
            if (Bytes.U32(payload.Span, row + 5) == PluginObjectLinkType)
                yield return new DrawingPluginObjectLink(row, Bytes.U32(payload.Span, row + 1),
                    Bytes.U32(payload.Span, row + 9), Bytes.U32(payload.Span, row + 29));
        }
    }

    public static IEnumerable<DrawingMarkPositionLink> ReadMarkPositionLinks(ReadOnlyMemory<byte> payload,
        IEnumerable<long> rows)
    {
        foreach (long row in rows)
        {
            if (Bytes.U32(payload.Span, row + 5) == MarkPositionLinkType)
                yield return new DrawingMarkPositionLink(row, Bytes.U32(payload.Span, row + 1),
                    Bytes.U32(payload.Span, row + 9), Bytes.U32(payload.Span, row + 29));
        }
    }

    public static DrawingModelObjectLabelLink ReadModelObjectLabelLink(ReadOnlySpan<byte> payload, long row)
    {
        DrawingModelObjectLabelReference third = ReadModelObjectLabelReference(payload, row + 53);
        return new DrawingModelObjectLabelLink(row, Bytes.U32(payload, row + 1),
            Bytes.U32(payload, row + 5), Bytes.U32(payload, row + 9),
            ReadModelObjectLabelReference(payload, row + 13), ReadModelObjectLabelReference(payload, row + 33),
            third == default ? null : third);
    }

    public static DrawingMarkPosition ReadMarkPosition(ReadOnlySpan<byte> payload, long row)
    {
        const string field = "drawing mark position coordinate";
        return new DrawingMarkPosition(row, Bytes.U32(payload, row + 5),
            DrawingRecordReader.ReadFiniteCoordinate(payload, row + 25, field),
            DrawingRecordReader.ReadFiniteCoordinate(payload, row + 33, field),
            DrawingRecordReader.ReadFiniteCoordinate(payload, row + 41, field),
            DrawingRecordReader.ReadFiniteCoordinate(payload, row + 49, field), Bytes.U32(payload, row + 61));
    }

    public static DrawingPlaneLabelReference ReadPlaneLabelReference(ReadOnlySpan<byte> payload, long row)
    {
        const string field = "drawing plane label coordinate";
        return new DrawingPlaneLabelReference(row, Bytes.U32(payload, row + 1),
            Bytes.U32(payload, row + 5), Bytes.U32(payload, row + 9),
            new DrawingPoint2D(DrawingRecordReader.ReadFiniteCoordinate(payload, row + 17, field),
                DrawingRecordReader.ReadFiniteCoordinate(payload, row + 25, field)),
            new DrawingPoint2D(DrawingRecordReader.ReadFiniteCoordinate(payload, row + 33, field),
                DrawingRecordReader.ReadFiniteCoordinate(payload, row + 41, field)));
    }

    internal static DrawingModelObjectLabelReference ReadModelObjectLabelReference(ReadOnlySpan<byte> payload, long offset) =>
        new(Bytes.Guid(payload, offset), Bytes.U32(payload, offset + 16));
}
