namespace TdbIO.Internal;

internal static partial class LegacyReferenceRecordReader
{
    private static LegacyReferenceCurveSet? ReadCurveSet(byte[] data, uint id, bool hasEnvelope, int body, int end, uint size)
    {
        if (size != end - body - 8)
            throw FormatError.At("Invalid reference curve definition length", body + 4);
        int tail = end - (hasEnvelope ? sizeof(double) : sizeof(uint));
        int offset = body + 8;
        Bytes.Need(offset, sizeof(uint), tail, "Reference curve group count");
        uint groupCount = Bytes.U32(data, offset);
        offset += sizeof(uint);
        var segments = new List<TrimBimLineSegment>();
        var arcs = new List<LegacyReferenceCircularArc>();
        for (int group = 0; group < groupCount; group++)
        {
            if (hasEnvelope)
            {
                Bytes.Need(offset, sizeof(uint), tail, "Reference curve group type");
                if (Bytes.U32(data, offset) != 1) return null;
                offset += sizeof(uint);
            }
            Bytes.Need(offset, sizeof(uint), tail, "Reference curve group length");
            uint length = Bytes.U32(data, offset);
            offset += sizeof(uint);
            Bytes.Need(offset, length, tail, "Reference curve group");
            int groupEnd = offset + (int)length;
            while (offset < groupEnd)
            {
                Bytes.Need(offset, 8, groupEnd, "Reference curve primitive header");
                uint kind = Bytes.U32(data, offset), width = Bytes.U32(data, offset + 4);
                offset += 8;
                Bytes.Need(offset, width, groupEnd, "Reference curve primitive");
                switch (kind)
                {
                    case 2:
                        if (width != 48) throw FormatError.At("Invalid reference curve segment length", offset - 4);
                        segments.Add(new TrimBimLineSegment(ReadVector(data, offset), ReadVector(data, offset + 24)));
                        break;
                    case 4:
                        if (width != 88) throw FormatError.At("Invalid reference circular arc length", offset - 4);
                        arcs.Add(ReadCircularArc(data, offset));
                        break;
                    default:
                        return null;
                }
                offset += (int)width;
            }
        }
        if (offset != tail) throw FormatError.At("Extra data in reference curve groups", offset);
        if (!hasEnvelope && Bytes.U32(data, tail) != 0) return null;
        var set = new LegacyReferenceCurveSet(id, segments.AsReadOnly(), arcs.AsReadOnly());
        if (!hasEnvelope) return set;

        double envelopeRadius = Bytes.F64(data, tail);
        if (!double.IsFinite(envelopeRadius) || envelopeRadius < 0)
            throw FormatError.At("Invalid reference curve envelope radius", tail);
        return set with { EnvelopeRadius = envelopeRadius };
    }

    private static LegacyReferenceCircularArc ReadCircularArc(byte[] data, int offset)
    {
        double radius = Bytes.F64(data, offset + 24), sweep = Bytes.F64(data, offset + 80);
        if (!double.IsFinite(radius) || radius < 0)
            throw FormatError.At("Invalid reference circular arc radius", offset + 24);
        if (!double.IsFinite(sweep))
            throw FormatError.At("Invalid reference circular arc sweep", offset + 80);
        return new LegacyReferenceCircularArc(ReadVector(data, offset), ReadVector(data, offset + 32),
            ReadVector(data, offset + 56), radius, sweep);
    }
}
