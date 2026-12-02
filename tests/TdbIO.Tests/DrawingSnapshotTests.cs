using System.Text;
using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public sealed class DrawingSnapshotTests
{
    [Fact]
    public void DetectsAndOpensTheSnapshotByItsHeader()
    {
        byte[] bytes = DrawingSnapshotPayload();
        using var stream = new MemoryStream(bytes);
        Assert.Equal(TdbFileKind.DrawingSnapshot, TdbFile.DetectKind(stream, "sheet.bin"));
        Assert.Equal(0, stream.Position);

        var snapshot = Assert.IsType<DrawingSnapshotDocument>(TdbFile.Open(stream));
        Assert.Equal(0x9281u, snapshot.Field3);
        Assert.Equal(new DrawingSize(620.5, 475.25), snapshot.Size);
        Assert.Equal("Test sheet", snapshot.Title);
        Assert.Equal(73, snapshot.FirstViewId);
        Assert.Equal(144, snapshot.ContentOffset);
        Assert.Equal(bytes[144..], snapshot.Content.ToArray());
        Assert.Equal(bytes, snapshot.Payload.ToArray());
    }

    [Fact]
    public void UsesExplicitTitleEncoding()
    {
        byte[] bytes = DrawingSnapshotPayload();
        bytes[24] = 0xe9;
        bytes[25] = 0;
        var snapshot = Assert.IsType<DrawingSnapshotDocument>(TdbFile.Open(new MemoryStream(bytes),
            options: new TdbReadOptions { TextEncoding = Encoding.Latin1 }));
        Assert.Equal("é", snapshot.Title);
    }

    [Fact]
    public void PrefixAloneDoesNotIdentifySnapshot()
    {
        Assert.Equal(TdbFileKind.Unknown, TdbFile.DetectKind(new MemoryStream(Ascii("DPM"))));
    }

    [Theory]
    [InlineData(8, 0)]
    [InlineData(16, double.NaN)]
    public void InvalidPaperDimensionReportsItsOffset(int offset, double dimension)
    {
        byte[] bytes = DrawingSnapshotPayload();
        Le64(BitConverter.DoubleToUInt64Bits(dimension)).CopyTo(bytes, offset);
        var error = Assert.Throws<InvalidDataException>(() => TdbFile.Open(new MemoryStream(bytes)));
        Assert.Equal((long)offset, error.Data["Offset"]);
    }

    [Fact]
    public void InvalidOrTruncatedViewReportsTheContentOffset()
    {
        byte[] bytes = DrawingSnapshotPayload();
        var truncated = Assert.Throws<InvalidDataException>(() => TdbFile.Open(new MemoryStream(bytes[..147])));
        Assert.Equal(144L, truncated.Data["Offset"]);

        bytes[144] = 5;
        var malformed = Assert.Throws<InvalidDataException>(() => TdbFile.Open(new MemoryStream(bytes)));
        Assert.Equal(144L, malformed.Data["Offset"]);
    }

    [Fact]
    public void SnapshotUsesTheUnpackedLengthLimit()
    {
        byte[] bytes = DrawingSnapshotPayload();
        var error = Assert.Throws<InvalidDataException>(() => TdbFile.Open(new MemoryStream(bytes),
            options: new TdbReadOptions { MaxUnpackedLength = bytes.Length - 1 }));
        Assert.Contains("MaxUnpackedLength", error.Message);
    }

    [Theory]
    [InlineData(0x71, 95, 85, 2)]
    [InlineData(0x74, 113, 93, 4)]
    [InlineData(0x76, 113, 93, 4)]
    [InlineData(0x78, 121, 101, 4)]
    public void ReadsConsecutiveViewHeadersUpToTheFirstObject(int marker, int length, int scaleOffset, int countWidth)
    {
        byte[] empty = ViewHeader(length, scaleOffset, countWidth, 0, 1, 0);
        byte[] sheet = ViewHeader(length, scaleOffset, countWidth, -37, 40, 513);
        var snapshot = Open(SnapshotWithViews(marker, empty, sheet, [4, 6, 0, 0, 0]));

        Assert.Equal(
            [new DrawingSnapshotViewHeader(144, 0, new(14, -8), 1, 0, 144 + length),
             new DrawingSnapshotViewHeader(144 + length, -37, new(14, -8), 40, 513, 144 + 2 * length)],
            snapshot.ReadLeadingViewHeaders());
    }

    [Fact]
    public void ReadsACompleteEmptyViewAtTheEndOfTheSnapshot()
    {
        byte[] bytes = SnapshotWithViews(0x78, ViewHeader(121, 101, 4, 0, 1, 0));
        Assert.Equal(0u, Assert.Single(Open(bytes).ReadLeadingViewHeaders()).StoredObjectCount);
    }

    [Fact]
    public void UnknownViewLayoutLeavesTheSnapshotHeaderAvailable()
    {
        var snapshot = Open(DrawingSnapshotPayload());
        Assert.Equal("Test sheet", snapshot.Title);
        Assert.Throws<NotSupportedException>(() => snapshot.ReadLeadingViewHeaders().ToArray());
    }

    [Fact]
    public void TruncatedSecondViewHeaderReportsItsOffset()
    {
        byte[] bytes = SnapshotWithViews(0x78, ViewHeader(121, 101, 4, 0, 1, 0), [6, 0, 0, 0, 0]);
        var error = Assert.Throws<InvalidDataException>(() => Open(bytes).ReadLeadingViewHeaders().ToArray());
        Assert.Equal(265L, error.Data["Offset"]);
    }

    [Theory]
    [InlineData(144 + 5, double.NaN)]
    [InlineData(144 + 101, 0)]
    public void InvalidViewValuesReportTheFieldOffset(int offset, double value)
    {
        byte[] bytes = SnapshotWithViews(0x78, ViewHeader(121, 101, 4, 0, 1, 0));
        Le64(BitConverter.DoubleToUInt64Bits(value)).CopyTo(bytes, offset);
        var error = Assert.Throws<InvalidDataException>(() => Open(bytes).ReadLeadingViewHeaders().ToArray());
        Assert.Equal((long)offset, error.Data["Offset"]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MissingOrInvalidFirstObjectReportsItsOffset(bool wrongTag)
    {
        byte[] view = ViewHeader(121, 101, 4, 17, 20, 1);
        byte[] bytes = SnapshotWithViews(0x78, view, wrongTag ? [3] : []);
        var error = Assert.Throws<InvalidDataException>(() => Open(bytes).ReadLeadingViewHeaders().ToArray());
        Assert.Equal(265L, error.Data["Offset"]);
    }

    private static DrawingSnapshotDocument Open(byte[] bytes) =>
        Assert.IsType<DrawingSnapshotDocument>(TdbFile.Open(new MemoryStream(bytes)));

    private static byte[] SnapshotWithViews(int marker, params byte[][] views)
    {
        byte[] header = DrawingSnapshotPayload()[..144];
        header[4] = (byte)marker;
        return Concat(header, Concat(views));
    }

    private static byte[] ViewHeader(int length, int scaleOffset, int countWidth, int id, double scale, uint objects)
    {
        var bytes = new byte[length];
        bytes[0] = 6;
        Le32(unchecked((uint)id)).CopyTo(bytes, 1);
        Le64(BitConverter.DoubleToUInt64Bits(14)).CopyTo(bytes, 5);
        Le64(BitConverter.DoubleToUInt64Bits(-8)).CopyTo(bytes, 13);
        Le64(BitConverter.DoubleToUInt64Bits(scale)).CopyTo(bytes, scaleOffset);
        Le32(objects).AsSpan(0, countWidth).CopyTo(bytes.AsSpan(length - countWidth));
        return bytes;
    }
}
