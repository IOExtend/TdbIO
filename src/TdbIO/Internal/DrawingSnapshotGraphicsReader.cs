using System.Text;

namespace TdbIO.Internal;

/// <summary>Reads graphic records in a drawing snapshot.</summary>
internal static class DrawingSnapshotGraphicsReader
{
    public static IReadOnlyList<DrawingSnapshotGraphicObject> ReadObjects(ReadOnlyMemory<byte> payload,
        DrawingSnapshotViewHeader view, byte layout, Encoding? textEncoding, bool counted, out long next)
    {
        var reader = new GraphicReader(payload, view.ContentOffset, layout, textEncoding);
        if (counted)
            Bytes.Need(view.ContentOffset, (long)view.StoredObjectCount * reader.MinimumObjectLength, payload.Length,
                "drawing snapshot graphic objects");
        var objects = new List<DrawingSnapshotGraphicObject>();
        // The first populated view counts physical records. Subsequent views can repeat an ID.
        while (counted ? (uint)objects.Count < view.StoredObjectCount : reader.HasTag(4))
            objects.Add(reader.ReadObject(counted));

        next = reader.Offset;
        if (next < payload.Length && !reader.HasTag(6))
            throw FormatError.At("unexpected record after drawing snapshot graphic objects", reader.Offset);
        return objects.AsReadOnly();
    }

    private ref struct GraphicReader
    {
        private readonly ReadOnlySpan<byte> _data;
        private readonly ReadOnlyMemory<byte> _payload;
        private readonly bool _modern;
        private readonly bool _fixedCount16;
        private readonly Encoding? _textEncoding;
        private readonly List<DrawingArcSegment> _arcs = [];
        private readonly List<DrawingCircle> _circles = [];
        private readonly List<DrawingPoint2D> _points = [];
        private readonly List<DrawingSnapshotText> _texts = [];
        private readonly List<DrawingSnapshotSymbol> _symbols = [];
        private readonly List<DrawingSnapshotImage> _images = [];
        private readonly List<DrawingSnapshotContourGroup> _contourGroups = [];
        private readonly List<DrawingSnapshotCommand> _commands = [];
        private DrawingSnapshotHatch? _pendingHatch;
        private long _hatchCommandOffset;

        public GraphicReader(ReadOnlyMemory<byte> payload, long offset, byte layout, Encoding? textEncoding)
        {
            _payload = payload;
            _data = payload.Span;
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

        public DrawingSnapshotGraphicObject ReadObject(bool counted)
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
            _contourGroups.Clear();
            _commands.Clear();
            _pendingHatch = null;
            DrawingSnapshotRunHeader initialRun = ReadRunHeader();
            var lines = new List<DrawingLineSegment>();
            ReadCommands(counted, initialRun.StoredCommandCount, lines);
            return new DrawingSnapshotGraphicObject(offset, id, type, lines.AsReadOnly(),
                _payload.Slice((int)offset, (int)(Offset - offset)),
                CopyIfAny(_arcs), CopyIfAny(_circles), CopyIfAny(_points), CopyIfAny(_texts),
                CopyIfAny(_symbols), CopyIfAny(_images), CopyIfAny(_contourGroups))
            {
                InitialRun = initialRun,
                Commands = CopyIfAny(_commands) ?? [],
            };
        }

        private static IReadOnlyList<T>? CopyIfAny<T>(List<T> values) =>
            values.Count == 0 ? null : Array.AsReadOnly(values.ToArray());

        private void ReadCommands(bool counted, uint remaining, List<DrawingLineSegment> lines)
        {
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
            int first = 0;
            int items = 1;
            uint children = 0;
            uint? storedCount = null;
            DrawingSnapshotRunStyle? style = null;
            switch (tag)
            {
                case 1:
                    Skip(sizeof(uint));
                    DrawingSnapshotRunHeader child = ReadRunHeader();
                    children = child.StoredCommandCount;
                    storedCount = children;
                    style = child.Style;
                    items = 0;
                    break;
                case 2:
                    first = lines.Count;
                    lines.Add(ReadLine());
                    break;
                case 3:
                    first = _arcs.Count;
                    _arcs.Add(ReadArc());
                    break;
                case 5:
                    first = _texts.Count;
                    _texts.Add(ReadText());
                    break;
                case 7:
                    first = _symbols.Count;
                    _symbols.Add(ReadSymbol());
                    break;
                case 8:
                    first = _circles.Count;
                    _circles.Add(ReadCircle());
                    break;
                case 9:
                    first = _points.Count;
                    _points.Add(ReadPoint());
                    break;
                case 10:
                case 11:
                case 12:
                    first = _contourGroups.Count;
                    ReadContourGroup(tag, commandOffset, lines);
                    break;
                case 13:
                    Skip(sizeof(uint));
                    DrawingSnapshotRunHeader batch = ReadRunHeader(canOwnContour: false);
                    uint count = batch.StoredCommandCount;
                    storedCount = count;
                    style = batch.Style;
                    first = lines.Count;
                    for (uint i = 0; i < count; i++)
                        lines.Add(ReadLine());
                    items = lines.Count - first;
                    break;
                case 14 when !_modern:
                case 16:
                    first = _images.Count;
                    _images.Add(ReadImage(hasMetric: tag == 16));
                    break;
                default:
                    throw new NotSupportedException($"Drawing snapshot graphic command 0x{tag:X2} at offset 0x{commandOffset:X} is not supported.");
            }
            _commands.Add(new DrawingSnapshotCommand(commandOffset, (int)(Offset - commandOffset), tag,
                first, items, storedCount) { Style = style });
            return children;
        }

        private void ReadContourGroup(byte tag, long offset, List<DrawingLineSegment> lines)
        {
            uint count = tag == 11 ? ReadCount() : 1;
            var contours = new List<DrawingSnapshotContour>();
            for (uint i = 0; i < count; i++)
                contours.Add(tag == 10 ? ReadContour(offset, lines) : ReadTaggedContour(lines));
            DrawingSnapshotHatch? hatch = tag == 12 && offset == _hatchCommandOffset ? _pendingHatch : null;
            _contourGroups.Add(new DrawingSnapshotContourGroup(offset, tag, contours.AsReadOnly(), hatch));
        }

        private DrawingSnapshotContour ReadTaggedContour(List<DrawingLineSegment> lines)
        {
            long offset = Offset;
            if (ReadByte() != 10)
                throw FormatError.At("unexpected drawing snapshot contour tag", offset);
            return ReadContour(offset, lines);
        }

        private DrawingSnapshotContour ReadContour(long contourOffset, List<DrawingLineSegment> lines)
        {
            uint count = ReadCount();
            var segments = new List<DrawingSnapshotContourSegment>();
            for (uint i = 0; i < count; i++)
            {
                long offset = Offset;
                switch (ReadByte())
                {
                    case 2:
                        DrawingLineSegment line = ReadLine();
                        lines.Add(line);
                        segments.Add(new DrawingSnapshotContourSegment(line.Start, line.End, null));
                        break;
                    case 3:
                        DrawingArcSegment arc = ReadArc();
                        _arcs.Add(arc);
                        segments.Add(new DrawingSnapshotContourSegment(arc.Start, arc.End, arc.SagittaRatio));
                        break;
                    default:
                        throw FormatError.At("unexpected drawing snapshot contour segment tag", offset);
                }
            }
            return new DrawingSnapshotContour(contourOffset, segments.AsReadOnly());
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

        private DrawingSnapshotRunHeader ReadRunHeader(bool canOwnContour = true)
        {
            long runOffset = Offset;
            uint count = ReadCount();
            long styleOffset = Offset;
            int emptyStyleLength = EmptyStyleLength;
            Bytes.Need(Offset, emptyStyleLength, _data.Length, "drawing snapshot graphic style");
            var prefix = _data.Slice((int)Offset, emptyStyleLength);
            uint color = ReadColor(styleOffset);
            byte lineType = prefix[ColorWidth + 1];
            uint? additionalColor = null;
            ReadOnlySpan<byte> compactFlags = [1, 0, 0];
            if (prefix.IndexOfAnyExcept((byte)0) < 0)
            {
                Offset += emptyStyleLength;
            }
            else if (color == 0 && prefix[ColorWidth..].SequenceEqual(compactFlags))
            {
                Skip(emptyStyleLength + ColorWidth);
                additionalColor = ReadColor(styleOffset + emptyStyleLength);
            }
            else
            {
                int styleLength = emptyStyleLength + 3;
                Bytes.Need(Offset, styleLength, _data.Length, "drawing snapshot graphic style");
                int start = (int)Offset;
                int hatchFamilyCount = _data[start + styleLength - 1];
                bool hasAdditionalColor = _data[start + emptyStyleLength] != 0;
                Skip(styleLength + (hasAdditionalColor ? ColorWidth : 0));
                if (hasAdditionalColor)
                    additionalColor = ReadColor(styleOffset + styleLength);
                if (hatchFamilyCount != 0)
                {
                    var hatch = ReadHatch(hatchFamilyCount);
                    if (canOwnContour && count != 0)
                    {
                        _pendingHatch = hatch;
                        _hatchCommandOffset = Offset;
                    }
                }
            }
            return new DrawingSnapshotRunHeader(runOffset, (int)(Offset - runOffset), count)
            {
                Style = new DrawingSnapshotRunStyle(styleOffset, (int)(Offset - styleOffset), color, lineType,
                    additionalColor),
            };
        }

        private uint ReadColor(long offset) => _modern ? Bytes.U32(_data, offset) : _data[(int)offset];

        private DrawingSnapshotHatch ReadHatch(int familyCount)
        {
            long offset = Offset;
            // Two colors, four doubles, a flag, and seven doubles precede the families in all layouts.
            int headerLength = 2 * ColorWidth + 11 * sizeof(double) + sizeof(byte);
            Skip(headerLength);
            long valuesOffset = offset + 2 * ColorWidth;
            long originOffset = valuesOffset + 7 * sizeof(double) + sizeof(byte);
            var placement = new DrawingSnapshotHatchPlacement(
                ReadHatchNumber(valuesOffset),
                ReadHatchNumber(valuesOffset + sizeof(double)),
                ReadHatchNumber(valuesOffset + 3 * sizeof(double)),
                new DrawingPoint2D(ReadHatchNumber(originOffset), ReadHatchNumber(originOffset + sizeof(double))),
                ReadHatchNumber(originOffset + 3 * sizeof(double)));
            var families = new DrawingSnapshotHatchFamily[familyCount];
            for (int i = 0; i < familyCount; i++)
            {
                double angle = ReadHatchNumber();
                var spacing = new DrawingPoint2D(ReadHatchNumber(), ReadHatchNumber());
                var origin = new DrawingPoint2D(ReadHatchNumber(), ReadHatchNumber());
                int dashCount = ReadByte();
                Bytes.Need(Offset, dashCount * sizeof(double), _data.Length, "drawing snapshot hatch dashes");
                var dashes = new double[dashCount];
                for (int j = 0; j < dashCount; j++)
                    dashes[j] = ReadHatchNumber();
                families[i] = new DrawingSnapshotHatchFamily(angle, spacing, origin, Array.AsReadOnly(dashes));
            }
            return new DrawingSnapshotHatch(offset, _payload.Slice((int)offset, headerLength), Array.AsReadOnly(families))
            {
                ColorCode = ReadColor(offset),
                SecondaryColorCode = ReadColor(offset + ColorWidth),
                Placement = placement,
            };
        }

        private double ReadHatchNumber()
        {
            double value = ReadHatchNumber(Offset);
            Offset += sizeof(double);
            return value;
        }

        private double ReadHatchNumber(long offset)
        {
            double value = Bytes.F64(_data, offset);
            if (!double.IsFinite(value))
                throw FormatError.At("drawing snapshot hatch value must be finite", offset);
            return value;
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
