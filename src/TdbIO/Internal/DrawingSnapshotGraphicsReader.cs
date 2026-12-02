namespace TdbIO.Internal;

/// <summary>Reads the counted object and primitive records at the start of a snapshot's graphic data.</summary>
internal static class DrawingSnapshotGraphicsReader
{
    public static IReadOnlyList<DrawingSnapshotGraphicObject> ReadObjects(ReadOnlyMemory<byte> payload,
        DrawingSnapshotViewHeader view)
    {
        const int minimumObjectLength = 17;
        Bytes.Need(view.ContentOffset, (long)view.StoredObjectCount * minimumObjectLength, payload.Length,
            "drawing snapshot graphic objects");
        var reader = new GraphicReader(payload.Span, view.ContentOffset);
        var objects = new List<DrawingSnapshotGraphicObject>();
        for (uint i = 0; i < view.StoredObjectCount; i++)
        {
            long offset = reader.Offset;
            if (reader.ReadByte() != 4)
                throw FormatError.At("unexpected drawing snapshot graphic object tag", offset);

            int id = Bytes.I32(payload.Span, reader.Offset);
            reader.Skip(sizeof(int));
            byte type = reader.ReadByte();
            reader.Skip(3);
            IReadOnlyList<DrawingLineSegment> lines = reader.ReadLines();
            objects.Add(new DrawingSnapshotGraphicObject(offset, id, type, lines,
                payload.Slice((int)offset, (int)(reader.Offset - offset))));
        }

        if (reader.Offset < payload.Length && payload.Span[(int)reader.Offset] != 6)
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

        public IReadOnlyList<DrawingLineSegment> ReadLines()
        {
            var lines = new List<DrawingLineSegment>();
            int remaining = ReadRunHeader();
            var nested = new Stack<int>();
            while (remaining != 0 || nested.TryPop(out remaining))
            {
                remaining--;
                long commandOffset = Offset;
                byte tag = ReadByte();
                switch (tag)
                {
                    case 1:
                        Skip(sizeof(uint));
                        if (remaining != 0) nested.Push(remaining);
                        remaining = ReadRunHeader();
                        break;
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
                    case 13:
                        Skip(sizeof(uint));
                        int count = ReadRunHeader();
                        for (int i = 0; i < count; i++)
                            lines.Add(ReadLine());
                        break;
                    case 16:
                        SkipPositionAndMetrics();
                        SkipText();
                        break;
                    default:
                        throw new NotSupportedException($"Drawing snapshot graphic command 0x{tag:X2} at offset 0x{commandOffset:X} is not supported.");
                }
            }
            return lines.AsReadOnly();
        }

        private int ReadRunHeader()
        {
            int count = ReadByte();
            const int emptyStyleLength = 7;
            Bytes.Need(Offset, emptyStyleLength, _data.Length, "drawing snapshot graphic style");
            if (_data.Slice((int)Offset, emptyStyleLength).IndexOfAnyExcept((byte)0) < 0)
            {
                Offset += emptyStyleLength;
                return count;
            }

            const int styleLength = 10;
            Bytes.Need(Offset, styleLength, _data.Length, "drawing snapshot graphic style");
            int start = (int)Offset;
            Skip(styleLength + (_data[start + 7] != 0 || _data[start + 9] != 0 ? sizeof(uint) : 0));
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
