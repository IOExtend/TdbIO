using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public sealed class DrawingSectionMarkTests
{
    private const int MarkSize = 964;
    private const int ViewSize = 4740;
    private const int LinkSize = 64;
    private const int FirstRowOffset = 26 + 7 + 11 * 8 + 2 * (ViewSize + 1);

    [Fact]
    public void ReadsStoredPointsAndTextLinksInFileOrder()
    {
        byte[] xml = Ascii("<Mark/>");
        byte[][] texts = [TextRow(12, 0, 2, xml)[..46], TextRow(64, 0, 2, xml)[..46],
            TextRow(88, 0, 2, xml)[..46], TextRow(102, 0, 2, xml)[..46]];
        var drawing = Open(Section(MarkSize, Mark(24, 12, 64, 88, 102, sectionView: 11), Mark(23, 12, 0, 88, 0)), texts);

        DrawingPoint3D first = new(-14, 27.25, 3);
        DrawingPoint3D second = new(19, 22, -4);
        DrawingSectionMark[] marks = drawing.ReadSectionMarks().ToArray();
        Assert.Equal(
            [new DrawingSectionMark(FirstRowOffset, 24, 9, 7, first, second, 12, 64, 88, 102) { SectionViewNumber = 11 },
             new DrawingSectionMark(FirstRowOffset + MarkSize + 1, 23, 9, 7, first, second, 12, 0, 88, 0)],
            marks);
        var views = drawing.ReadViews().ToDictionary(view => view.Number);
        Assert.Equal(100u, views[marks[0].ViewNumber].Id);
        Assert.Equal(200u, views[marks[0].SectionViewNumber!.Value].Id);
        Assert.Equal([12u, 64u, 88u, 102u], drawing.ReadTextSection().Chains.Select(chain => chain.HeadId));
    }

    [Fact]
    public void PreservesASectionViewReferenceWhoseTargetIsMissing()
    {
        var drawing = Open(Section(MarkSize, Mark(24, 0, 0, 0, 0, sectionView: 15)));
        Assert.Equal(15u, Assert.Single(drawing.ReadSectionMarks()).SectionViewNumber);
        Assert.DoesNotContain(drawing.ReadViews(), view => view.Number == 15);
    }

    [Fact]
    public void EmptySectionReturnsNoMarks()
    {
        Assert.Empty(Open(Section(MarkSize)).ReadSectionMarks());
    }

    [Fact]
    public void WrongRowWidthReportsTheWidthField()
    {
        var drawing = Open(Section(MarkSize - 1));
        var error = Assert.Throws<InvalidDataException>(() => drawing.ReadSectionMarks().ToArray());
        Assert.Equal(FirstRowOffset - 4L, error.Data["Offset"]);
    }

    [Fact]
    public void WrongObjectTypeReportsTheTypeField()
    {
        byte[] row = Mark(24, 0, 0, 0, 0);
        Le32(272).CopyTo(row, 1);
        var drawing = Open(Section(MarkSize, row));
        var error = Assert.Throws<InvalidDataException>(() => drawing.ReadSectionMarks().ToArray());
        Assert.Equal(FirstRowOffset + 1L, error.Data["Offset"]);
    }

    [Fact]
    public void NonFiniteCoordinateReportsTheComponentOffset()
    {
        byte[] row = Mark(24, 0, 0, 0, 0);
        Double(double.PositiveInfinity).CopyTo(row, 57);
        var drawing = Open(Section(MarkSize, row));
        var error = Assert.Throws<InvalidDataException>(() => drawing.ReadSectionMarks().ToArray());
        Assert.Equal(FirstRowOffset + 57L, error.Data["Offset"]);
    }

    [Fact]
    public void ReadsSectionViewLinksInFileOrderAndKeepsMissingTargets()
    {
        byte[] marks = Section(MarkSize, Mark(24, 0, 0, 0, 0, sectionView: 11));
        var drawing = Open(marks, text: [], links: Section(LinkSize, Link(72, 11, 24), Link(71, 19, 25)));
        long firstLink = FirstRowOffset + 24 * 8 + MarkSize + 1;

        Assert.Equal([new DrawingSectionViewLink(firstLink, 72, 11, 24),
            new DrawingSectionViewLink(firstLink + LinkSize + 1, 71, 19, 25)], drawing.ReadSectionViewLinks());
        Assert.Equal(24u, Assert.Single(drawing.ReadSectionMarks()).Id);
        Assert.Contains(drawing.ReadViews(), view => view.Number == 11);
        Assert.DoesNotContain(drawing.ReadViews(), view => view.Number == 19);
    }

    [Fact]
    public void RejectsAnInvalidSectionViewLinkWidth()
    {
        var drawing = Open(Section(MarkSize), text: [], links: Section(LinkSize - 1));
        var error = Assert.Throws<InvalidDataException>(() => drawing.ReadSectionViewLinks().ToArray());
        Assert.Equal(FirstRowOffset + 24 * 8 - 4L, error.Data["Offset"]);
    }

    [Fact]
    public void EmptySectionViewLinkTableReturnsNoRows()
    {
        Assert.Empty(Open(Section(MarkSize)).ReadSectionViewLinks());
    }

    private static DrawingDocument Open(byte[] marks, params byte[][] text) => Open(marks, text, Section(LinkSize));

    private static DrawingDocument Open(byte[] marks, byte[][] text, byte[] links)
    {
        byte[][] sections = Enumerable.Repeat(Section(7), 35).ToArray();
        sections[4] = Section(ViewSize, View(100, 9), View(200, 11));
        sections[10] = marks;
        sections[17] = Section(45, text);
        sections[34] = links;
        byte[] payload = Concat(DrawingPayload()[..26], [0, 0, 0, 0x80, 0, 0, 0], Concat(sections));
        return Assert.IsType<DrawingDocument>(TdbFile.Open(new MemoryStream(Gzip(payload))));
    }

    private static byte[] View(uint id, uint number) =>
        Concat([4], Le32(260), Le32(id), Le32(number), new byte[ViewSize - 12]);

    private static byte[] Link(uint id, uint view, uint mark) =>
        Concat([4], Le32(id), Le32(view), Le32(mark), new byte[LinkSize - 12]);

    private static byte[] Mark(uint id, uint first, uint second, uint third, uint fourth, uint sectionView = 0)
    {
        byte[] row = new byte[MarkSize + 1];
        Concat([4], Le32(273), Le32(id), Le32(9), Le32(7)).CopyTo(row, 0);
        Concat(Double(-14), Double(27.25), Double(3), Double(19), Double(22), Double(-4)).CopyTo(row, 17);
        Le32(sectionView).CopyTo(row, 249);
        Concat(Le32(first), Le32(second)).CopyTo(row, 401);
        Concat(Le32(third), Le32(fourth)).CopyTo(row, 609);
        return row;
    }

    private static byte[] Section(int width, params byte[][] rows) => Concat(Le32(rows.Length), Le32(width), Concat(rows));

    private static byte[] Double(double value) => Le64(BitConverter.DoubleToUInt64Bits(value));
}
