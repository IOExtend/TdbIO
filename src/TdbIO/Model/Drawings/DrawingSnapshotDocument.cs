using System.Text;
using System.Text.Json;
using TdbIO.Internal;

namespace TdbIO;

/// <summary>An uncompressed Tekla drawing snapshot (<c>.dg.dpm</c>) with its header and stored graphic data.</summary>
public sealed class DrawingSnapshotDocument : TdbDocument
{
    private readonly Encoding? _textEncoding;
    internal byte Layout => Payload.Span[4];

    internal DrawingSnapshotDocument(byte[] payload, uint field3, DrawingSize size, string title, int firstViewId,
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
    public int ContentOffset => DrawingSnapshotHeaderReader.ContentOffset;

    /// <summary>The stored graphic data following the header.</summary>
    public ReadOnlyMemory<byte> Content => Payload[ContentOffset..];

    /// <summary>Reads the leading view headers in file order, through the first view that declares objects.</summary>
    /// <returns>Each leading empty view header and the header of the first view with graphic objects, when present.</returns>
    /// <exception cref="NotSupportedException">The snapshot's view header layout is not supported.</exception>
    /// <exception cref="InvalidDataException">A view header or the first graphic object marker is malformed or cut.</exception>
    public IEnumerable<DrawingSnapshotViewHeader> ReadLeadingViewHeaders()
    {
        long offset = ContentOffset;
        while (offset < Payload.Length)
        {
            var view = DrawingSnapshotHeaderReader.ReadView(Payload.Span, offset, Layout);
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
        long offset = ContentOffset;
        bool firstPopulated = true;
        while (offset < Payload.Length)
        {
            var view = DrawingSnapshotHeaderReader.ReadView(Payload.Span, offset, layout);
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
}
