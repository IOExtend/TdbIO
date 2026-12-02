using System.Text;
using System.Text.Json;
using TdbIO.Internal;

namespace TdbIO;

/// <summary>An uncompressed Tekla drawing snapshot (<c>.dg.dpm</c>) with its header and stored graphic data.</summary>
public sealed class DrawingSnapshotDocument : TdbDocument
{
    private const int HeaderLength = 144;
    private const int SizeOffset = 8;
    private const int TitleOffset = 24;
    private const byte ViewTag = 6;
    private const byte ObjectTag = 4;
    private readonly Encoding? _textEncoding;
    private byte Layout => Payload.Span[4];

    private DrawingSnapshotDocument(byte[] payload, uint field3, DrawingSize size, string title, int firstViewId,
        Encoding? textEncoding)
        : base(TdbFileKind.DrawingSnapshot, [])
    {
        Payload = payload;
        Field3 = field3;
        Size = size;
        Title = title;
        FirstViewId = firstViewId;
        _textEncoding = textEncoding;
    }

    /// <summary>The raw 32-bit value at offset 3 from the start of the file.</summary>
    public uint Field3 { get; }

    /// <summary>The paper dimensions in their stored orientation.</summary>
    public DrawingSize Size { get; }

    /// <summary>The snapshot title stored in its header.</summary>
    public string Title { get; }

    /// <summary>The stored identifier of the first view record.</summary>
    public int FirstViewId { get; }

    /// <summary>The complete uncompressed snapshot bytes.</summary>
    public ReadOnlyMemory<byte> Payload { get; }

    /// <summary>The file offset of the graphic data following the header.</summary>
    public int ContentOffset => HeaderLength;

    /// <summary>The stored graphic data following the header.</summary>
    public ReadOnlyMemory<byte> Content => Payload[ContentOffset..];

    /// <summary>Reads the leading view headers in file order, through the first view that declares objects.</summary>
    /// <returns>Each leading empty view header and the header of the first view with graphic objects, when present.</returns>
    /// <exception cref="NotSupportedException">The snapshot's view header layout is not supported.</exception>
    /// <exception cref="InvalidDataException">A view header or the first graphic object marker is malformed or cut.</exception>
    public IEnumerable<DrawingSnapshotViewHeader> ReadLeadingViewHeaders()
    {
        var (length, scaleOffset, countWidth) = GetViewLayout(Layout);
        long offset = ContentOffset;
        while (offset < Payload.Length)
        {
            var view = ReadViewHeader(offset, length, scaleOffset, countWidth);
            yield return view;
            if (view.StoredObjectCount != 0) yield break;
            offset = view.ContentOffset;
        }
    }

    /// <summary>Reads the graphic objects of the first view that declares objects, in file order.</summary>
    /// <returns>The raw object records and their decoded commands. An all-empty snapshot yields an empty list.</returns>
    /// <exception cref="NotSupportedException">The snapshot layout or a graphic command is not supported.</exception>
    /// <exception cref="InvalidDataException">A record, graphic primitive, or object boundary is malformed or cut.</exception>
    public IReadOnlyList<DrawingSnapshotGraphicObject> ReadLeadingViewObjects()
    {
        DrawingSnapshotViewHeader view = ReadLeadingViewHeaders().Last();
        return view.StoredObjectCount == 0
            ? []
            : DrawingSnapshotGraphicsReader.ReadObjects(Payload, view, Layout, _textEncoding, counted: true, out _);
    }

    /// <summary>Reads graphic views in file order, including empty views, in layouts 0x71, 0x74, 0x76 and 0x78.</summary>
    /// <returns>Each view header and its physical graphic records. An object ID can occur more than once.</returns>
    /// <exception cref="NotSupportedException">The snapshot layout or a graphic command is not supported.</exception>
    /// <exception cref="InvalidDataException">A header, graphic record, or primitive is malformed or cut.</exception>
    public IEnumerable<DrawingSnapshotGraphicView> ReadGraphicViews()
    {
        byte layout = Layout;
        var (length, scaleOffset, countWidth) = GetViewLayout(layout);
        long offset = ContentOffset;
        bool firstPopulated = true;
        while (offset < Payload.Length)
        {
            var view = ReadViewHeader(offset, length, scaleOffset, countWidth);
            offset = view.ContentOffset;
            IReadOnlyList<DrawingSnapshotGraphicObject> objects = [];
            if (view.StoredObjectCount != 0)
            {
                objects = DrawingSnapshotGraphicsReader.ReadObjects(Payload, view, layout, _textEncoding, firstPopulated, out offset);
                firstPopulated = false;
            }
            yield return new DrawingSnapshotGraphicView(view, objects);
        }
    }

    /// <summary>Encodes the snapshot header, views and graphic records as native JSON.</summary>
    public string ToJson(bool indented = false) => DrawingSnapshotJsonWriter.ToJson(this, indented);

    /// <summary>Writes native JSON one view at a time, leaving the stream open.</summary>
    public void WriteJson(Stream stream, bool indented = false) => DrawingSnapshotJsonWriter.Write(this, stream, indented);

    /// <summary>Writes one native JSON object into an existing writer.</summary>
    public void WriteJson(Utf8JsonWriter writer) => DrawingSnapshotJsonWriter.Write(this, writer);

    private static (int Length, int ScaleOffset, int CountWidth) GetViewLayout(byte layout) => layout switch
    {
        0x71 => (95, 85, sizeof(ushort)),
        0x74 or 0x76 => (113, 93, sizeof(uint)),
        0x78 => (121, 101, sizeof(uint)),
        _ => throw new NotSupportedException($"Drawing snapshot view header layout 0x{layout:X2} is not supported."),
    };

    private DrawingSnapshotViewHeader ReadViewHeader(long offset, int length, int scaleOffset, int countWidth)
    {
        Bytes.Need(offset, length, Payload.Length, "drawing snapshot view header");
        if (Payload.Span[(int)offset] != ViewTag)
            throw FormatError.At("unexpected drawing snapshot view tag", offset);

        int id = Bytes.I32(Payload.Span, offset + 1);
        int originCoordinateWidth = Layout == 0x78 ? sizeof(double) : sizeof(float);
        var origin = new DrawingPoint2D(
            ReadFiniteViewValue(offset + 5, "paper origin coordinate", originCoordinateWidth),
            ReadFiniteViewValue(offset + 5 + originCoordinateWidth, "paper origin coordinate", originCoordinateWidth));
        long frameOffset = offset + 5 + 2 * originCoordinateWidth;
        const int axisPointLength = 3 * sizeof(double);
        var frame = new DrawingViewCoordinateSystem(ReadViewPoint(frameOffset),
            ReadViewPoint(frameOffset + axisPointLength), ReadViewPoint(frameOffset + 2 * axisPointLength));

        double scale = ReadFiniteViewValue(offset + scaleOffset, "scale");
        if (scale <= 0)
            throw FormatError.At("drawing snapshot view scale must be positive", offset + scaleOffset);

        long next = offset + length;
        uint objects = countWidth == sizeof(ushort)
            ? Bytes.U16(Payload.Span, next - countWidth)
            : Bytes.U32(Payload.Span, next - countWidth);
        if (objects != 0)
        {
            Bytes.Need(next, 1, Payload.Length, "first drawing snapshot graphic object tag");
            if (Payload.Span[(int)next] != ObjectTag)
                throw FormatError.At("unexpected first drawing snapshot graphic object tag", next);
        }

        return new DrawingSnapshotViewHeader(offset, id, origin, scale, objects, next)
        {
            CoordinateSystem = frame == default ? null : frame,
        };
    }

    internal static bool HasHeader(ReadOnlySpan<byte> head) =>
        head.Length >= HeaderLength && head.StartsWith("DPM"u8) && head[7] == 0;

    internal static DrawingSnapshotDocument Create(byte[] payload, Encoding? textEncoding)
    {
        Bytes.Need(HeaderLength, 1 + sizeof(int), payload.Length, "first drawing snapshot view");
        if (payload[HeaderLength] != ViewTag)
            throw FormatError.At("unexpected first drawing snapshot view tag", HeaderLength);

        double width = ReadPositiveSize(payload, SizeOffset);
        double height = ReadPositiveSize(payload, SizeOffset + sizeof(double));
        string title = Bytes.Text(payload, TitleOffset, HeaderLength - TitleOffset, textEncoding);
        return new DrawingSnapshotDocument(payload, Bytes.U32(payload, 3), new DrawingSize(width, height), title,
            Bytes.I32(payload, HeaderLength + 1), textEncoding);
    }

    private static double ReadPositiveSize(ReadOnlySpan<byte> payload, int offset)
    {
        double dimension = Bytes.F64(payload, offset);
        if (!double.IsFinite(dimension) || dimension <= 0)
            throw FormatError.At("drawing snapshot dimensions must be positive and finite", offset);
        return dimension;
    }

    private DrawingPoint3D ReadViewPoint(long offset) =>
        new(ReadFiniteViewValue(offset, "coordinate system value"),
            ReadFiniteViewValue(offset + sizeof(double), "coordinate system value"),
            ReadFiniteViewValue(offset + 2 * sizeof(double), "coordinate system value"));

    private double ReadFiniteViewValue(long offset, string field, int width = sizeof(double))
    {
        double value = width == sizeof(float) ? Bytes.F32(Payload.Span, offset) : Bytes.F64(Payload.Span, offset);
        if (!double.IsFinite(value))
            throw FormatError.At($"drawing snapshot view {field} must be finite", offset);
        return value;
    }
}
