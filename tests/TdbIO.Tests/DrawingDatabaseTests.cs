using System.Buffers.Binary;
using System.Text;
using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public sealed class DrawingDatabaseTests
{
    private static readonly Guid FirstGuid = new("aabbccdd-1234-4321-9876-010203040506");
    private static readonly Guid SecondGuid = new("deadbeef-abcd-4321-9876-010203040506");

    [Fact]
    public void ReadsBothTrailerPairsAndKeepsTheFileOffsets()
    {
        byte[] payload = BasicPayload();
        using var input = new MemoryStream(Gzip(payload));
        Assert.Equal(TdbFileKind.DrawingDatabase, TdbFile.DetectKind(input));
        input.Position = 0;
        var drawing = Assert.IsType<DrawingDatabaseDocument>(TdbFile.Open(input));
        Assert.Equal("9.52", drawing.Version);
        Assert.Equal(76, drawing.ContentOffset);
        Assert.Equal(payload, drawing.Payload.ToArray());
        var first = drawing.Sections[0];
        Assert.Equal((0, 76, 187, 4, 2), (first.Ordinal, first.Offset, first.End, first.RowSize, first.Count));
        Assert.Equal([1u, 0u], first.Descriptors);
        var row = first.GetRow(0);
        Assert.Equal(96, row.Offset);
        Assert.Equal(4, row.Marker);
        Assert.Equal(Le32(21), row.Body.ToArray());
        Assert.Equal((17u, FirstGuid, 29u, SecondGuid),
            (row.TrailerField0, row.FirstGuid, row.TrailerField20, row.SecondGuid));
        Assert.Equal(141, first.GetRow(1).Offset);
        Assert.Throws<ArgumentOutOfRangeException>(() => first.GetRow(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => first.GetRow(2));
        var empty = drawing.Sections[1];
        Assert.Equal((1, 187, payload.Length, 7, 0), (empty.Ordinal, empty.Offset, empty.End, empty.RowSize, empty.Count));
    }

    [Fact]
    public void ReadsSizesAndViewsFromTheirDrawingDatabaseSections()
    {
        byte[][] sections = Enumerable.Range(0, 12).Select(_ => Section(1, [1])).ToArray();
        sections[6] = Section(4740, [1], Row(Concat(Le32(260), Le32(12), Le32(6), new byte[4728])));
        sections[9] = Section(52, [1], Row(SizeBody(52, 266, 16, 640, 480)));
        sections[11] = Section(6148, [1], Row(SizeBody(6148, 269, 112, 640, 480)));

        var drawing = Open(Payload(sections));
        Assert.Equal(new DrawingSize(640, 480), drawing.ReadSize());
        int offset = drawing.Sections[6].GetRow(0).Offset;
        Assert.Equal(new DrawingView(offset, 12, 6), Assert.Single(drawing.ReadViews()));

        sections[11] = Section(6148, [1], Row(SizeBody(6148, 269, 112, 640, 481)));
        drawing = Open(Payload(sections));
        var error = Assert.Throws<InvalidDataException>(() => drawing.ReadSize());
        Assert.Equal((long)drawing.Sections[11].GetRow(0).Offset + 121, error.Data["Offset"]);
    }

    [Theory]
    [InlineData(16, 16)]
    [InlineData(76, 76)]
    [InlineData(80, 80)]
    [InlineData(84, 84)]
    [InlineData(88, 88)]
    [InlineData(96, 96)]
    public void RejectsInvalidHeaderAndRowFlagsAtTheSourceOffset(int changed, long expectedOffset)
    {
        byte[] payload = BasicPayload();
        payload[changed] = changed == 80 ? (byte)0 : (byte)0xFF;
        var error = Assert.Throws<InvalidDataException>(() => Open(payload));
        Assert.Equal(expectedOffset, error.Data["Offset"]);
    }

    [Theory]
    [InlineData(75, 0)]
    [InlineData(76, 76)]
    [InlineData(91, 88)]
    [InlineData(140, 96)]
    [InlineData(141, 141)]
    public void RejectsTruncatedHeaderDescriptorsTrailerAndTerminator(int length, long expectedOffset)
    {
        var error = Assert.Throws<InvalidDataException>(() => Open(BasicPayload()[..length]));
        Assert.Equal(expectedOffset, error.Data["Offset"]);
    }

    [Fact]
    public void RejectsVersionsWithoutAConfirmedSectionLayout()
    {
        byte[] payload = BasicPayload();
        payload[8] = (byte)'8';
        Assert.Throws<NotSupportedException>(() => Open(payload));
    }

    [Fact]
    public void JoinsTextChainsAcrossRowsWithGuidTrailers()
    {
        byte[][] sections = Enumerable.Range(0, 20).Select(_ => Section(1, [1])).ToArray();
        byte[] fragment = Ascii(new string('x', 27));
        sections[19] = Section(45, [1], Row(TextBody(8, 0, uint.MaxValue, Ascii("end"))),
            Row(TextBody(7, 8, 9, fragment)));
        var drawing = Open(Payload(sections));

        var text = drawing.ReadTextSection();
        Assert.Equal((long)drawing.Sections[19].Offset, text.Offset);
        Assert.Equal(2, text.RowCount);
        var chain = Assert.Single(text.Chains);
        Assert.Equal([7u, 8u], chain.RowIds);
        Assert.Equal(Concat(fragment, Ascii("end")), chain.Text.ToArray());
    }

    [Fact]
    public void ReadsViewGeometryAndLinksWithTheirOriginalOffsets()
    {
        byte[][] sections = Enumerable.Range(0, 48).Select(_ => Section(1, [1])).ToArray();
        byte[] reference = ViewBody(664, 259, 81, 6);
        FirstGuid.ToByteArray(bigEndian: true).CopyTo(reference, 16);
        sections[5] = Section(664, [1], Row(reference));

        byte[] view = ViewBody(4740, 260, 12, 6);
        WriteViewDouble(view, 49, 10);
        WriteViewDouble(view, 73, 11);
        WriteViewDouble(view, 105, 1);
        WriteViewDouble(view, 129, 60);
        WriteViewDouble(view, 145, 30);
        WriteViewDouble(view, 353, 150);
        WriteViewDouble(view, 361, 45);
        WriteViewDouble(view, 385, 10);
        WriteViewDouble(view, 409, 4);
        FirstGuid.ToByteArray(bigEndian: true).CopyTo(view, 24);
        BinaryPrimitives.WriteUInt32LittleEndian(view.AsSpan(2792), 41);
        byte[] related = ViewBody(4740, 260, 13, 7);
        WriteViewDouble(related, 385, 20);
        sections[6] = Section(4740, [1], Row(view), Row(related));

        byte[] mark = ViewBody(584, 264, 91, 6);
        BinaryPrimitives.WriteUInt32LittleEndian(mark.AsSpan(408), 41);
        sections[8] = Section(584, [1], Row(mark));
        byte[] shortening = ViewBody(32, 72, 6, 17);
        WriteViewDouble(shortening, 17, 20);
        WriteViewDouble(shortening, 25, 30);
        sections[10] = Section(32, [1], Row(shortening));
        sections[19] = Section(45, [1], Row(TextBody(41, 0, 8, Ascii("<view/>"))));
        byte[] index = ViewBody(24, 259, 81, 6);
        BinaryPrimitives.WriteUInt32LittleEndian(index.AsSpan(12), 91);
        sections[27] = Section(24, [1], Row(index), Row(ViewBody(24, 264, 91, 6)));
        byte[] tail = Enumerable.Repeat((byte)0xA5, 40).ToArray();
        sections[47] = Section(60, [1], Row(Concat(Le32(82), Le32(6), Le32(7), Le32(4), Le32(2), tail)));

        var drawing = Open(Payload(sections));
        Assert.Equal(new DrawingModelObjectReference(drawing.Sections[5].GetRow(0).Offset, 81, 6, FirstGuid),
            Assert.Single(drawing.ReadModelObjectReferences()));
        Assert.Equal(
            [new DrawingObjectIndexEntry(drawing.Sections[27].GetRow(0).Offset, 259, 81, 6, 91),
             new DrawingObjectIndexEntry(drawing.Sections[27].GetRow(1).Offset, 264, 91, 6, 0)],
            drawing.ReadObjectIndex());
        var geometries = drawing.ReadViewGeometry().ToArray();
        Assert.Equal(2, geometries.Length);
        var geometry = geometries[0];
        Assert.Equal(new DrawingView(drawing.Sections[6].GetRow(0).Offset, 12, 6), geometry.View);
        Assert.Equal(new DrawingPoint3D(10, 0, 0), geometry.FirstCoordinateSystem?.Origin);
        Assert.Null(geometry.SecondCoordinateSystem);
        Assert.Equal(new DrawingPlanarBounds(0, 60, 0, 30), geometry.FirstPlanarBounds);
        Assert.Equal(new DrawingPoint2D(150, 45), geometry.PaperOrigin);
        Assert.Equal(10, geometry.StoredScale);
        Assert.Equal(4, geometry.StoredShorteningGap);
        Assert.Equal(FirstGuid, geometry.ModelObjectGuid);
        Assert.Null(geometries[1].ModelObjectGuid);
        var text = Assert.Single(drawing.ReadTextSection().Chains);
        Assert.Equal(new DrawingViewLabelLink(geometry.View, 2793, text.HeadId), Assert.Single(drawing.ReadViewLabelLinks()));
        var markLinks = drawing.ReadMarkTextLinks().ToArray();
        Assert.Equal(5, markLinks.Length);
        Assert.Equal(new DrawingMarkTextLink(drawing.Sections[8].GetRow(0).Offset, 409, 91, 6, text.HeadId), markLinks[0]);
        Assert.Equal(new DrawingViewShorteningInterval(drawing.Sections[10].GetRow(0).Offset, 72, 6, 17, 0, 20, 30),
            Assert.Single(drawing.ReadViewShorteningIntervals()));
        var placement = Assert.Single(drawing.ReadViewPlacementLinks());
        Assert.Equal(6u, placement.ViewNumber);
        Assert.Equal(7u, placement.RelatedViewNumber);
        Assert.Equal(DrawingViewPlacementDirection.NegativeX, placement.Direction);
        Assert.Equal(tail, placement.RawTail.ToArray());
    }

    [Fact]
    public void ReportsTheFileOffsetOfAnInvalidViewScale()
    {
        byte[][] sections = Enumerable.Range(0, 7).Select(_ => Section(1, [1])).ToArray();
        sections[6] = Section(4740, [1], Row(ViewBody(4740, 260, 12, 6)));
        var drawing = Open(Payload(sections));
        var error = Assert.Throws<InvalidDataException>(() => drawing.ReadViewGeometry().ToArray());
        Assert.Equal((long)drawing.Sections[6].GetRow(0).Offset + 385, error.Data["Offset"]);
    }

    [Fact]
    public void ReadsLinkedPropertiesAndViewPresetsWithTheSelectedEncoding()
    {
        byte[] payload = PropertyPayload(7);
        using var input = new MemoryStream(Gzip(payload));
        var drawing = Assert.IsType<DrawingDatabaseDocument>(
            TdbFile.Open(input, options: new TdbReadOptions { TextEncoding = Encoding.Latin1 }));

        var number = Assert.Single(drawing.ReadNumericProperties());
        Assert.Equal(new DrawingNumericProperty(drawing.Sections[21].GetRow(0).Offset, 4, 0, "gr_next_object_id", 48), number);
        Assert.Equal(48u, drawing.ReadNextObjectId());
        Assert.Equal(new DrawingPropertyLink(drawing.Sections[20].GetRow(0).Offset, 5, number.Id, 0),
            Assert.Single(drawing.ReadNumericPropertyLinks()));

        var text = Assert.Single(drawing.ReadTextProperties());
        Assert.Equal(new DrawingTextProperty(drawing.Sections[23].GetRow(0).Offset, 7, "gr_cl_view_prop", " vue é "), text);
        var link = Assert.Single(drawing.ReadTextPropertyLinks());
        Assert.Equal(new DrawingPropertyLink(drawing.Sections[22].GetRow(0).Offset, 8, text.Id, 6), link);
        Assert.Equal(new DrawingViewPropertyPreset(Assert.Single(drawing.ReadViews()), link, text.Value),
            Assert.Single(drawing.ReadViewPropertyPresets()));
    }

    [Fact]
    public void ReportsTheFileOffsetOfAnUnresolvedPropertyLink()
    {
        using var input = new MemoryStream(Gzip(PropertyPayload(99)));
        var drawing = Assert.IsType<DrawingDatabaseDocument>(
            TdbFile.Open(input, options: new TdbReadOptions { TextEncoding = Encoding.Latin1 }));
        var error = Assert.Throws<InvalidDataException>(() => drawing.ReadViewPropertyPresets().ToArray());
        Assert.Equal((long)drawing.Sections[22].GetRow(0).Offset + 5, error.Data["Offset"]);
    }

    [Fact]
    public void ReadsTheStoredAssociationsAndLabelCoordinates()
    {
        byte[][] sections = Enumerable.Range(0, 39).Select(_ => Section(1, [1])).ToArray();
        sections[18] = Section(32, [1],
            Row(AssociationBody(21, 264, 0, FirstGuid, 72)),
            Row(AssociationBody(22, 100010, 74, SecondGuid, 0)),
            Row(AssociationBody(23, 311, 72, Guid.Empty, 81)));
        sections[30] = Section(72, [1],
            Row(Concat(Le32(27), Le32(72), Le32(1),
                LabelReference(FirstGuid, 33), LabelReference(SecondGuid, 34), new byte[20])),
            Row(Concat(Le32(28), Le32(74), Le32(2),
                LabelReference(FirstGuid, 33), LabelReference(SecondGuid, 34), LabelReference(FirstGuid, 35))));
        byte[] position = ViewBody(120, 0, 81, 0);
        WriteViewDouble(position, 25, 10);
        WriteViewDouble(position, 33, -12);
        WriteViewDouble(position, 41, 13);
        WriteViewDouble(position, 49, 14);
        BinaryPrimitives.WriteUInt32LittleEndian(position.AsSpan(60), 6);
        sections[34] = Section(120, [1], Row(position));
        byte[] plane = ViewBody(56, 91, 72, 33);
        WriteViewDouble(plane, 17, 15);
        WriteViewDouble(plane, 25, 16);
        WriteViewDouble(plane, 33, 17);
        WriteViewDouble(plane, 41, -18);
        sections[38] = Section(56, [1], Row(plane));

        var drawing = Open(Payload(sections));
        var associations = drawing.Sections[18];
        Assert.Equal(
            [new DrawingModelObjectAssociation(associations.GetRow(0).Offset, 21, 264, 72, FirstGuid),
             new DrawingModelObjectAssociation(associations.GetRow(1).Offset, 22, 100010, 74, SecondGuid)],
            drawing.ReadModelObjectAssociations());
        Assert.Equal(new DrawingMarkPositionLink(associations.GetRow(2).Offset, 23, 72, 81),
            Assert.Single(drawing.ReadMarkPositionLinks()));
        Assert.Equal(new DrawingMarkPosition(drawing.Sections[34].GetRow(0).Offset, 81, 10, -12, 13, 14, 6),
            Assert.Single(drawing.ReadMarkPositions()));

        var labels = drawing.Sections[30];
        var first = new DrawingModelObjectLabelReference(FirstGuid, 33);
        var second = new DrawingModelObjectLabelReference(SecondGuid, 34);
        Assert.Equal(
            [new DrawingModelObjectLabelLink(labels.GetRow(0).Offset, 27, 72, 1, first, second, null),
             new DrawingModelObjectLabelLink(labels.GetRow(1).Offset, 28, 74, 2, first, second,
                 new DrawingModelObjectLabelReference(FirstGuid, 35))],
            drawing.ReadModelObjectLabelLinks());
        Assert.Equal(new DrawingPlaneLabelReference(drawing.Sections[38].GetRow(0).Offset, 91, 72, 33,
            new DrawingPoint2D(15, 16), new DrawingPoint2D(17, -18)), Assert.Single(drawing.ReadPlaneLabelReferences()));
    }

    [Fact]
    public void ReportsTheFileOffsetOfAnInvalidPlaneLabelCoordinate()
    {
        byte[][] sections = Enumerable.Range(0, 39).Select(_ => Section(1, [1])).ToArray();
        byte[] plane = ViewBody(56, 91, 72, 33);
        WriteViewDouble(plane, 17, double.NaN);
        sections[38] = Section(56, [1], Row(plane));
        var drawing = Open(Payload(sections));
        var error = Assert.Throws<InvalidDataException>(() => drawing.ReadPlaneLabelReferences().ToArray());
        Assert.Equal((long)drawing.Sections[38].GetRow(0).Offset + 17, error.Data["Offset"]);
    }

    [Fact]
    public void ReadsDimensionsAndPreservesTheirReferenceTablesAndTrailers()
    {
        byte[][] sections = Enumerable.Range(0, 38).Select(_ => Section(1, [1])).ToArray();
        byte[] dimension = ViewBody(1496, 256, 61, 6);
        BinaryPrimitives.WriteUInt32LittleEndian(dimension.AsSpan(12), 62);
        WriteViewDouble(dimension, 25, 3);
        WriteViewDouble(dimension, 33, 4);
        WriteViewDouble(dimension, 49, 8);
        WriteViewDouble(dimension, 57, 4);
        WriteViewDouble(dimension, 121, -2);
        WriteViewDouble(dimension, 177, 1);
        WriteViewDouble(dimension, 193, -2.5);
        sections[3] = Section(1496, [1], Row(dimension));
        sections[4] = Section(144, [1], Row(ViewBody(144, 257, 62, 6)));
        byte[] view = ViewBody(4740, 260, 12, 6);
        WriteViewDouble(view, 385, 10);
        sections[6] = Section(4740, [1], Row(view));
        sections[29] = Section(28, [1], Row(Concat(Le32(63), Le32(62), Le32(61), FirstGuid.ToByteArray(bigEndian: true))));
        byte[] fullTail = Enumerable.Repeat((byte)0xA1, 20).ToArray();
        sections[31] = Section(48, [1], Row(Concat(Le32(64), Le32(61), Le32(7), FirstGuid.ToByteArray(bigEndian: true), fullTail)));
        byte[] compactTail = [1, 2, 3, 4];
        sections[32] = Section(32, [1], Row(Concat(Le32(65), Le32(61), Le32(8), SecondGuid.ToByteArray(bigEndian: true), compactTail)));
        byte[] setTail = Enumerable.Repeat((byte)0xB2, 16).ToArray();
        sections[37] = Section(40, [1], Row(Concat(Le32(66), Le32(62), SecondGuid.ToByteArray(bigEndian: true), setTail)));

        var drawing = Open(Payload(sections));
        var parsed = Assert.Single(drawing.ReadDimensions());
        Assert.Equal(new DrawingDimension(drawing.Sections[3].GetRow(0).Offset, 61, 6, 62,
            new DrawingPoint3D(3, 4, 0), new DrawingPoint3D(8, 4, 0), new DrawingPoint3D(0, 1, 0), 0, 0)
        {
            StoredSetReferencePoint = new DrawingPoint3D(-2, 0, 0),
            PaperLineOffset = -2.5,
        }, parsed);
        Assert.Equal(new DrawingPoint3D(3, -21, 0), parsed.GetLinePoint(Assert.Single(drawing.ReadViewGeometry())));
        Assert.Equal(new DrawingDimensionSet(drawing.Sections[4].GetRow(0).Offset, 62, 6),
            Assert.Single(drawing.ReadDimensionSets()));
        Assert.Equal(new DrawingDimensionModelObjectLink(drawing.Sections[29].GetRow(0).Offset, 63, 62, 61, FirstGuid),
            Assert.Single(drawing.ReadDimensionModelObjectLinks()));

        var references = drawing.ReadDimensionObjectReferences().ToArray();
        Assert.Equal(new[] { 31, 32 }, references.Select(reference => reference.SectionOrdinal));
        Assert.Equal(new[] { drawing.Sections[31].Offset + 16L, drawing.Sections[32].Offset + 16L },
            references.Select(reference => reference.Offset));
        Assert.Equal(new[] { FirstGuid, SecondGuid }, references.Select(reference => reference.ModelObjectGuid));
        Assert.Equal(fullTail, references[0].RawTail.ToArray());
        Assert.Equal(compactTail, references[1].RawTail.ToArray());

        var setReference = Assert.Single(drawing.ReadDimensionSetObjectReferences());
        Assert.Equal(62u, setReference.DimensionSetId);
        Assert.Equal(SecondGuid, setReference.ModelObjectGuid);
        Assert.Equal(setTail, setReference.RawTail.ToArray());
    }

    [Fact]
    public void ReportsTheFileOffsetOfAnInvalidDimensionLineOffset()
    {
        byte[][] sections = Enumerable.Range(0, 4).Select(_ => Section(1, [1])).ToArray();
        byte[] dimension = ViewBody(1496, 256, 61, 6);
        WriteViewDouble(dimension, 193, double.PositiveInfinity);
        sections[3] = Section(1496, [1], Row(dimension));
        var drawing = Open(Payload(sections));
        var error = Assert.Throws<InvalidDataException>(() => drawing.ReadDimensions().ToArray());
        Assert.Equal((long)drawing.Sections[3].GetRow(0).Offset + 193, error.Data["Offset"]);
    }

    [Fact]
    public void ReadsGridLinesAndSectionMarksWithTheirStoredLinks()
    {
        byte[][] sections = Enumerable.Range(0, 26).Select(_ => Section(1, [1])).ToArray();
        sections[6] = Section(4740, [1], Row(ViewBody(4740, 260, 12, 6)),
            Row(ViewBody(4740, 260, 13, 7)));
        byte[] mark = ViewBody(964, 273, 17, 6);
        WriteViewDouble(mark, 17, 2);
        WriteViewDouble(mark, 49, 3);
        BinaryPrimitives.WriteUInt32LittleEndian(mark.AsSpan(248), 7);
        BinaryPrimitives.WriteUInt32LittleEndian(mark.AsSpan(400), 33);
        sections[12] = Section(964, [1], Row(mark));
        byte[] grid = ViewBody(240, 275, 18, 6);
        FirstGuid.ToByteArray(bigEndian: true).CopyTo(grid, 156);
        sections[13] = Section(240, [1], Row(grid));
        sections[19] = Section(45, [1], Row(TextBody(33, 0, 8, Ascii("A"))));
        byte[] line = ViewBody(296, 302, 19, 6);
        BinaryPrimitives.WriteUInt32LittleEndian(line.AsSpan(12), 18);
        BinaryPrimitives.WriteUInt32LittleEndian(line.AsSpan(64), 4);
        BinaryPrimitives.WriteUInt32LittleEndian(line.AsSpan(68), 5);
        BinaryPrimitives.WriteUInt32LittleEndian(line.AsSpan(92), 33);
        SecondGuid.ToByteArray(bigEndian: true).CopyTo(line, 176);
        WriteViewDouble(line, 209, 6);
        WriteViewDouble(line, 217, 7);
        WriteViewDouble(line, 225, 8);
        WriteViewDouble(line, 233, 9);
        WriteViewDouble(line, 241, 10);
        WriteViewDouble(line, 249, 11);
        sections[25] = Section(296, [1], Row(line));

        var drawing = Open(Payload(sections));
        Assert.Equal(new DrawingSectionMark(drawing.Sections[12].GetRow(0).Offset, 17, 6, 0,
            new DrawingPoint3D(2, 0, 0), new DrawingPoint3D(0, 3, 0), 33, 0, 0, 0)
        {
            SectionViewNumber = 7,
        }, Assert.Single(drawing.ReadSectionMarks()));
        Assert.Equal(new DrawingGrid(drawing.Sections[13].GetRow(0).Offset, 18, 6, FirstGuid, 0),
            Assert.Single(drawing.ReadGrids()));
        Assert.Equal(new DrawingGridLine(drawing.Sections[25].GetRow(0).Offset, 19, 6, 18, SecondGuid, 33, 0)
        {
            LineTypeCode = 4,
            ColorCode = 5,
            Field209 = new DrawingPoint3D(6, 7, 10),
            Field225 = new DrawingPoint3D(8, 9, 11),
        }, Assert.Single(drawing.ReadGridLines()));
        Assert.Equal(33u, Assert.Single(drawing.ReadTextSection().Chains).HeadId);
        Assert.Equal([6u, 7u], drawing.ReadViews().Select(view => view.Number));
    }

    [Fact]
    public void ReportsTheFileOffsetOfAnInvalidGridLineZCoordinate()
    {
        byte[][] sections = Enumerable.Range(0, 26).Select(_ => Section(1, [1])).ToArray();
        byte[] line = ViewBody(296, 302, 19, 6);
        WriteViewDouble(line, 249, double.NaN);
        sections[25] = Section(296, [1], Row(line));
        var drawing = Open(Payload(sections));
        var error = Assert.Throws<InvalidDataException>(() => drawing.ReadGridLines().ToArray());
        Assert.Equal((long)drawing.Sections[25].GetRow(0).Offset + 249, error.Data["Offset"]);
    }

    private static byte[] AssociationBody(uint id, uint code, uint field9, Guid guid, uint field29) =>
        Concat(Le32(id), Le32(code), Le32(field9), guid.ToByteArray(bigEndian: true), Le32(field29));

    private static byte[] LabelReference(Guid guid, uint head) =>
        Concat(guid.ToByteArray(bigEndian: true), Le32(head));

    private static byte[] PropertyPayload(uint target)
    {
        byte[][] sections = Enumerable.Range(0, 24).Select(_ => Section(1, [1])).ToArray();
        sections[6] = Section(4740, [1], Row(ViewBody(4740, 260, 12, 6)));
        sections[20] = Section(12, [1], Row(Concat(Le32(5), Le32(4), Le32(0))));
        sections[21] = Section(37, [1], Row(Concat(Le32(4), Le32(0), Le64(BitConverter.DoubleToUInt64Bits(48)),
            PropertyField(Ascii("gr_next_object_id"), 21))));
        sections[22] = Section(12, [1], Row(Concat(Le32(8), Le32(target), Le32(6))));
        sections[23] = Section(110, [1], Row(Concat(Le32(7), Le32(2), PropertyField(Ascii("gr_cl_view_prop"), 21),
            PropertyField(Encoding.Latin1.GetBytes(" vue é "), 81))));
        return Payload(sections);
    }

    private static byte[] PropertyField(byte[] value, int width) =>
        Concat(value, new byte[width - value.Length]);

    internal static byte[] BasicPayload() =>
        Payload(Section(4, [1, 0], Row(Le32(21)), Row(Le32(22))), Section(7, [1]));

    private static byte[] Payload(params byte[][] sections) =>
        Concat(Ascii("Xsteel# 9.52"), Le32(1), Le32(0xDBCEC0BCu), new byte[56], Concat(sections));

    private static byte[] Section(int width, uint[] descriptors, params byte[][] rows) =>
        Concat(Le32(0xDBCEC066u), Le32(width), Le32(descriptors.Length),
            Concat(descriptors.Select(value => Le32(value)).ToArray()), Concat(rows), [0]);

    private static byte[] Row(byte[] body) =>
        Concat([4], body, Le32(17), FirstGuid.ToByteArray(), Le32(29), SecondGuid.ToByteArray());

    private static byte[] TextBody(uint id, uint next, uint tag, byte[] content) =>
        Concat(Le32(id), Le32(next), Le32(tag), Le32(0), content, new byte[29 - content.Length]);

    private static byte[] ViewBody(int width, uint first, uint second, uint third) =>
        Concat(Le32(first), Le32(second), Le32(third), new byte[width - 12]);

    private static void WriteViewDouble(byte[] body, int rowOffset, double value) =>
        BinaryPrimitives.WriteDoubleLittleEndian(body.AsSpan(rowOffset - 1), value);

    private static byte[] SizeBody(int length, uint type, int sizeOffset, double width, double height)
    {
        var body = new byte[length];
        BinaryPrimitives.WriteUInt32LittleEndian(body, type);
        BinaryPrimitives.WriteDoubleLittleEndian(body.AsSpan(sizeOffset), width);
        BinaryPrimitives.WriteDoubleLittleEndian(body.AsSpan(sizeOffset + sizeof(double)), height);
        return body;
    }

    private static DrawingDatabaseDocument Open(byte[] payload) =>
        Assert.IsType<DrawingDatabaseDocument>(TdbFile.Open(new MemoryStream(Gzip(payload))));
}
