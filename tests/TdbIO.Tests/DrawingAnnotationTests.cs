using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public sealed class DrawingAnnotationTests
{
    private const int AnnotationSize = 620;
    private const int DetailSize = 876;
    private const int PlaneLinkSize = 64;
    private const int BodyOffset = 26 + 7;

    [Fact]
    public void ReadsAnnotationCentersAndPreservesMissingTextLinks()
    {
        byte[] first = Annotation(93, 41, 64);
        byte[] second = Annotation(92, 0, 0);
        var drawing = Open((0, Section(AnnotationSize, first, second)));

        DrawingTextAnnotation[] annotations = drawing.ReadTextAnnotations().ToArray();
        Assert.Equal(
            [new(BodyOffset + 8, 93, 17, 10, new(-14.5, 72.25), 41, 64, default),
             new(BodyOffset + 8 + AnnotationSize + 1, 92, 17, 10, new(-14.5, 72.25), 0, 0, default)],
            annotations.Select(annotation => annotation with { RawBody = default }));
        Assert.Equal(first[1..], annotations[0].RawBody.ToArray());
        Assert.Equal(second[1..], annotations[1].RawBody.ToArray());
    }

    [Fact]
    public void ReadsDetailViewGeometryAndTextLinks()
    {
        byte[] record = DetailMark();
        var drawing = Open((24, Section(DetailSize, record)));

        DrawingDetailMark detail = Assert.Single(drawing.ReadDetailMarks());
        Assert.Equal(new DrawingDetailMark(BodyOffset + 25 * 8, 59, 17, 65,
            new(-1, 12), new(5, 20), new(9, 14), 53, 67, 71, default), detail with { RawBody = default });
        Assert.Equal(new DrawingPoint2D(2, 16), detail.Center);
        Assert.Equal(5, detail.Radius);
        Assert.Equal(record[1..], detail.RawBody.ToArray());
    }

    [Fact]
    public void ReadsBothPlaneReferencesAndKeepsThePrimaryAnnotationId()
    {
        Guid first = Guid.Parse("01234567-89ab-cdef-9012-3456789abcde");
        Guid second = Guid.Parse("3579bdef-2345-6678-90ab-bb0123456789");
        byte[] link = Concat([4], Le32(90), Le32(93), Le32(11),
            first.ToByteArray(bigEndian: true), Le32(41), second.ToByteArray(bigEndian: true), Le32(64),
            Le32(7), Double(0.625));
        var drawing = Open((0, Section(AnnotationSize, Annotation(93, 0, 0))), (31, Section(PlaneLinkSize, link)));
        var annotation = Assert.Single(drawing.ReadTextAnnotations());

        Assert.Equal(new DrawingAnnotationPlaneLink(BodyOffset + 32 * 8 + AnnotationSize + 1,
            90, annotation.Id, 11, new(first, 41), new(second, 64), 7, 0.625),
            Assert.Single(drawing.ReadAnnotationPlaneLinks()));
    }

    [Fact]
    public void EmptySectionsReturnNoAnnotations()
    {
        var drawing = Open();
        Assert.Empty(drawing.ReadTextAnnotations());
        Assert.Empty(drawing.ReadDetailMarks());
        Assert.Empty(drawing.ReadAnnotationPlaneLinks());
    }

    [Fact]
    public void InvalidAnnotationTypeReportsTheTypeField()
    {
        byte[] row = Annotation(93, 0, 0);
        Le32(255).CopyTo(row, 1);
        var drawing = Open((0, Section(AnnotationSize, row)));
        var error = Assert.Throws<InvalidDataException>(() => drawing.ReadTextAnnotations().ToArray());
        Assert.Equal(BodyOffset + 9L, error.Data["Offset"]);
    }

    [Fact]
    public void NonFiniteDetailCoordinateReportsTheComponentOffset()
    {
        byte[] row = DetailMark();
        Double(double.NaN).CopyTo(row, 57);
        var drawing = Open((24, Section(DetailSize, row)));
        var error = Assert.Throws<InvalidDataException>(() => drawing.ReadDetailMarks().ToArray());
        Assert.Equal(BodyOffset + 25 * 8 + 57L, error.Data["Offset"]);
    }

    [Fact]
    public void InvalidPlaneLinkWidthReportsTheWidthField()
    {
        var drawing = Open((31, Section(PlaneLinkSize - 1)));
        var error = Assert.Throws<InvalidDataException>(() => drawing.ReadAnnotationPlaneLinks().ToArray());
        Assert.Equal(BodyOffset + 32 * 8 - 4L, error.Data["Offset"]);
    }

    private static DrawingDocument Open(params (int Ordinal, byte[] Content)[] overrides)
    {
        byte[][] sections = Enumerable.Repeat(Section(7), 32).ToArray();
        sections[0] = Section(AnnotationSize);
        sections[24] = Section(DetailSize);
        sections[31] = Section(PlaneLinkSize);
        foreach (var (ordinal, content) in overrides)
            sections[ordinal] = content;
        byte[] payload = Concat(DrawingPayload()[..26], [0, 0, 0, 0x80, 0, 0, 0], Concat(sections));
        return Assert.IsType<DrawingDocument>(TdbFile.Open(new MemoryStream(Gzip(payload))));
    }

    private static byte[] Annotation(uint id, uint firstText, uint secondText)
    {
        byte[] row = new byte[AnnotationSize + 1];
        Concat([4], Le32(254), Le32(id), Le32(17)).CopyTo(row, 0);
        Le32(10).CopyTo(row, 17);
        Concat(Double(-14.5), Double(72.25)).CopyTo(row, 25);
        Le32(firstText).CopyTo(row, 521);
        Le32(secondText).CopyTo(row, 585);
        return row;
    }

    private static byte[] DetailMark()
    {
        byte[] row = new byte[DetailSize + 1];
        Concat([4], Le32(303), Le32(59), Le32(17), Le32(65)).CopyTo(row, 0);
        Concat(Double(-1), Double(12), Double(5), Double(20), Double(9), Double(14)).CopyTo(row, 33);
        Le32(53).CopyTo(row, 297);
        Concat(Le32(67), Le32(71)).CopyTo(row, 449);
        return row;
    }

    private static byte[] Section(int width, params byte[][] rows) => Concat(Le32(rows.Length), Le32(width), Concat(rows));

    private static byte[] Double(double value) => Le64(BitConverter.DoubleToUInt64Bits(value));
}
