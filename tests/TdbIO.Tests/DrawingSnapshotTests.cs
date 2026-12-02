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
}
