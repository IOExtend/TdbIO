using System.Buffers.Binary;
using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public sealed class DrawingPropertyLinkTests
{
    [Fact]
    public void ReadsBothLinkSectionsAndResolvesPresetsInLinkOrder()
    {
        DrawingDocument document = Open(Payload());
        DrawingSection[] sections = document.ReadSections().ToArray();
        DrawingPropertyLink numeric = Assert.Single(document.ReadNumericPropertyLinks());
        Assert.Equal(new DrawingPropertyLink(sections[18].Offset + 8, 708, 840, 202), numeric);
        Assert.Equal(840u, Assert.Single(document.ReadNumericProperties()).Id);

        long firstLink = sections[20].Offset + 8;
        DrawingPropertyLink[] links = document.ReadTextPropertyLinks().ToArray();
        Assert.Equal(
            [new DrawingPropertyLink(firstLink, 950, 901, 203),
             new DrawingPropertyLink(firstLink + 13, 951, 903, 202),
             new DrawingPropertyLink(firstLink + 26, 952, 902, 0),
             new DrawingPropertyLink(firstLink + 39, 953, 902, 202)],
            links);

        DrawingView[] views = document.ReadViews().ToArray();
        Assert.Equal(
            [new DrawingViewPropertyPreset(views[1], links[0], " "),
             new DrawingViewPropertyPreset(views[0], links[3], "Plan")],
            document.ReadViewPropertyPresets());
    }

    [Theory]
    [InlineData(true, 18)]
    [InlineData(false, 20)]
    public void InvalidLinkWidthReportsTheWidthField(bool numeric, int ordinal)
    {
        byte[] payload = Payload();
        long offset = Open(payload).ReadSections().ElementAt(ordinal).Offset + 4;
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan((int)offset - 4), 0);
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan((int)offset), 11);
        var drawing = Open(payload);

        CheckOffset(offset, () => (numeric ? drawing.ReadNumericPropertyLinks() : drawing.ReadTextPropertyLinks()).ToArray());
    }

    [Theory]
    [InlineData(5)]
    [InlineData(9)]
    public void UnresolvedPresetLinkReportsTheRelevantField(int field)
    {
        byte[] payload = Payload();
        long link = Open(payload).ReadTextPropertyLinks().First().Offset;
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan((int)link + field), 999);
        var drawing = Open(payload);
        Assert.Equal(field == 5 ? 999u : 901u, drawing.ReadTextPropertyLinks().First().PropertyId);
        CheckOffset(link + field, () => drawing.ReadViewPropertyPresets().ToArray());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AmbiguousPresetTargetReportsTheRepeatedKey(bool view)
    {
        byte[] payload = Payload();
        var drawing = Open(payload);
        long offset = view ? drawing.ReadViews().ElementAt(1).Offset + 9
            : drawing.ReadTextProperties().ElementAt(1).Offset + 1;
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan((int)offset), view ? 202u : 901u);
        CheckOffset(offset, () => Open(payload).ReadViewPropertyPresets().ToArray());
    }

    private static DrawingDocument Open(byte[] payload) =>
        Assert.IsType<DrawingDocument>(TdbFile.Open(new MemoryStream(Gzip(payload))));

    private static void CheckOffset(long offset, Action read)
    {
        var error = Assert.Throws<InvalidDataException>(read);
        Assert.Equal(offset, error.Data["Offset"]);
    }

    private static byte[] Payload() => Concat(
        DrawingPayload()[..26], [0, 0, 0, 0x80, 0, 0, 0],
        EmptySections(4), Le32(2), Le32(4740),
        [4], Le32(260), Le32(784), Le32(202), new byte[4728],
        [4], Le32(260), Le32(785), Le32(203), new byte[4728],
        EmptySections(13), Le32(1), Le32(12), Link(708, 840, 202),
        Le32(1), Le32(37), [4], Le32(840), Le32(0), Le64(0), Field("Distance", 21),
        Le32(4), Le32(12), Link(950, 901, 203), Link(951, 903, 202), Link(952, 902, 0), Link(953, 902, 202),
        Le32(3), Le32(110), TextProperty(901, "gr_cl_view_prop", " "), TextProperty(902, "gr_cl_view_prop", "Plan"),
        TextProperty(903, "Caption", "West"));

    private static byte[] EmptySections(int count) =>
        Concat(Enumerable.Repeat(Concat(Le32(0), Le32(7)), count).ToArray());

    private static byte[] Link(uint id, uint property, uint scope) => Concat([4], Le32(id), Le32(property), Le32(scope));

    private static byte[] TextProperty(uint id, string name, string value) =>
        Concat([4], Le32(id), Le32(2), Field(name, 21), Field(value, 81));

    private static byte[] Field(string text, int width)
    {
        var bytes = new byte[width];
        Ascii(text).CopyTo(bytes, 0);
        return bytes;
    }
}
