using System.Text;
using TdbIO.Internal;

namespace TdbIO;

/// <summary>An uncompressed Tekla drawing snapshot (<c>.dg.dpm</c>) with its header and stored graphic data.</summary>
public sealed class DrawingSnapshotDocument : TdbDocument
{
    private const int HeaderLength = 144;
    private const int SizeOffset = 8;
    private const int TitleOffset = 24;
    private const byte ViewTag = 6;

    private DrawingSnapshotDocument(byte[] payload, uint field3, DrawingSize size, string title, int firstViewId)
        : base(TdbFileKind.DrawingSnapshot, [])
    {
        Payload = payload;
        Field3 = field3;
        Size = size;
        Title = title;
        FirstViewId = firstViewId;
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
            Bytes.I32(payload, HeaderLength + 1));
    }

    private static double ReadPositiveSize(ReadOnlySpan<byte> payload, int offset)
    {
        double dimension = Bytes.F64(payload, offset);
        if (!double.IsFinite(dimension) || dimension <= 0)
            throw FormatError.At("drawing snapshot dimensions must be positive and finite", offset);
        return dimension;
    }
}
