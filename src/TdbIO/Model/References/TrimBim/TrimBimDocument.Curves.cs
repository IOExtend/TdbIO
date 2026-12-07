using TdbIO.Internal;
using static TdbIO.Internal.TrimBimContainerReader;

namespace TdbIO;

public sealed partial class TrimBimDocument
{
    private const int CurveSetVectorIndex = 14;
    private const uint CurveSetGeometryType = 5;
    private const int LineSegmentSize = sizeof(float) * 6;
    private const int CircularArcSize = sizeof(float) * 11;
    private static readonly GeometryLayout[] CurveLayouts = [new(CurveSetVectorIndex, CurveSetGeometryType, "curve set")];

    /// <summary>Enumerates the stored sets of lines and circular arcs in vector order.</summary>
    /// <exception cref="InvalidDataException">A curve table or its coordinates are invalid.</exception>
    public IEnumerable<TrimBimCurveSet> ReadCurveSets()
    {
        var (geometryVectors, geometryVectorCount) = ReadGeometryVectors();
        if (geometryVectorCount <= CurveSetVectorIndex) yield break;
        var (sets, count) = ReadOffsetVector(geometryVectors, CurveSetVectorIndex, sizeof(uint));
        for (int i = 0; i < count; i++)
        {
            long table = FollowOffset(Payload.Span, sets + sizeof(uint) * (long)i);
            yield return new TrimBimCurveSet(i, ReadLineSegments(table), ReadCircularArcs(table));
        }
    }

    /// <summary>Enumerates curve set instances in their stored order.</summary>
    /// <exception cref="InvalidDataException">A geometry instance or a referenced table entry is invalid.</exception>
    public IEnumerable<TrimBimCurveSetInstance> ReadCurveSetInstances()
    {
        foreach (var instance in ReadGeometryInstances(CurveLayouts))
        {
            yield return new TrimBimCurveSetInstance(instance.ObjectIndex, instance.GeometryIndex,
                instance.Origin, instance.AxisX, instance.AxisY)
            {
                Color = instance.Color,
                LayerName = instance.LayerName,
            };
        }
    }

    private IEnumerable<TrimBimLineSegment> ReadLineSegments(long table)
    {
        if (ReadTableField(Payload.Span, table, 0) is not long field) yield break;
        long vector = FollowOffset(Payload.Span, field);
        uint count = ReadVectorCount(Payload.Span, vector, LineSegmentSize);
        for (int i = 0; i < count; i++)
        {
            long row = vector + sizeof(uint) + (long)i * LineSegmentSize;
            yield return new TrimBimLineSegment(ReadFloatVector(Payload.Span, row), ReadFloatVector(Payload.Span, row + 12));
        }
    }

    private IEnumerable<TrimBimCircularArc> ReadCircularArcs(long table)
    {
        if (ReadTableField(Payload.Span, table, 1) is not long field) yield break;
        long vector = FollowOffset(Payload.Span, field);
        uint count = ReadVectorCount(Payload.Span, vector, CircularArcSize);
        for (int i = 0; i < count; i++)
        {
            long row = vector + sizeof(uint) + (long)i * CircularArcSize;
            float radius = Bytes.F32(Payload.Span, row + 36);
            float sweep = Bytes.F32(Payload.Span, row + 40);
            if (!float.IsFinite(radius) || radius < 0)
                throw FormatError.At("Invalid TrimBIM circular arc radius", row + 36);
            if (!float.IsFinite(sweep))
                throw FormatError.At("Invalid TrimBIM circular arc sweep", row + 40);
            yield return new TrimBimCircularArc(ReadFloatVector(Payload.Span, row), ReadFloatVector(Payload.Span, row + 12),
                ReadFloatVector(Payload.Span, row + 24), radius, sweep);
        }
    }
}
