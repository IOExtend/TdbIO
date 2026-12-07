using System.Text;
using System.Text.Json;
using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public sealed class DrawingSnapshotTests
{
    [Fact]
    public void WritesNativeJsonWithViewOrderCommandsAndRawRecords()
    {
        byte[] header = ViewHeader(121, 101, 4, 8, 20, 2);
        byte[] first = GraphicObject(42, 10, Concat([2], new byte[7], [9], Coordinates(1, 2),
            [2], Coordinates(1, 2, 3, 4)));
        byte[] second = GraphicObject(42, 10, new byte[8]);
        var snapshot = Open(SnapshotWithViews(0x78, header, first, second, ViewHeader(121, 101, 4, 90, 1, 0)));

        using var stream = new MemoryStream();
        snapshot.WriteJson(stream, indented: true);
        Assert.True(stream.CanWrite);
        string json = Encoding.UTF8.GetString(stream.ToArray());
        Assert.Equal(snapshot.ToJson(indented: true), json);
        Assert.Contains("\n", json);
        using var output = JsonDocument.Parse(json);
        var root = output.RootElement;
        Assert.Equal("DrawingSnapshot", root.GetProperty("kind").GetString());
        Assert.Equal("Test sheet", root.GetProperty("title").GetString());
        Assert.Equal(0x78, root.GetProperty("layout").GetInt32());
        Assert.Equal(620.5, root.GetProperty("size").GetProperty("width").GetDouble());
        var views = root.GetProperty("views");
        Assert.Equal(2, views.GetArrayLength());
        Assert.Empty(views[1].GetProperty("objects").EnumerateArray());
        var objects = views[0].GetProperty("objects");
        Assert.Equal([42, 42], objects.EnumerateArray().Select(item => item.GetProperty("id").GetInt32()));
        Assert.Equal(first, objects[0].GetProperty("record").GetBytesFromBase64());
        Assert.Equal(second, objects[1].GetProperty("record").GetBytesFromBase64());
        Assert.Equal(["Point", "Lines"], objects[0].GetProperty("commands").EnumerateArray()
            .Select(command => command.GetProperty("kind").GetString()));
        Assert.Equal(1, objects[0].GetProperty("points")[0].GetProperty("x").GetDouble());

        using var embedded = new MemoryStream();
        using (var writer = new Utf8JsonWriter(embedded))
        {
            writer.WriteStartArray();
            snapshot.WriteJson(writer);
            writer.WriteEndArray();
        }
        using var array = JsonDocument.Parse(embedded.ToArray());
        Assert.Equal("Test sheet", array.RootElement[0].GetProperty("title").GetString());
    }

    [Fact]
    public void JsonRejectsAPlacementWhoseDerivedScaleOverflows()
    {
        byte[] hatchHeader = new byte[97];
        Coordinates(double.MaxValue, double.MaxValue, 0, 2).CopyTo(hatchHeader, 8);
        byte[] style = Concat([1, 0, 0, 0, 1, 1, 0, 0, 0, 1], hatchHeader, new byte[41]);
        byte[] record = GraphicObject(42, 10, Concat([1], style, [12, 10, 0]));
        var snapshot = Open(SnapshotWithViews(0x78, ViewHeader(121, 101, 4, 8, 20, 1), record));

        var error = Assert.Throws<InvalidDataException>(() => snapshot.ToJson());
        Assert.Equal(285L, error.Data["Offset"]);
    }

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

        double? gap = marker == 0x78 ? 0 : null;
        Assert.Equal(
            [new DrawingSnapshotViewHeader(144, 0, new(14, -8), 1, 0, 144 + length) { StoredShorteningGap = gap },
             new DrawingSnapshotViewHeader(144 + length, -37, new(14, -8), 40, 513, 144 + 2 * length) { StoredShorteningGap = gap }],
            snapshot.ReadLeadingViewHeaders());
    }

    [Theory]
    [InlineData(0x71, 95, 85, 2, 13)]
    [InlineData(0x74, 113, 93, 4, 13)]
    [InlineData(0x76, 113, 93, 4, 13)]
    [InlineData(0x78, 121, 101, 4, 21)]
    public void ReadsViewCoordinateSystemWithItsStoredAxisLengths(int marker, int length, int scaleOffset,
        int countWidth, int frameOffset)
    {
        byte[] view = ViewHeader(length, scaleOffset, countWidth, 8, 20, 0);
        Coordinates(3.25, 4, -5, 4.25, 4, -5, 3.25, 4, 995).CopyTo(view, frameOffset);
        if (marker != 0x71)
            Le64(BitConverter.DoubleToUInt64Bits(12.5)).CopyTo(view, scaleOffset + sizeof(double));
        var snapshot = Open(SnapshotWithViews(marker, view));
        var header = Assert.Single(snapshot.ReadGraphicViews()).Header;
        Assert.Equal(new DrawingPoint2D(14, -8), header.PaperOrigin);
        Assert.Equal(new DrawingViewCoordinateSystem(new(3.25, 4, -5), new(4.25, 4, -5), new(3.25, 4, 995)),
            header.CoordinateSystem);
        Assert.Equal(new DrawingPoint2D(16, -11), header.ToPaperPoint(new(2, -3)));
        Assert.Equal(new DrawingPoint3D(43.25, 4, -65), header.ToModelPlanePoint(new(2, -3)));
        Assert.Equal(marker == 0x78 ? 12.5 : (double?)null, header.StoredShorteningGap);

        using var json = JsonDocument.Parse(snapshot.ToJson());
        var jsonHeader = json.RootElement.GetProperty("views")[0].GetProperty("header");
        Assert.Equal(-8, jsonHeader.GetProperty("paperOrigin").GetProperty("y").GetDouble());
        Assert.Equal(995, jsonHeader.GetProperty("coordinateSystem").GetProperty("yAxisPoint").GetProperty("z").GetDouble());
        Assert.Equal(marker == 0x78, jsonHeader.TryGetProperty("storedShorteningGap", out var gap));
        if (marker == 0x78) Assert.Equal(12.5, gap.GetDouble());
    }

    [Fact]
    public void ReadsACompleteEmptyViewAtTheEndOfTheSnapshot()
    {
        byte[] bytes = SnapshotWithViews(0x78, ViewHeader(121, 101, 4, 0, 1, 0));
        var header = Assert.Single(Open(bytes).ReadLeadingViewHeaders());
        Assert.Equal(0u, header.StoredObjectCount);
        Assert.Null(header.CoordinateSystem);
        Assert.Null(header.ToModelPlanePoint(new(1, 1)));
        Assert.Equal(new DrawingPoint2D(15, -7), header.ToPaperPoint(new(1, 1)));
    }

    [Fact]
    public void ModelPlaneProjectionUsesTheStoredDirectionsAndTheirSigns()
    {
        byte[] view = ViewHeader(121, 101, 4, 8, 5, 0);
        Coordinates(7, 8, 9, 4, 12, 9, 7, 8, -991).CopyTo(view, 21);
        var header = Assert.Single(Open(SnapshotWithViews(0x78, view)).ReadLeadingViewHeaders());

        Assert.Equal(new DrawingPoint3D(1, 16, -6), header.ToModelPlanePoint(new(2, 3)));
        Assert.Throws<InvalidOperationException>(() => header.ToModelPlanePoint(new(double.MaxValue, 0)));
        Assert.Throws<InvalidOperationException>(() => header.ToPaperPoint(new(double.NaN, 0)));
    }

    [Theory]
    [InlineData(3.25, 4, -5)]
    [InlineData(4.25, 4, -5)]
    public void RejectsADegenerateViewPlaneDuringProjection(double yX, double yY, double yZ)
    {
        byte[] view = ViewHeader(121, 101, 4, 8, 20, 0);
        Coordinates(3.25, 4, -5, 4.25, 4, -5, yX, yY, yZ).CopyTo(view, 21);
        var header = Assert.Single(Open(SnapshotWithViews(0x78, view)).ReadLeadingViewHeaders());

        Assert.Throws<InvalidOperationException>(() => header.ToModelPlanePoint(new(1, 1)));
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
    [InlineData(144 + 21 + 8 * 8, double.PositiveInfinity)]
    [InlineData(144 + 101, 0)]
    [InlineData(144 + 109, double.NaN)]
    public void InvalidViewValuesReportTheFieldOffset(int offset, double value)
    {
        byte[] bytes = SnapshotWithViews(0x78, ViewHeader(121, 101, 4, 0, 1, 0));
        Le64(BitConverter.DoubleToUInt64Bits(value)).CopyTo(bytes, offset);
        var error = Assert.Throws<InvalidDataException>(() => Open(bytes).ReadLeadingViewHeaders().ToArray());
        Assert.Equal((long)offset, error.Data["Offset"]);
    }

    [Fact]
    public void InvalidLegacyPaperOriginReportsItsSinglePrecisionFieldOffset()
    {
        byte[] view = ViewHeader(113, 93, 4, 8, 20, 0);
        SingleCoordinates(float.NegativeInfinity).CopyTo(view, 9);
        var snapshot = Open(SnapshotWithViews(0x76, view));
        var error = Assert.Throws<InvalidDataException>(() => snapshot.ReadGraphicViews().ToArray());
        Assert.Equal(153L, error.Data["Offset"]);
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

    [Fact]
    public void ReadsObjectBoundariesAndStraightSegmentsThroughNestedRuns()
    {
        byte[] coloredStyle = [1, 0, 0, 0, 1, 1, 0, 1, 0, 0, 2, 0, 0, 0];
        byte[] line = Coordinates(1, 2, 3, 4);
        byte[] batchedLine = Coordinates(-1, -2, -3, -4);
        byte[] text = Concat([5], new byte[28], [2, (byte)'x', (byte)'y', 0]);
        byte[] batch = Concat([13], Le32(0), [1], coloredStyle, batchedLine);
        byte[] nested = Concat([1], Le32(0), [2], new byte[7], text, batch);
        byte[] item = GraphicObject(-17, 10, Concat([2], coloredStyle, [2], line, nested));
        byte[] emptyItem = GraphicObject(91, 7, new byte[8]);
        byte[] view = ViewHeader(121, 101, 4, -37, 20, 2);
        var snapshot = Open(SnapshotWithViews(0x78, view, item, emptyItem, ViewHeader(121, 101, 4, 5, 1, 0)));

        var objects = snapshot.ReadLeadingViewObjects();
        Assert.Equal(2, objects.Count);
        Assert.Equal(-17, objects[0].Id);
        Assert.Equal((byte)10, objects[0].TypeCode);
        Assert.Equal(265, objects[0].Offset);
        Assert.Equal(item, objects[0].Record.ToArray());
        Assert.Equal([new DrawingLineSegment(new(1, 2), new(3, 4)), new DrawingLineSegment(new(-1, -2), new(-3, -4))],
            objects[0].Lines);
        Assert.Equal(265 + item.Length, objects[1].Offset);
        Assert.Equal(emptyItem, objects[1].Record.ToArray());
        Assert.Empty(objects[1].Lines);
    }

    [Fact]
    public void TruncatedGraphicLineReportsTheMissingCoordinateOffset()
    {
        byte[] item = GraphicObject(31, 10, Concat([1], new byte[7], [2], Coordinates(1, 2, 3)));
        var snapshot = Open(SnapshotWithViews(0x78, ViewHeader(121, 101, 4, 8, 20, 1), item));
        var error = Assert.Throws<InvalidDataException>(() => snapshot.ReadLeadingViewObjects());
        Assert.Equal(265L + item.Length, error.Data["Offset"]);
    }

    [Fact]
    public void UnsupportedGraphicCommandReportsItsTag()
    {
        byte[] item = GraphicObject(31, 10, Concat([1], new byte[7], [0xff]));
        var snapshot = Open(SnapshotWithViews(0x78, ViewHeader(121, 101, 4, 8, 20, 1), item));
        var error = Assert.Throws<NotSupportedException>(() => snapshot.ReadLeadingViewObjects());
        Assert.Contains("0xFF", error.Message);
    }

    [Fact]
    public void GraphicObjectCountMustEndAtAViewBoundary()
    {
        byte[] item = GraphicObject(31, 10, new byte[8]);
        var snapshot = Open(SnapshotWithViews(0x78, ViewHeader(121, 101, 4, 8, 20, 1), item, item));
        var error = Assert.Throws<InvalidDataException>(() => snapshot.ReadLeadingViewObjects());
        Assert.Equal(265L + item.Length, error.Data["Offset"]);
    }

    [Fact]
    public void ReadsLaterViewsWithRepeatedIdsAndAdjacentStyleGroups()
    {
        byte[] empty = ViewHeader(121, 101, 4, 0, 1, 0);
        byte[] sheet = ViewHeader(121, 101, 4, -37, 1, 1);
        byte[] model = ViewHeader(121, 101, 4, 8, 20, 1);
        byte[] item = GraphicObject(31, 10, new byte[8]);
        byte[] emptyGroup = GraphicObject(22, 3, Concat([2], new byte[7]));
        byte[] compactStyle = [0, 0, 0, 0, 1, 0, 0, 2, 0, 0, 0];
        byte[] pattern = Concat([1, 0, 0, 0, 1, 1, 0, 0, 0, 1], new byte[138]);
        byte[] contour = Concat([10, 1, 2], Coordinates(1, 2, 3, 4));
        byte[] cursor = Concat([9], Coordinates(42, 12));
        byte[] symbol = Concat([7], new byte[33], [1, (byte)'x']);
        byte[] coloredGroup = Concat([1], Le32(0), [1], pattern, [11, 2], contour, contour);
        byte[] drawable = GraphicObject(22, 9, Concat([1], compactStyle, coloredGroup, cursor, symbol));
        var snapshot = Open(SnapshotWithViews(0x78, empty, sheet, item, model, emptyGroup, drawable, empty));

        var views = snapshot.ReadGraphicViews().ToArray();
        Assert.Equal([0, -37, 8, 0], views.Select(view => view.Header.Id));
        Assert.Empty(views[0].Objects);
        Assert.Empty(views[3].Objects);
        Assert.Equal(item, Assert.Single(views[1].Objects).Record.ToArray());
        Assert.Equal(1u, views[2].Header.StoredObjectCount);
        Assert.Equal([22, 22], views[2].Objects.Select(record => record.Id));
        Assert.Equal(emptyGroup, views[2].Objects[0].Record.ToArray());
        Assert.Empty(views[2].Objects[0].Lines);
        Assert.Equal(2u, views[2].Objects[0].InitialRun.StoredCommandCount);
        Assert.Empty(views[2].Objects[0].Commands);
        Assert.Equal(drawable, views[2].Objects[1].Record.ToArray());
        Assert.Equal(Enumerable.Repeat(new DrawingLineSegment(new(1, 2), new(3, 4)), 2),
            views[2].Objects[1].Lines);
        Assert.Equal(new DrawingPoint2D(42, 12), Assert.Single(views[2].Objects[1].Points));
    }

    [Fact]
    public void ReadsExtendedPrimitiveBatchCount()
    {
        byte[] line = Coordinates(1, 2, 3, 4);
        byte[] batch = Concat([13], Le32(0), [0xff], Le32(260), new byte[7],
            Concat(Enumerable.Repeat(line, 260).ToArray()));
        byte[] item = GraphicObject(31, 10, Concat([1], new byte[7], batch));
        var snapshot = Open(SnapshotWithViews(0x78, ViewHeader(121, 101, 4, 8, 20, 1), item));

        var record = Assert.Single(snapshot.ReadLeadingViewObjects());
        Assert.Equal(item, record.Record.ToArray());
        Assert.Equal(Enumerable.Repeat(new DrawingLineSegment(new(1, 2), new(3, 4)), 260), record.Lines);
    }

    [Fact]
    public void InvalidContourTagInALaterViewReportsItsOffset()
    {
        byte[] view = ViewHeader(121, 101, 4, 8, 20, 1);
        byte[] sheet = GraphicObject(31, 10, new byte[8]);
        byte[] item = GraphicObject(42, 10, Concat([1], new byte[7], [12, 5]));
        var snapshot = Open(SnapshotWithViews(0x78, view, sheet, view, item));

        var error = Assert.Throws<InvalidDataException>(() => snapshot.ReadGraphicViews().ToArray());
        Assert.Equal(144L + 2 * view.Length + sheet.Length + item.Length - 1, error.Data["Offset"]);
    }

    [Fact]
    public void TruncatedHatchInALaterViewLeavesThePrecedingViewAvailable()
    {
        byte[] view = ViewHeader(121, 101, 4, 8, 20, 1);
        byte[] sheet = GraphicObject(31, 10, new byte[8]);
        byte[] style = Concat([1, 0, 0, 0, 1, 1, 0, 0, 0, 1], new byte[97], new byte[40], [2]);
        byte[] item = GraphicObject(42, 10, Concat([1], style));
        var snapshot = Open(SnapshotWithViews(0x78, view, sheet, view, item));

        using var views = snapshot.ReadGraphicViews().GetEnumerator();
        Assert.True(views.MoveNext());
        Assert.Equal(sheet, Assert.Single(views.Current.Objects).Record.ToArray());
        var error = Assert.Throws<InvalidDataException>(() => views.MoveNext());
        Assert.Equal((long)snapshot.Payload.Length, Assert.IsType<long>(error.Data["Offset"]));
    }

    [Fact]
    public void ReadsCountedHatchFamiliesWithViewTagInDashCount()
    {
        byte[] view = ViewHeader(121, 101, 4, 8, 20, 1);
        byte[] firstFamily = Concat(Coordinates(30, 100, -50, 0, 0), [6], Coordinates(1, -2, 0, -3, 1, -4));
        byte[] secondFamily = Concat(Coordinates(45, 0, 0, 1, 0), [0]);
        byte[] style = Concat([1, 0, 0, 0, 1, 1, 0, 0, 0, 2], new byte[97], firstFamily, secondFamily);
        byte[] item = GraphicObject(42, 10, Concat([2], style, [2], Coordinates(1, 2, 3, 4), [12, 10, 0]));
        var snapshot = Open(SnapshotWithViews(0x78, view, item, view, item));

        var views = snapshot.ReadGraphicViews().ToArray();
        Assert.Equal(2, views.Length);
        Assert.All(views, current =>
        {
            var record = Assert.Single(current.Objects);
            Assert.Equal(item, record.Record.ToArray());
            Assert.Equal(new DrawingLineSegment(new(1, 2), new(3, 4)), Assert.Single(record.Lines));
            Assert.Null(Assert.Single(record.ContourGroups).Hatch);
        });
    }

    [Theory]
    [InlineData(0x71, 95, 85, 2)]
    [InlineData(0x74, 113, 93, 4)]
    [InlineData(0x76, 113, 93, 4)]
    [InlineData(0x78, 121, 101, 4)]
    public void ReadsContourGroupsInOrderAndAttachesTheDirectlyPrecedingHatch(int layout, int headerLength,
        int scaleOffset, int headerCountWidth)
    {
        bool wide = layout == 0x78;
        byte[] Count(byte value) => layout == 0x71 ? [value, 0] : [value];
        byte[] Pair(double ax, double ay, double bx, double by) =>
            wide ? Coordinates(ax, ay, bx, by) : SingleCoordinates((float)ax, (float)ay, (float)bx, (float)by);
        byte[] contour = Concat([10], Count(3), [2], Pair(0, 0, 1, 0), [3], Pair(1, 0, 0, 1),
            SingleCoordinates(0.25f), [2], Pair(0, 1, 0, 0));
        byte[] style = wide ? [1, 0, 0, 0, 1, 1, 0, 0, 0, 2] : [1, 1, 1, 0, 0, 0, 2];
        byte[] hatchHeader = new byte[wide ? 97 : 91];
        hatchHeader[0] = 42;
        hatchHeader[wide ? 4 : 1] = 31;
        int placementOffset = wide ? 8 : 2;
        Coordinates(2, 2, 0, 0.25).CopyTo(hatchHeader, placementOffset);
        Coordinates(6, 10, 0, 90).CopyTo(hatchHeader, placementOffset + 57);
        byte[] first = Concat(Coordinates(30, 10, -4, 0, 1), [3], Coordinates(1, 0, -2));
        byte[] second = Concat(Coordinates(90, 5, -2, 8, 9), [0]);
        byte[] hatched = Concat([1], Le32(0), Count(1), style, hatchHeader, first, second, [12], contour);
        byte[] plain = Concat([11], Count(2), contour, contour);
        byte[] record = GraphicObject(42, 10, Concat(Count(2), new byte[wide ? 7 : 4], hatched, plain));
        byte[] view = ViewHeader(headerLength, scaleOffset, headerCountWidth, 7, 12, 1);
        var snapshot = Open(SnapshotWithViews(layout, view, record));

        var graphic = Assert.Single(snapshot.ReadLeadingViewObjects());
        Assert.Equal(record, graphic.Record.ToArray());
        Assert.Equal(6, graphic.Lines.Count);
        Assert.Equal(3, graphic.Arcs.Count);
        var groups = graphic.ContourGroups;
        Assert.Equal(2, groups.Count);
        Assert.Equal((byte)12, groups[0].Tag);
        var boundary = Assert.Single(groups[0].Contours);
        Assert.Equal(groups[0].Offset + 1, boundary.Offset);
        Assert.Equal([new DrawingSnapshotContourSegment(new(0, 0), new(1, 0), null),
            new(new(1, 0), new(0, 1), 0.25f), new(new(0, 1), new(0, 0), null)], boundary.Segments);
        var hatch = Assert.IsType<DrawingSnapshotHatch>(groups[0].Hatch);
        Assert.Equal(groups[0].Offset - first.Length - second.Length - hatchHeader.Length, hatch.Offset);
        Assert.Equal(hatchHeader, hatch.RawHeader.ToArray());
        Assert.Equal(42u, hatch.ColorCode);
        Assert.Equal(31u, hatch.SecondaryColorCode);
        Assert.Equal(new DrawingSnapshotHatchPlacement(2, 2, 0.25, new(6, 10), 90), hatch.Placement);
        Assert.Equal(0.5, Assert.IsType<double>(hatch.Placement.UniformScale));
        var origin = Assert.IsType<DrawingPoint2D>(hatch.Placement.OriginInView);
        Assert.Equal(-5, origin.X, 12);
        Assert.Equal(3, origin.Y, 12);
        var point = Assert.IsType<DrawingPoint2D>(hatch.Placement.ToViewPoint(new(1, 2)));
        Assert.Equal(-6, point.X, 12);
        Assert.Equal(3.5, point.Y, 12);
        Assert.Equal(2, hatch.Families.Count);
        Assert.Equal(30, hatch.Families[0].AngleDegrees);
        Assert.Equal(new DrawingPoint2D(10, -4), hatch.Families[0].Offset);
        Assert.Equal(new DrawingPoint2D(0, 1), hatch.Families[0].Origin);
        Assert.Equal([1d, 0d, -2d], hatch.Families[0].Dashes);
        Assert.Equal(90, hatch.Families[1].AngleDegrees);
        Assert.Empty(hatch.Families[1].Dashes);
        Assert.Equal((byte)11, groups[1].Tag);
        Assert.Equal(2, groups[1].Contours.Count);
        Assert.Null(groups[1].Hatch);
    }

    [Fact]
    public void UnequalHatchScaleCoefficientsHaveNoUniformProjection()
    {
        var placement = new DrawingSnapshotHatchPlacement(2, 3, 0.25, new(6, 10), 90);

        Assert.Null(placement.UniformScale);
        Assert.Null(placement.OriginInView);
        Assert.Null(placement.ToViewPoint(new(1, 2)));
    }

    [Fact]
    public void NonFiniteHatchScaleReportsItsFieldOffset()
    {
        byte[] header = new byte[97];
        Coordinates(double.NaN).CopyTo(header, 8);
        byte[] style = Concat([1, 0, 0, 0, 1, 1, 0, 0, 0, 1], header);
        byte[] record = GraphicObject(42, 10, Concat([1], style));
        var snapshot = Open(SnapshotWithViews(0x78, ViewHeader(121, 101, 4, 8, 20, 1), record));

        var error = Assert.Throws<InvalidDataException>(() => snapshot.ReadLeadingViewObjects());
        Assert.Equal(265L + 9 + 1 + 10 + 8, error.Data["Offset"]);
    }

    [Theory]
    [InlineData(0x71, 95, 85, 2)]
    [InlineData(0x74, 113, 93, 4)]
    [InlineData(0x76, 113, 93, 4)]
    public void ReadsLegacyGraphicViewsWithSinglePrecisionCoordinates(int layout, int headerLength,
        int scaleOffset, int headerCountWidth)
    {
        byte[] view = ViewHeader(headerLength, scaleOffset, headerCountWidth, 7, 12, 1);
        byte[] runCount = layout == 0x71 ? [4, 0] : [4];
        byte[] batchCount = layout == 0x71 ? [1, 0] : [1];
        byte[] style = [9, 1, 1, 0, 1, 0, 0, 8];
        byte[] line = SingleCoordinates(1.25f, -2.5f, 3, 4);
        byte[] batchLine = SingleCoordinates(-7, -8.5f, 9, 10);
        byte[] resource = Concat([14], SingleCoordinates(3, 2, 1, 0), [3, 2, 4, 6]);
        byte[] batch = Concat([13], Le32(0), batchCount, new byte[4], batchLine);
        byte[] arc = Concat([3], line, SingleCoordinates(0.5f));
        byte[] item = GraphicObject(42, 10, Concat(runCount, style, [2], line, resource, batch, arc));
        byte[] laterRecord = GraphicObject(43, 7, Concat(batchCount, [0, 1, 0, 0, 4], [2], line));
        var snapshot = Open(SnapshotWithViews(layout, view, item, view, laterRecord, laterRecord));

        var leading = Assert.Single(snapshot.ReadLeadingViewObjects());
        Assert.Equal(item, leading.Record.ToArray());
        Assert.Equal([new DrawingLineSegment(new(1.25, -2.5), new(3, 4)), new DrawingLineSegment(new(-7, -8.5), new(9, 10))],
            leading.Lines);
        Assert.Equal(new DrawingArcSegment(new(1.25, -2.5), new(3, 4), 0.5f), Assert.Single(leading.Arcs));
        var views = snapshot.ReadGraphicViews().ToArray();
        Assert.Equal(2, views.Length);
        Assert.Equal(144L + headerLength + item.Length, views[1].Header.Offset);
        Assert.Equal([43, 43], views[1].Objects.Select(record => record.Id));
        Assert.All(views[1].Objects, record =>
        {
            Assert.Equal(laterRecord, record.Record.ToArray());
            Assert.Equal(new DrawingLineSegment(new(1.25, -2.5), new(3, 4)), Assert.Single(record.Lines));
            Assert.Empty(record.Arcs);
        });
    }

    [Fact]
    public void ReadsArcsFromBothDirectCommandsAndContours()
    {
        float quarterArcRatio = (float)(-Math.Tan(Math.PI / 8) / 2);
        byte[] arc = Concat([3], Coordinates(1, 2, 3, 4), SingleCoordinates(quarterArcRatio));
        byte[] contour = Concat([12, 10, 1, 3], Coordinates(3, 4, 5, 6), SingleCoordinates(0.5f));
        byte[] record = GraphicObject(42, 10, Concat([2], new byte[7], arc, contour));
        byte[] emptyRecord = GraphicObject(43, 10, new byte[8]);
        byte[] view = ViewHeader(121, 101, 4, 8, 20, 2);
        var snapshot = Open(SnapshotWithViews(0x78, view, record, emptyRecord));

        var records = Assert.Single(snapshot.ReadGraphicViews()).Objects;
        Assert.Equal(record, records[0].Record.ToArray());
        Assert.Empty(records[0].Lines);
        var arcs = records[0].Arcs;
        Assert.Equal([new DrawingArcSegment(new(1, 2), new(3, 4), quarterArcRatio),
            new DrawingArcSegment(new(3, 4), new(5, 6), 0.5f)], arcs);
        Assert.Equal(-Math.PI / 2, arcs[0].SweepRadians, 7);
        Assert.Equal(Math.PI, arcs[1].SweepRadians);
        Assert.Empty(records[1].Arcs);
        Assert.Empty(default(DrawingSnapshotGraphicObject).Arcs);
    }

    [Fact]
    public void NonFiniteArcRatioReportsTheParameterOffset()
    {
        byte[] arc = Concat([3], Coordinates(1, 2, 3, 4), SingleCoordinates(float.NaN));
        byte[] record = GraphicObject(42, 10, Concat([1], new byte[7], arc));
        var snapshot = Open(SnapshotWithViews(0x78, ViewHeader(121, 101, 4, 8, 20, 1), record));

        var error = Assert.Throws<InvalidDataException>(() => snapshot.ReadLeadingViewObjects());
        Assert.Equal(265L + record.Length - sizeof(float), error.Data["Offset"]);
    }

    [Theory]
    [InlineData(0x71, 95, 85, 2)]
    [InlineData(0x74, 113, 93, 4)]
    [InlineData(0x76, 113, 93, 4)]
    [InlineData(0x78, 121, 101, 4)]
    public void ReadsCircleAndPointCommandsWithTheLayoutCoordinateWidth(int layout, int headerLength,
        int scaleOffset, int headerCountWidth)
    {
        bool wide = layout == 0x78;
        byte[] runCount = layout == 0x71 ? [3, 0] : [3];
        byte[] emptyStyle = new byte[wide ? 7 : 4];
        byte[] center = wide ? Coordinates(1.25, -2.5) : SingleCoordinates(1.25f, -2.5f);
        byte[] point = wide ? Coordinates(3.5, -4.25) : SingleCoordinates(3.5f, -4.25f);
        byte[] commands = Concat([9], point, [8], center, SingleCoordinates(2.5f), [9], center);
        byte[] record = GraphicObject(20, 10, Concat(runCount, emptyStyle, commands));
        byte[] emptyRecord = GraphicObject(21, 10, Concat(new byte[runCount.Length], emptyStyle));
        byte[] view = ViewHeader(headerLength, scaleOffset, headerCountWidth, 7, 12, 2);
        var snapshot = Open(SnapshotWithViews(layout, view, record, emptyRecord));

        var objects = snapshot.ReadLeadingViewObjects();
        Assert.Equal(record, objects[0].Record.ToArray());
        Assert.Equal(new DrawingCircle(new(1.25, -2.5), 2.5f), Assert.Single(objects[0].Circles));
        Assert.Equal([new DrawingPoint2D(3.5, -4.25), new DrawingPoint2D(1.25, -2.5)], objects[0].Points);
        Assert.Empty(objects[0].Lines);
        Assert.Empty(objects[0].Arcs);
        Assert.Empty(objects[1].Circles);
        Assert.Empty(objects[1].Points);
        Assert.Empty(default(DrawingSnapshotGraphicObject).Circles);
        Assert.Empty(default(DrawingSnapshotGraphicObject).Points);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(float.PositiveInfinity)]
    public void InvalidCircleRadiusReportsTheParameterOffset(float radius)
    {
        byte[] circle = Concat([8], Coordinates(1, 2), SingleCoordinates(radius));
        byte[] record = GraphicObject(42, 10, Concat([1], new byte[7], circle));
        var snapshot = Open(SnapshotWithViews(0x78, ViewHeader(121, 101, 4, 8, 20, 1), record));

        var error = Assert.Throws<InvalidDataException>(() => snapshot.ReadLeadingViewObjects());
        Assert.Equal(265L + record.Length - sizeof(float), error.Data["Offset"]);
    }

    [Fact]
    public void TruncatedPointReportsTheMissingCoordinateOffset()
    {
        byte[] record = GraphicObject(42, 10, Concat([1], new byte[7], [9], Coordinates(1)));
        var snapshot = Open(SnapshotWithViews(0x78, ViewHeader(121, 101, 4, 8, 20, 1), record));

        var error = Assert.Throws<InvalidDataException>(() => snapshot.ReadLeadingViewObjects());
        Assert.Equal(265L + record.Length, error.Data["Offset"]);
    }

    [Theory]
    [InlineData(0x71, 95, 85, 2)]
    [InlineData(0x74, 113, 93, 4)]
    [InlineData(0x76, 113, 93, 4)]
    [InlineData(0x78, 121, 101, 4)]
    public void ReadsTextWithTheLayoutPrecisionAndPreservesLengthDelimitedContents(int layout, int headerLength,
        int scaleOffset, int headerCountWidth)
    {
        const string contents = " Ж\0A ";
        byte[] text = Encoding.UTF8.GetBytes(contents);
        byte[] font = Ascii("Example Bold");
        bool wide = layout == 0x78;
        byte[] count = layout == 0x71 ? [1, 0] : [1];
        byte[] style = new byte[wide ? 7 : 4];
        byte[] position = wide ? Coordinates(1.25, -2.5) : SingleCoordinates(1.25f, -2.5f);
        byte[] command = Concat([5], position, SingleCoordinates(-0.125f, 2.5f, 1.75f),
            [(byte)text.Length], text, [(byte)font.Length], font);
        byte[] decorated = GraphicObject(42, 10, Concat(count, style, command));
        byte[] empty = GraphicObject(43, 10, Concat(new byte[count.Length], style));
        byte[] view = ViewHeader(headerLength, scaleOffset, headerCountWidth, 7, 12, 2);
        var snapshot = Open(SnapshotWithViews(layout, view, decorated, empty));

        var objects = Assert.Single(snapshot.ReadGraphicViews()).Objects;
        var expected = new DrawingSnapshotText(new(1.25, -2.5), -0.125f, 2.5f, 1.75f, contents, "Example Bold");
        Assert.Equal(decorated, objects[0].Record.ToArray());
        Assert.Equal(expected, Assert.Single(objects[0].Texts));
        Assert.Empty(objects[1].Texts);
        Assert.Empty(default(DrawingSnapshotGraphicObject).Texts);
    }

    [Fact]
    public void CommandTextHonorsExplicitEncodingAndReportsRejectedByteOffset()
    {
        byte[] command = Concat([5], Coordinates(1, 2), SingleCoordinates(0, 2.5f, 2.5f),
            [2, (byte)'x', 0xe9, 0]);
        byte[] record = GraphicObject(42, 10, Concat([1], new byte[7], command));
        byte[] bytes = SnapshotWithViews(0x78, ViewHeader(121, 101, 4, 8, 20, 1), record);
        var latin = Assert.IsType<DrawingSnapshotDocument>(TdbFile.Open(new MemoryStream(bytes),
            options: new TdbReadOptions { TextEncoding = Encoding.Latin1 }));
        var text = Assert.Single(Assert.Single(latin.ReadLeadingViewObjects()).Texts);
        Assert.Equal("xé", text.Contents);
        Assert.Empty(text.FontName);

        Encoding strictAscii = Encoding.GetEncoding("us-ascii", EncoderFallback.ExceptionFallback,
            DecoderFallback.ExceptionFallback);
        var ascii = Assert.IsType<DrawingSnapshotDocument>(TdbFile.Open(new MemoryStream(bytes),
            options: new TdbReadOptions { TextEncoding = strictAscii }));
        var error = Assert.Throws<InvalidDataException>(() => ascii.ReadLeadingViewObjects());
        Assert.Equal(265L + record.Length - 2, error.Data["Offset"]);
    }

    [Fact]
    public void TruncatedFontNameReportsTheStringOffset()
    {
        byte[] command = Concat([5], Coordinates(1, 2), SingleCoordinates(0, 2.5f, 2.5f), [0, 2, (byte)'x']);
        byte[] record = GraphicObject(42, 10, Concat([1], new byte[7], command));
        var snapshot = Open(SnapshotWithViews(0x78, ViewHeader(121, 101, 4, 8, 20, 1), record));

        var error = Assert.Throws<InvalidDataException>(() => snapshot.ReadLeadingViewObjects());
        Assert.Equal(265L + record.Length - 1, error.Data["Offset"]);
    }

    [Theory]
    [InlineData(0x71, 95, 85, 2, 14)]
    [InlineData(0x74, 113, 93, 4, 14)]
    [InlineData(0x76, 113, 93, 4, 16)]
    [InlineData(0x78, 121, 101, 4, 16)]
    public void ReadsSymbolAndImageReferences(int layout, int headerLength, int scaleOffset,
        int headerCountWidth, int imageTag)
    {
        bool wide = layout == 0x78;
        byte[] count = layout == 0x71 ? [2, 0] : [2];
        byte[] style = new byte[wide ? 7 : 4];
        byte[] position = wide ? Coordinates(1.25, -2.5) : SingleCoordinates(1.25f, -2.5f);
        byte[] symbol = Concat([7], position, SingleCoordinates(-0.125f, 1.25f, 2.5f),
            Le32(0x03040506), [224, 9], Ascii("shape.sym"));
        byte[] image = Concat([(byte)imageTag], position, SingleCoordinates(4.5f, 7.25f),
            imageTag == 16 ? SingleCoordinates(0.25f) : [], [9], Ascii("image.png"));
        byte[] decorated = GraphicObject(42, 10, Concat(count, style, symbol, image));
        byte[] empty = GraphicObject(43, 10, Concat(new byte[count.Length], style));
        byte[] view = ViewHeader(headerLength, scaleOffset, headerCountWidth, 7, 12, 2);
        var snapshot = Open(SnapshotWithViews(layout, view, decorated, empty));

        var objects = Assert.Single(snapshot.ReadGraphicViews()).Objects;
        var expectedSymbol = new DrawingSnapshotSymbol(new(1.25, -2.5), -0.125f, 1.25f, 2.5f,
            0x03040506, 224, "shape.sym");
        var expectedImage = new DrawingSnapshotImage(new(1.25, -2.5), new(7.25, 4.5),
            imageTag == 16 ? 0.25f : null, "image.png");
        Assert.Equal(decorated, objects[0].Record.ToArray());
        Assert.Equal(expectedSymbol, Assert.Single(objects[0].Symbols));
        Assert.Equal(expectedImage, Assert.Single(objects[0].Images));
        Assert.Empty(objects[1].Symbols);
        Assert.Empty(objects[1].Images);
        Assert.Empty(default(DrawingSnapshotGraphicObject).Symbols);
        Assert.Empty(default(DrawingSnapshotGraphicObject).Images);
    }

    [Fact]
    public void TruncatedImageResourceNameReportsTheStringOffset()
    {
        byte[] command = Concat([16], Coordinates(1, 2), SingleCoordinates(3, 4, 0), [2, (byte)'x']);
        byte[] record = GraphicObject(42, 10, Concat([1], new byte[7], command));
        var snapshot = Open(SnapshotWithViews(0x78, ViewHeader(121, 101, 4, 8, 20, 1), record));

        var error = Assert.Throws<InvalidDataException>(() => snapshot.ReadLeadingViewObjects());
        Assert.Equal(265L + record.Length - 1, error.Data["Offset"]);
    }

    [Fact]
    public void PreservesGraphicCommandOrderAndIndexesAcrossStyleAndContourGroups()
    {
        byte[] line = Concat([2], Coordinates(0, 0, 1, 0));
        byte[] style = Concat([1], Le32(0), [1], new byte[7]);
        byte[] text = Concat([5], Coordinates(2, 3), SingleCoordinates(0, 2.5f, 2.5f), [1, (byte)'x', 0]);
        byte[] arc = Concat([3], Coordinates(1, 0, 0, 0), SingleCoordinates(0.5f));
        byte[] contour = Concat([10, 2], line, arc);
        byte[] batch = Concat([13], Le32(0), [2], new byte[7], Coordinates(4, 5, 6, 7, 8, 9, 10, 11));
        byte[] point = Concat([9], Coordinates(-1, -2));
        byte[] record = GraphicObject(42, 10, Concat([6], new byte[7], line, style, text, contour, batch, point, arc));
        var snapshot = Open(SnapshotWithViews(0x78, ViewHeader(121, 101, 4, 8, 20, 1), record));

        var graphic = Assert.Single(snapshot.ReadLeadingViewObjects());
        Assert.Equal(new DrawingSnapshotRunHeader(274, 8, 6) { Style = new(275, 7, 0, 0, null) },
            graphic.InitialRun);
        var expected = new (byte[] Record, DrawingSnapshotCommandKind Kind, int First, int Count, uint? RunCount)[]
        {
            (line, DrawingSnapshotCommandKind.Lines, 0, 1, null),
            (style, DrawingSnapshotCommandKind.Style, 0, 0, 1),
            (text, DrawingSnapshotCommandKind.Text, 0, 1, null),
            (contour, DrawingSnapshotCommandKind.ContourGroup, 0, 1, null),
            (batch, DrawingSnapshotCommandKind.Lines, 2, 2, 2),
            (point, DrawingSnapshotCommandKind.Point, 0, 1, null),
            (arc, DrawingSnapshotCommandKind.Arc, 1, 1, null),
        };
        Assert.Equal(expected.Length, graphic.Commands.Count);
        long offset = graphic.InitialRun.Offset + graphic.InitialRun.Length;
        foreach (var (command, index) in graphic.Commands.Select((value, index) => (value, index)))
        {
            var (body, kind, first, count, runCount) = expected[index];
            DrawingSnapshotRunStyle? runStyle = runCount.HasValue ? new(offset + 6, 7, 0, 0, null) : null;
            Assert.Equal(new DrawingSnapshotCommand(offset, body.Length, body[0], first, count, runCount)
                { Style = runStyle }, command);
            Assert.Equal(kind, command.Kind);
            Assert.Equal(body, snapshot.Payload.Slice((int)command.Offset, command.Length).ToArray());
            offset += command.Length;
        }
        Assert.Equal(graphic.Offset + graphic.Record.Length, offset);
        Assert.Equal(new DrawingLineSegment(new(4, 5), new(6, 7)), graphic.Lines[graphic.Commands[4].FirstIndex]);
        Assert.Equal(new DrawingArcSegment(new(1, 0), new(0, 0), 0.5f), graphic.Arcs[graphic.Commands[6].FirstIndex]);
        Assert.Empty(default(DrawingSnapshotGraphicObject).Commands);
    }

    [Theory]
    [InlineData(0x71, 95, 85, 2)]
    [InlineData(0x74, 113, 93, 4)]
    [InlineData(0x76, 113, 93, 4)]
    [InlineData(0x78, 121, 101, 4)]
    public void ReadsColorAndLineTypeFromFullAndCompactStyles(int layout, int headerLength,
        int scaleOffset, int headerCountWidth)
    {
        bool wide = layout == 0x78;
        uint firstColor = wide ? 0xff123456u : 153u;
        byte[] EncodeColor(uint color) => wide ? Le32(color) : [(byte)color];
        byte[] EncodeCount(byte count) => layout == 0x71 ? [count, 0] : [count];
        byte[] pos = wide ? Coordinates(1, 2) : SingleCoordinates(1, 2);
        byte[] full = Concat(EncodeColor(firstColor), [1, 4, 0, 1, 0, 0], EncodeColor(130));
        byte[] compact = Concat(EncodeColor(0), [1, 0, 0], EncodeColor(153));
        byte[] styledPoint = Concat([1], Le32(0), EncodeCount(1), compact, [9], pos);
        byte[] item = GraphicObject(42, 10, Concat(EncodeCount(1), full, styledPoint));
        var snapshot = Open(SnapshotWithViews(layout, ViewHeader(headerLength, scaleOffset, headerCountWidth, 8, 1, 1),
            item));

        var graphic = Assert.Single(snapshot.ReadLeadingViewObjects());
        int countWidth = EncodeCount(1).Length;
        Assert.Equal(new DrawingSnapshotRunStyle(graphic.Offset + 9 + countWidth, full.Length, firstColor, 4, 130),
            graphic.InitialRun.Style);
        var style = graphic.Commands[0];
        Assert.Equal(new DrawingSnapshotRunStyle(style.Offset + 5 + countWidth, compact.Length, 0, 0, 153),
            Assert.IsType<DrawingSnapshotRunStyle>(style.Style));
        Assert.Null(graphic.Commands[1].Style);
    }

    [Fact]
    public void Layout71ReadsPrimitiveCountsAsTwoBytes()
    {
        byte[] line = SingleCoordinates(1, 2, 3, 4);
        byte[] batch = Concat([13], Le32(0), [4, 1], new byte[4],
            Concat(Enumerable.Repeat(line, 260).ToArray()));
        byte[] item = GraphicObject(42, 10, Concat([1, 0], new byte[4], batch));
        var snapshot = Open(SnapshotWithViews(0x71, ViewHeader(95, 85, 2, 7, 12, 1), item));

        var record = Assert.Single(snapshot.ReadLeadingViewObjects());
        Assert.Equal(item, record.Record.ToArray());
        Assert.Equal(260, record.Lines.Count);
    }

    private static byte[] Coordinates(params double[] coordinates) =>
        Concat(coordinates.Select(value => Le64(BitConverter.DoubleToUInt64Bits(value))).ToArray());

    private static byte[] SingleCoordinates(params float[] coordinates) =>
        Concat(coordinates.Select(value => Le32(BitConverter.SingleToUInt32Bits(value))).ToArray());

    private static DrawingSnapshotDocument Open(byte[] bytes) =>
        Assert.IsType<DrawingSnapshotDocument>(TdbFile.Open(new MemoryStream(bytes)));
}
