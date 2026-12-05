using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using TdbIO.Internal;

namespace TdbIO.Tests;

/// <summary>Builders of synthetic test input. Every test input is made here or in the other parts of this class; no sample
/// bytes are copied into the tests.</summary>
internal static partial class Synthetic
{
    public static byte[] Le16(ushort v) { var b = new byte[2]; BinaryPrimitives.WriteUInt16LittleEndian(b, v); return b; }

    public static byte[] Le32(uint v) { var b = new byte[4]; BinaryPrimitives.WriteUInt32LittleEndian(b, v); return b; }

    public static byte[] Le32(int v) { var b = new byte[4]; BinaryPrimitives.WriteInt32LittleEndian(b, v); return b; }

    public static byte[] Le64(ulong v) { var b = new byte[8]; BinaryPrimitives.WriteUInt64LittleEndian(b, v); return b; }

    public static byte[] Be16(ushort v) { var b = new byte[2]; BinaryPrimitives.WriteUInt16BigEndian(b, v); return b; }

    public static byte[] Be32(uint v) { var b = new byte[4]; BinaryPrimitives.WriteUInt32BigEndian(b, v); return b; }

    public static byte[] Ascii(string text) => Encoding.ASCII.GetBytes(text);

    public static byte[] Concat(params byte[][] parts) => parts.SelectMany(p => p).ToArray();

    public static byte[] DrawingPayload() =>
        Concat(Ascii("Xsteel  9.52"), Le32(1), Le32(513), [4], Le32(1712), [0], [0x27, 0x8A, 0x55]);

    public static byte[] DrawingSnapshotPayload()
    {
        const int headerLength = 144;
        byte[] header = new byte[headerLength];
        Ascii("DPM").CopyTo(header, 0);
        Le32(0x9281).CopyTo(header, 3);
        Le64(BitConverter.DoubleToUInt64Bits(620.5)).CopyTo(header, 8);
        Le64(BitConverter.DoubleToUInt64Bits(475.25)).CopyTo(header, 16);
        Ascii("Test sheet").CopyTo(header, 24);
        header[48] = 0xff;
        return Concat(header, [6], Le32(73), [1, 2, 3, 4]);
    }

    public static byte[] SnapshotWithViews(int marker, params byte[][] views)
    {
        byte[] header = DrawingSnapshotPayload()[..144];
        header[4] = (byte)marker;
        return Concat(header, Concat(views));
    }

    public static byte[] ViewHeader(int length, int scaleOffset, int countWidth, int id, double scale, uint objects)
    {
        var bytes = new byte[length];
        bytes[0] = 6;
        Le32(unchecked((uint)id)).CopyTo(bytes, 1);
        if (length == 121)
        {
            BinaryPrimitives.WriteDoubleLittleEndian(bytes.AsSpan(5), 14);
            BinaryPrimitives.WriteDoubleLittleEndian(bytes.AsSpan(13), -8);
        }
        else
        {
            BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(5), 14);
            BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(9), -8);
        }
        Le64(BitConverter.DoubleToUInt64Bits(scale)).CopyTo(bytes, scaleOffset);
        Le32(objects).AsSpan(0, countWidth).CopyTo(bytes.AsSpan(length - countWidth));
        return bytes;
    }

    public static byte[] GraphicObject(int id, byte kind, byte[] run) =>
        Concat([4], Le32(unchecked((uint)id)), [kind, 1, 0, 0], run);

    public static byte[] DrawingLayoutPayload(string version)
    {
        bool legacy = version == "7.98";
        int width = legacy ? 144 : 168;
        int sizeOffset = legacy ? 113 : 97;

        byte[] size = Concat([4], Le32(261), Le32(974), Le32(0), new byte[width - 12]);
        Ascii("Workshop").CopyTo(size, 13);
        BinaryPrimitives.WriteUInt32LittleEndian(size.AsSpan(81), 355);
        BinaryPrimitives.WriteDoubleLittleEndian(size.AsSpan(sizeOffset), 575.25);
        BinaryPrimitives.WriteDoubleLittleEndian(size.AsSpan(sizeOffset + 8), 315.5);

        byte[] emptySize = Concat([4], Le32(260), Le32(971), Le32(0), new byte[width - 12]);
        Ascii("Default").CopyTo(emptySize, 13);
        BinaryPrimitives.WriteUInt32LittleEndian(emptySize.AsSpan(81), 355);

        byte[] tableSet = Concat([4], Le32(legacy ? 262 : 0), Le32(355), Le32(0), new byte[176 - 12]);
        Ascii("Details").CopyTo(tableSet, 13);

        return Concat(Ascii("Xsteel  " + version), Le32(2), Le32(810), [4], Le32(812), [4], Le32(813),
            Le32(2), Le32(width), size, emptySize, Le32(1), Le32(176), tableSet);
    }

    /// <summary>The raw deflate stream of <paramref name="payload"/>.</summary>
    public static byte[] Deflate(byte[] payload)
    {
        var deflated = new MemoryStream();
        using (var deflate = new DeflateStream(deflated, CompressionLevel.Optimal, leaveOpen: true)) deflate.Write(payload);
        // Some runtimes write nothing for empty input, but a deflate stream needs a final block: 03 00 is an empty one.
        return deflated.Length == 0 ? [0x03, 0x00] : deflated.ToArray();
    }

    /// <summary>One gzip member as model files store it: header 1F 8B 08 00 with MTIME 0, raw deflate, CRC-32 and size.</summary>
    public static byte[] Gzip(byte[] payload) =>
        Concat([0x1F, 0x8B, 0x08, 0x00, 0, 0, 0, 0, 0x04, 0x0A], Deflate(payload), Le32(Crc32.Compute(payload)), Le32((uint)payload.Length));
}
