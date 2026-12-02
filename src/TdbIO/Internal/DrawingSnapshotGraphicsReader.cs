using System.Text;

namespace TdbIO.Internal;

/// <summary>Reads graphic records in a drawing snapshot.</summary>
internal static class DrawingSnapshotGraphicsReader
{
    public static IReadOnlyList<DrawingSnapshotGraphicObject> ReadObjects(ReadOnlyMemory<byte> payload,
        DrawingSnapshotViewHeader view, byte layout, Encoding? textEncoding, bool counted, out long next)
    {
        var reader = new GraphicReader(payload.Span, view.ContentOffset, layout, textEncoding);
        if (counted)
            Bytes.Need(view.ContentOffset, (long)view.StoredObjectCount * reader.MinimumObjectLength, payload.Length,
                "drawing snapshot graphic objects");
        var objects = new List<DrawingSnapshotGraphicObject>();
        // The first populated view counts physical records. Subsequent views can repeat an ID.
        while (counted ? (uint)objects.Count < view.StoredObjectCount : reader.HasTag(4))
            objects.Add(reader.ReadObject(payload, counted));

        next = reader.Offset;
        if (next < payload.Length && !reader.HasTag(6))
            throw FormatError.At("unexpected record after drawing snapshot graphic objects", reader.Offset);
        return objects.AsReadOnly();
    }

    private ref struct GraphicReader
    {
        private readonly ReadOnlySpan<byte> _data;
        private readonly bool _modern;
        private readonly bool _fixedCount16;
        private readonly Encoding? _textEncoding;
        private readonly List<DrawingArcSegment> _arcs = [];
        private readonly List<DrawingCircle> _circles = [];
        private readonly List<DrawingPoint2D> _points = [];
        private readonly List<DrawingSnapshotText> _texts = [];
        private readonly List<DrawingSnapshotSymbol> _symbols = [];
        private readonly List<DrawingSnapshotImage> _images = [];

        public GraphicReader(ReadOnlySpan<byte> data, long offset, byte layout, Encoding? textEncoding)
        {
            _data = data;
            _modern = layout == 0x78;
            _fixedCount16 = layout == 0x71;
            _textEncoding = textEncoding;
            Offset = offset;
        }

        public long Offset { get; private set; }

        private int CoordinateWidth => _modern ? sizeof(double) : sizeof(float);
        private int ColorWidth => _modern ? sizeof(uint) : sizeof(byte);
        private int EmptyStyleLength => ColorWidth + 3;
        public int MinimumObjectLength => 9 + (_fixedCount16 ? sizeof(ushort) : sizeof(byte)) + EmptyStyleLength;

        public bool HasTag(byte tag) => Offset < _data.Length && _data[(int)Offset] == tag;

        public DrawingSnapshotGraphicObject ReadObject(ReadOnlyMemory<byte> payload, bool counted)
        {
            long offset = Offset;
            if (ReadByte() != 4)
                throw FormatError.At("unexpected drawing snapshot graphic object tag", offset);
            int id = Bytes.I32(_data, Offset);
            Skip(sizeof(int));
            byte type = ReadByte();
            Skip(3);

            _arcs.Clear();
            _circles.Clear();
            _points.Clear();
            _texts.Clear();
            _symbols.Clear();
            _images.Clear();
            var lines = new List<DrawingLineSegment>();
            ReadCommands(counted, lines);
            return new DrawingSnapshotGraphicObject(offset, id, type, lines.AsReadOnly(),
                payload.Slice((int)offset, (int)(Offset - offset)),
                CopyIfAny(_arcs), CopyIfAny(_circles), CopyIfAny(_points), CopyIfAny(_texts),
                CopyIfAny(_symbols), CopyIfAny(_images));
        }

        private static IReadOnlyList<T>? CopyIfAny<T>(List<T> values) =>
            values.Count == 0 ? null : Array.AsReadOnly(values.ToArray());

        private void ReadCommands(bool counted, List<DrawingLineSegment> lines)
        {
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
                    _arcs.Add(ReadArc());
                    break;
                case 5:
                    _texts.Add(ReadText());
                    break;
                case 7:
                    _symbols.Add(ReadSymbol());
                    break;
                case 8:
                    _circles.Add(ReadCircle());
                    break;
                case 9:
                    _points.Add(ReadPoint());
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
                case 14 when !_modern:
                case 16:
                    _images.Add(ReadImage(hasMetric: tag == 16));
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
                        _arcs.Add(ReadArc());
                        break;
                    default:
                        throw FormatError.At("unexpected drawing snapshot contour segment tag", offset);
                }
            }
        }

        private uint ReadCount()
        {
            if (_fixedCount16)
            {
                ushort count16 = Bytes.U16(_data, Offset);
                Offset += sizeof(ushort);
                return count16;
            }
            byte count = ReadByte();
            if (count != byte.MaxValue) return count;
            uint extended = Bytes.U32(_data, Offset);
            Offset += sizeof(uint);
            return extended;
        }

        private uint ReadRunHeader()
        {
            uint count = ReadCount();
            int emptyStyleLength = EmptyStyleLength;
            Bytes.Need(Offset, emptyStyleLength, _data.Length, "drawing snapshot graphic style");
            var prefix = _data.Slice((int)Offset, emptyStyleLength);
            if (prefix.IndexOfAnyExcept((byte)0) < 0)
            {
                Offset += emptyStyleLength;
                return count;
            }
            ReadOnlySpan<byte> compactStyle = _modern ? [0, 0, 0, 0, 1, 0, 0] : [0, 1, 0, 0];
            if (prefix.SequenceEqual(compactStyle))
            {
                Skip(emptyStyleLength + ColorWidth);
                return count;
            }

            int styleLength = emptyStyleLength + 3;
            Bytes.Need(Offset, styleLength, _data.Length, "drawing snapshot graphic style");
            int start = (int)Offset;
            int hatchFamilyCount = _data[start + styleLength - 1];
            int additionalColorLength = _data[start + emptyStyleLength] != 0 ? ColorWidth : 0;
            Skip(styleLength + additionalColorLength);
            if (hatchFamilyCount != 0)
                SkipHatch(hatchFamilyCount);
            return count;
        }

        private void SkipHatch(int familyCount)
        {
            // Two colors, four doubles, a flag, and seven doubles precede the families in all layouts.
            Skip(2 * ColorWidth + 11 * sizeof(double) + sizeof(byte));
            for (int i = 0; i < familyCount; i++)
            {
                Skip(5 * sizeof(double));
                Skip(ReadByte() * sizeof(double));
            }
        }

        private DrawingLineSegment ReadLine() => new(ReadPoint(), ReadPoint());

        private DrawingSnapshotText ReadText()
        {
            DrawingPoint2D position = ReadPoint();
            float rotation = ReadFiniteSingle("text rotation");
            float height = ReadFiniteSingle("text height");
            float metric = ReadFiniteSingle("text metric");
            return new DrawingSnapshotText(position, rotation, height, metric, ReadTextValue(), ReadTextValue());
        }

        private DrawingSnapshotSymbol ReadSymbol()
        {
            DrawingPoint2D position = ReadPoint();
            float rotation = ReadFiniteSingle("symbol rotation");
            float metric1 = ReadFiniteSingle("symbol metric");
            float metric2 = ReadFiniteSingle("symbol metric");
            uint field = Bytes.U32(_data, Offset);
            Offset += sizeof(uint);
            byte index = ReadByte();
            return new DrawingSnapshotSymbol(position, rotation, metric1, metric2, field, index, ReadTextValue());
        }

        private DrawingSnapshotImage ReadImage(bool hasMetric)
        {
            DrawingPoint2D position = ReadPoint();
            float height = ReadFiniteSingle("image height");
            float width = ReadFiniteSingle("image width");
            float? metric = hasMetric ? ReadFiniteSingle("image metric") : null;
            return new DrawingSnapshotImage(position, new DrawingSize(width, height), metric, ReadTextValue());
        }

        private float ReadFiniteSingle(string name)
        {
            float value = Bytes.F32(_data, Offset);
            if (!float.IsFinite(value))
                throw FormatError.At($"drawing snapshot {name} must be finite", Offset);
            Offset += sizeof(float);
            return value;
        }

        private string ReadTextValue()
        {
            int length = ReadByte();
            string text = Bytes.LengthDelimitedText(_data, Offset, length, _textEncoding);
            Offset += length;
            return text;
        }

        private DrawingCircle ReadCircle()
        {
            DrawingPoint2D center = ReadPoint();
            float radius = Bytes.F32(_data, Offset);
            if (!float.IsFinite(radius) || radius < 0)
                throw FormatError.At("drawing snapshot circle radius must be finite and nonnegative", Offset);
            Offset += sizeof(float);
            return new DrawingCircle(center, radius);
        }

        private DrawingArcSegment ReadArc()
        {
            DrawingPoint2D start = ReadPoint();
            DrawingPoint2D end = ReadPoint();
            float ratio = Bytes.F32(_data, Offset);
            if (!float.IsFinite(ratio))
                throw FormatError.At("drawing snapshot arc sagitta ratio must be finite", Offset);
            Offset += sizeof(float);
            return new DrawingArcSegment(start, end, ratio);
        }

        private DrawingPoint2D ReadPoint() => new(ReadCoordinate(), ReadCoordinate());

        private double ReadCoordinate()
        {
            double value = _modern ? Bytes.F64(_data, Offset) : Bytes.F32(_data, Offset);
            if (!double.IsFinite(value))
                throw FormatError.At("drawing snapshot coordinate must be finite", Offset);
            Offset += CoordinateWidth;
            return value;
        }

        public byte ReadByte()
        {
            Bytes.Need(Offset, 1, _data.Length, "drawing snapshot graphic data");
            return _data[(int)Offset++];
        }

        public void Skip(int count)
        {
            Bytes.Need(Offset, count, _data.Length, "drawing snapshot graphic data");
            Offset += count;
        }
    }
}
