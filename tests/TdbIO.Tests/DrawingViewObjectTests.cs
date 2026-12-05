using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public sealed class DrawingViewObjectTests
{
    private const int LinkSize = 144;
    private const int DetailSize = 152;
    private const int FirstLinkOffset = 26 + 7 + 44 * 8;
    private const int FirstDetailOffset = FirstLinkOffset + 8;
    private static readonly Guid ModelGuid = Guid.Parse("01234567-89ab-cdef-9012-3456789abcde");
    private static readonly Guid AssemblyGuid = Guid.Parse("3579bdef-2345-6678-90ab-bb0123456789");

    [Fact]
    public void ReadsViewLinkGuidsAndKeepsTheirOriginalBodies()
    {
        byte[] first = Link(31, 9, ModelGuid, AssemblyGuid);
        byte[] second = Link(30, 8, Guid.Empty, Guid.Empty);
        var drawing = Open(Section(LinkSize, first, second), Section(DetailSize));

        var links = drawing.ReadViewObjectLinks().ToArray();
        Assert.Equal(
            [new(FirstLinkOffset, 31, 9, ModelGuid, AssemblyGuid, default),
             new(FirstLinkOffset + LinkSize + 1, 30, 8, Guid.Empty, Guid.Empty, default)],
            links.Select(link => link with { RawBody = default }));
        Assert.Equal(first[1..], links[0].RawBody.ToArray());
        Assert.Equal(second[1..], links[1].RawBody.ToArray());
        Assert.Empty(drawing.ReadViewObjectDetails());
    }

    [Fact]
    public void ReadsDetailsInFileOrderAndAppliesTheStoredFlagAndMask()
    {
        double[] values = [1.25, 0, -7.5, 0, 0, 12.75];
        byte[] first = Detail(82, 31, AssemblyGuid, 37, 6, 1, values);
        byte[] second = Detail(81, 90, Guid.Empty, 63, 7, 0, values);
        var drawing = Open(Section(LinkSize, Link(31, 9, ModelGuid, AssemblyGuid)),
            Section(DetailSize, first, second));
        long offset = FirstDetailOffset + LinkSize + 1L;

        var details = drawing.ReadViewObjectDetails().ToArray();
        Assert.Equal(
            [new(offset, 82, 31, AssemblyGuid, 37, 6, 1, default),
             new(offset + DetailSize + 1, 81, 90, Guid.Empty, 63, 7, 0, default)],
            details.Select(detail => detail with { RawBody = default }));
        Assert.Equal(first[1..], details[0].RawBody.ToArray());
        Assert.Equal(second[1..], details[1].RawBody.ToArray());
        Assert.Equal(new double?[] { 1.25, null, -7.5, null, null, 12.75 },
            Enumerable.Range(0, 6).Select(details[0].GetSupplementalValue));
        Assert.All(Enumerable.Range(0, 6), slot => Assert.Null(details[1].GetSupplementalValue(slot)));
        Assert.Throws<ArgumentOutOfRangeException>(() => details[0].GetSupplementalValue(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => details[0].GetSupplementalValue(6));
    }

    [Fact]
    public void EmptyViewLinkSectionReturnsNoLinks()
    {
        Assert.Empty(Open(Section(LinkSize), Section(DetailSize)).ReadViewObjectLinks());
    }

    [Fact]
    public void InvalidViewLinkWidthReportsTheWidthField()
    {
        var drawing = Open(Section(LinkSize - 1), Section(DetailSize));
        var error = Assert.Throws<InvalidDataException>(() => drawing.ReadViewObjectLinks().ToArray());
        Assert.Equal(FirstLinkOffset - 4L, error.Data["Offset"]);
    }

    [Fact]
    public void InvalidViewObjectDetailFlagReportsTheRowOffset()
    {
        byte[] row = Detail(82, 31, ModelGuid, 0, 6, 0, new double[6]);
        row[0] = 3;
        var drawing = Open(Section(LinkSize), Section(DetailSize, row));
        var error = Assert.Throws<InvalidDataException>(() => drawing.ReadViewObjectDetails().ToArray());
        Assert.Equal((long)FirstDetailOffset, error.Data["Offset"]);
    }

    private static DrawingDocument Open(byte[] links, byte[] details)
    {
        byte[] payload = Concat(DrawingPayload()[..26], [0, 0, 0, 0x80, 0, 0, 0],
            Concat(Enumerable.Repeat(Section(7), 43).ToArray()), links, details);
        return Assert.IsType<DrawingDocument>(TdbFile.Open(new MemoryStream(Gzip(payload))));
    }

    private static byte[] Section(int width, params byte[][] rows) => Concat(Le32(rows.Length), Le32(width), Concat(rows));

    private static byte[] Link(uint id, uint view, Guid model, Guid assembly) =>
        Concat([4], Le32(id), Le32(view), model.ToByteArray(bigEndian: true), new byte[32],
            assembly.ToByteArray(bigEndian: true), new byte[72]);

    private static byte[] Detail(uint id, uint owner, Guid model, uint mask, uint code, uint flag, double[] values) =>
        Concat([4], Le32(id), Le32(owner), model.ToByteArray(bigEndian: true), Le32(mask), Le32(code), new byte[8],
            Le32(flag), new byte[60], Concat(values.Select(value => Le64(BitConverter.DoubleToUInt64Bits(value))).ToArray()));
}
