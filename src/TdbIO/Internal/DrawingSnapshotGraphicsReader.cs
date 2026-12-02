namespace TdbIO.Internal;

/// <summary>Reads graphic records of a layout 0x78 snapshot.</summary>
internal static class DrawingSnapshotGraphicsReader
{
    public static IReadOnlyList<DrawingSnapshotGraphicObject> ReadObjects(ReadOnlyMemory<byte> payload,
        DrawingSnapshotViewHeader view, bool counted, out long next)
    {
        const int minimumObjectLength = 17;
        if (counted)
            Bytes.Need(view.ContentOffset, (long)view.StoredObjectCount * minimumObjectLength, payload.Length,
                "drawing snapshot graphic objects");
        var reader = new GraphicReader(payload.Span, view.ContentOffset);
        var objects = new List<DrawingSnapshotGraphicObject>();
        // The first populated view counts physical records. Subsequent views can repeat an ID.
        while (counted ? (uint)objects.Count < view.StoredObjectCount : reader.HasTag(4))
        {
            long offset = reader.Offset;
            if (reader.ReadByte() != 4)
                throw FormatError.At("unexpected drawing snapshot graphic object tag", offset);

            int id = Bytes.I32(payload.Span, reader.Offset);
            reader.Skip(sizeof(int));
            byte type = reader.ReadByte();
            reader.Skip(3);
            IReadOnlyList<DrawingLineSegment> lines = reader.ReadLines(counted);
            objects.Add(new DrawingSnapshotGraphicObject(offset, id, type, lines,
                payload.Slice((int)offset, (int)(reader.Offset - offset))));
        }

        next = reader.Offset;
        if (next < payload.Length && !reader.HasTag(6))
            throw FormatError.At("unexpected record after drawing snapshot graphic objects", reader.Offset);
        return objects.AsReadOnly();
    }

    private ref struct GraphicReader
    {
        private readonly ReadOnlySpan<byte> _data;

        public GraphicReader(ReadOnlySpan<byte> data, long offset)
        {
            _data = data;
            Offset = offset;
        }

        public long Offset { get; private set; }

        public bool HasTag(byte tag) => Offset < _data.Length && _data[(int)Offset] == tag;

        public IReadOnlyList<DrawingLineSegment> ReadLines(bool counted)
        {
            var lines = new List<DrawingLineSegment>();
            uint remaining = ReadRunHeader();
            if (counted)
            {
                var nested = new Stack<uint>();
                while (remaining != 0 || nested.TryPop(out remaining))
                {
                    remaining--;
                    uint children = ReadCommand(lines);
                    if (children == 0) continue;
                    if (remaining != 0) nested.Push(remaining);
                    remaining = children;
                }
            }
            else
            {
                // Later views can have empty counted runs and adjacent style groups in one object.
                while (Offset < _data.Length && !HasTag(4) && !HasTag(6))
                    ReadCommand(lines);
            }
            return lines.AsReadOnly();
        }

        private uint ReadCommand(List<DrawingLineSegment> lines)
        {
            long commandOffset = Offset;
            byte tag = ReadByte();
            switch (tag)
            {
                case 1:
                    Skip(sizeof(uint));
                    return ReadRunHeader();
                case 2:
                    lines.Add(ReadLine());
                    break;
                case 3:
                    Skip(4 * sizeof(double) + sizeof(float));
                    break;
                case 5:
                    SkipPositionAndMetrics();
                    SkipText();
                    SkipText();
                    break;
                case 7:
                    SkipPositionAndMetrics();
                    Skip(5);
                    SkipText();
                    break;
                case 8:
                    Skip(2 * sizeof(double) + sizeof(float));
                    break;
                case 9:
                    Skip(2 * sizeof(double));
                    break;
                case 10:
                    ReadContour(lines);
                    break;
                case 11:
                    uint contours = ReadCount();
                    for (uint i = 0; i < contours; i++)
                        ReadTaggedContour(lines);
                    break;
                case 12:
                    ReadTaggedContour(lines);
                    break;
                case 13:
                    Skip(sizeof(uint));
                    uint count = ReadRunHeader();
                    for (uint i = 0; i < count; i++)
                        lines.Add(ReadLine());
                    break;
                case 16:
                    SkipPositionAndMetrics();
                    SkipText();
                    break;
                default:
                    throw new NotSupportedException($"Drawing snapshot graphic command 0x{tag:X2} at offset 0x{commandOffset:X} is not supported.");
            }
            return 0;
        }

        private void ReadTaggedContour(List<DrawingLineSegment> lines)
        {
            long offset = Offset;
            if (ReadByte() != 10)
                throw FormatError.At("unexpected drawing snapshot contour tag", offset);
            ReadContour(lines);
        }

        private void ReadContour(List<DrawingLineSegment> lines)
        {
            uint count = ReadCount();
            for (uint i = 0; i < count; i++)
            {
                long offset = Offset;
                switch (ReadByte())
                {
                    case 2:
                        lines.Add(ReadLine());
                        break;
                    case 3:
                        Skip(4 * sizeof(double) + sizeof(float));
                        break;
                    default:
                        throw FormatError.At("unexpected drawing snapshot contour segment tag", offset);
                }
            }
        }

        private uint ReadCount()
        {
            byte count = ReadByte();
            if (count != byte.MaxValue) return count;
            uint extended = Bytes.U32(_data, Offset);
            Offset += sizeof(uint);
            return extended;
        }

        private uint ReadRunHeader()
        {
            uint count = ReadCount();
            const int emptyStyleLength = 7;
            Bytes.Need(Offset, emptyStyleLength, _data.Length, "drawing snapshot graphic style");
            var prefix = _data.Slice((int)Offset, emptyStyleLength);
            if (prefix.IndexOfAnyExcept((byte)0) < 0)
            {
                Offset += emptyStyleLength;
                return count;
            }
            ReadOnlySpan<byte> compactStyle = [0, 0, 0, 0, 1, 0, 0];
            if (prefix.SequenceEqual(compactStyle))
            {
                Skip(11);
                return count;
            }

            const int styleLength = 10;
            Bytes.Need(Offset, styleLength, _data.Length, "drawing snapshot graphic style");
            int start = (int)Offset;
            int patternLength = _data[start + 9] switch
            {
                0 => 0,
                1 => 138,
                byte pattern => throw new NotSupportedException(
                    $"Drawing snapshot graphic style 0x{pattern:X2} at offset 0x{start + 9:X} is not supported."),
            };
            Skip(styleLength + (_data[start + 7] != 0 ? sizeof(uint) : 0) + patternLength);
            return count;
        }

        private DrawingLineSegment ReadLine()
        {
            var start = new DrawingPoint2D(ReadCoordinate(), ReadCoordinate());
            var end = new DrawingPoint2D(ReadCoordinate(), ReadCoordinate());
            return new DrawingLineSegment(start, end);
        }

        private double ReadCoordinate()
        {
            double value = Bytes.F64(_data, Offset);
            if (!double.IsFinite(value))
                throw FormatError.At("drawing snapshot line coordinate must be finite", Offset);
            Offset += sizeof(double);
            return value;
        }

        public byte ReadByte()
        {
            Bytes.Need(Offset, 1, _data.Length, "drawing snapshot graphic data");
            return _data[(int)Offset++];
        }

        private void SkipPositionAndMetrics() => Skip(2 * sizeof(double) + 3 * sizeof(float));

        private void SkipText() => Skip(ReadByte());

        public void Skip(int count)
        {
            Bytes.Need(Offset, count, _data.Length, "drawing snapshot graphic data");
            Offset += count;
        }
    }
}
