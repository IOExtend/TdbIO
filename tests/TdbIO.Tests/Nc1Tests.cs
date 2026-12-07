using System.Text;
using Xunit;

namespace TdbIO.Tests;

public class Nc1Tests
{
    private static Nc1Document Read(byte[] data) => Nc1Document.Create(data);

    private static void Throws(byte[] data, long offset, int line)
    {
        var e = Assert.Throws<InvalidDataException>(() => Read(data));
        Assert.Equal(offset, e.Offset);
        Assert.EndsWith($" line {line}", e.Message);
    }

    // Offset of the start of a 1-based line in a file built from these lines.
    private static long LineOffset(IReadOnlyList<string> lines, int line) => lines.Take(line - 1).Sum(l => l.Length + 2);

    [Fact]
    public void MinimalFileIsRead()
    {
        var doc = Read(Synthetic.Nc1File(Synthetic.Nc1Rectangle()));

        Assert.Equal(TdbFileKind.Nc1, doc.Kind);
        Assert.Equal("part.nc1", doc.Comment);
        Assert.Equal(Synthetic.Nc1Fields, doc.Fields);
        Assert.Equal("A1", doc.Mark);
        Assert.Equal("GRADE-X", doc.Material);
        Assert.Equal(3, doc.Quantity);
        Assert.Equal("PL12", doc.Profile);
        Assert.Equal(100m, doc.Length);
        Assert.Null(doc.SecondaryLength);
        Assert.Equal(["", "", "", ""], doc.PieceText);
        Assert.Equal(["ST", "AK", "EN"], doc.Blocks.Select(b => b.Code));
        Assert.Equal([1, 27, 33], doc.Blocks.Select(b => b.LineNumber));
        Assert.Empty(doc.Warnings);

        var ak = doc.Blocks[1];
        Assert.Equal(5, ak.Lines.Count);
        Assert.Equal('v', ak.Lines[0].Label);
        Assert.All(ak.Lines.Skip(1), l => Assert.Null(l.Label));
        Assert.All(ak.Lines, l => Assert.Equal(7, l.Values.Count));
        Assert.Equal(new Nc1Token("0u", 0m, 'u'), ak.Lines[0].Values[0]);
        Assert.Equal(new Nc1Token("50", 50m, null), ak.Lines[2].Values[1]);
        Assert.Empty(doc.Blocks[0].Lines);
        Assert.Equal(25, doc.Blocks[0].RawLines.Count);
        Assert.Empty(doc.Blocks[2].RawLines);
    }

    [Fact]
    public void ReadsStandardHeaderValuesAndPreservesTheirRawLines()
    {
        string[] fields =
        [
            "job-X", "drawing-Y", "phase-Z", "A1", "GRADE-X", "2", "PROFILE", "I",
            "100.5    98.25", "204", "103", "7", "5.5", "2.5", "5.75", "1.25",
            "-10.5", "20.5", "3.5", "-4.5",
        ];
        var header = Synthetic.Nc1Header(fields);
        header[22] = "  first note";
        header[24] = "  third note";
        byte[] data = Synthetic.Nc1([.. header, .. Synthetic.Nc1Rectangle(), "EN"]);
        using var stream = new MemoryStream(data);
        var doc = Assert.IsType<Nc1Document>(TdbFile.Open(stream));

        Assert.Equal("job-X", doc.OrderIdentification);
        Assert.Equal("drawing-Y", doc.DrawingIdentification);
        Assert.Equal("phase-Z", doc.PhaseIdentification);
        Assert.Equal("I", doc.ProfileTypeCode);
        Assert.Null(doc.PlateDimensions);
        Assert.Equal(100.5m, doc.Length);
        Assert.Equal(98.25m, doc.SecondaryLength);
        Assert.Equal(204m, doc.ProfileHeight);
        Assert.Equal(103m, doc.FlangeWidth);
        Assert.Equal(7m, doc.FlangeThickness);
        Assert.Equal(5.5m, doc.WebThickness);
        Assert.Equal(2.5m, doc.Radius);
        Assert.Equal(5.75m, doc.MassRate);
        Assert.Equal(1.25m, doc.PaintingSurfaceRate);
        Assert.Equal(-10.5m, doc.WebStartCutAngle);
        Assert.Equal(20.5m, doc.WebEndCutAngle);
        Assert.Equal(3.5m, doc.FlangeStartCutAngle);
        Assert.Equal(-4.5m, doc.FlangeEndCutAngle);
        Assert.Equal(["first note", "", "third note", ""], doc.PieceText);
        Assert.Equal(fields, doc.Fields);
        string rebuilt = string.Concat(doc.Blocks.SelectMany(b => b.RawLines.Prepend(b.Code)).Select(l => l + "\r\n"));
        Assert.Equal(data, Encoding.ASCII.GetBytes(rebuilt));
    }

    [Theory]
    [InlineData("B")]
    [InlineData("B  ")]
    public void ReadsPlateDimensionsFromTheirHeaderSlots(string profileCode)
    {
        string[] fields = [.. Synthetic.Nc1Fields];
        fields[7] = profileCode;
        fields[8] = "100.5 98.25";
        fields[9] = "50.25";
        fields[10] = "72";
        fields[11] = "7";
        fields[12] = "12.5";
        var doc = Read(Synthetic.Nc1([.. Synthetic.Nc1Header(fields), .. Synthetic.Nc1Rectangle(), "EN"]));

        Assert.Equal(new Nc1PlateDimensions(100.5m, 50.25m, 12.5m), doc.PlateDimensions);
        Assert.Equal(98.25m, doc.SecondaryLength);
        Assert.Equal(profileCode, doc.ProfileTypeCode);
    }

    [Fact]
    public void BoLinesAreRead()
    {
        var doc = Read(Synthetic.Nc1File(Synthetic.Nc1Rectangle(), ["BO", "  v     20s     25      9", "  v     80s     25      9"]));
        var bo = doc.Blocks[2];
        Assert.Equal("BO", bo.Code);
        Assert.Equal(2, bo.Lines.Count);
        Assert.All(bo.Lines, l => Assert.Equal('v', l.Label));
        Assert.Equal(["80s", "25", "9"], bo.Lines[1].Values.Select(v => v.Text));
        Assert.Equal(new Nc1Token("80s", 80m, 's'), bo.Lines[1].Values[0]);
    }

    [Fact]
    public void ExtendedHoleRowsPreserveCodePositionsAndOptionalValues()
    {
        string[] bo =
        [
            "BO",
            "  v12u25 9",
            "  v12u25 9 0",
            "  v12u25 9 7.25",
            "  v18u25s17.5 3.25 0 0 90",
            "  h30 s35 g 12 0",
            "  u10 11 l7 0",
            "  u10 11 m0 0",
            "  o2 o3 8 0l40 12 -15",
            "  v20 25 q17 4",
        ];
        byte[] data = Synthetic.Nc1File(bo);
        using var stream = new MemoryStream(data);
        var doc = Assert.IsType<Nc1Document>(TdbFile.Open(stream));
        var block = doc.Blocks[1];
        var holes = block.ReadHoles().ToArray();

        Assert.Equal(9, holes.Length);
        Assert.Equal(new Nc1Hole(Nc1Face.Front, 12, 25, Nc1DimensionReference.BottomEdge, 9), holes[0]);
        Assert.Null(holes[0].Depth);
        Assert.Equal(0m, holes[1].Depth);
        Assert.Equal(7.25m, holes[2].Depth);
        Assert.Equal(Nc1HoleOperation.Countersink, holes[3].Operation);
        Assert.Equal('s', holes[3].OperationCode);
        Assert.Equal(17.5m, holes[3].Diameter);
        Assert.Equal(3.25m, holes[3].Depth);
        Assert.Equal(new Nc1HoleExtension(null, 0, 0, 90), holes[3].Extension);
        Assert.Equal(new Nc1Token("s17.5", 17.5m, null) { Prefix = 's' }, block.Lines[3].Values[2]);
        Assert.Equal(Nc1Face.Rear, holes[4].Face);
        Assert.Equal(Nc1DimensionReference.Axis, holes[4].Reference);
        Assert.Equal(Nc1HoleOperation.Thread, holes[4].Operation);
        Assert.Equal(Nc1HoleOperation.LeftHandThread, holes[5].Operation);
        Assert.Equal(Nc1HoleOperation.Mark, holes[6].Operation);
        Assert.Equal(Nc1HoleOperation.Plain, holes[7].Operation);
        Assert.Equal(new Nc1HoleExtension('l', 40, 12, -15), holes[7].Extension);
        Assert.Equal(Nc1HoleOperation.Unknown, holes[8].Operation);
        Assert.Equal('q', holes[8].OperationCode);

        string rebuilt = string.Concat(doc.Blocks.SelectMany(b => b.RawLines.Prepend(b.Code)).Select(l => l + "\r\n"));
        Assert.Equal(data, Encoding.ASCII.GetBytes(rebuilt));
    }

    [Fact]
    public void ReadsTypedGeometryKeepingContourEntriesAndAttachedFaceCodes()
    {
        string[] ak =
        [
            "AK",
            "  o0u 0 0 0 0 0 0",
            "   100 0 0 -30 2 45 3",
            "   100 0w 6 0 0 0 0",
            "   100 50 -8 0 0 0 0",
            "   0 50 0 0 0 0 0",
            "   0 0 0 0 0 0 0",
        ];
        string[] bo = ["BO", "  h20s 25 9", "  v 80o 25 10", "  z 90x 25 11"];
        byte[] data = Synthetic.Nc1File(ak, bo);
        using var stream = new MemoryStream(data);
        var doc = Assert.IsType<Nc1Document>(TdbFile.Open(stream));

        var entries = doc.Blocks[1].ReadContourEntries().ToArray();
        Assert.Equal(6, entries.Length);
        Assert.All(entries, point => Assert.Equal(Nc1Face.Top, point.Face));
        Assert.Equal(Nc1DimensionReference.BottomEdge, entries[0].Reference);
        Assert.Equal(Nc1DimensionReference.Previous, entries[1].Reference);
        Assert.Equal(new Nc1EdgePreparation(-30, 2), entries[1].FirstPreparation);
        Assert.Equal(new Nc1EdgePreparation(45, 3), entries[1].SecondPreparation);
        Assert.Equal(Nc1NotchKind.Round, entries[2].Notch);
        Assert.Equal((100m, 0m, 6m), (entries[2].X, entries[2].Y, entries[2].SignedRadius));
        Assert.Equal(-8m, entries[3].SignedRadius);

        Assert.Equal(
            [
                new Nc1Hole(Nc1Face.Rear, 20, 25, Nc1DimensionReference.Axis, 9),
                new Nc1Hole(Nc1Face.Front, 80, 25, Nc1DimensionReference.TopEdge, 10),
                new Nc1Hole(Nc1Face.Unknown, 90, 25, Nc1DimensionReference.Unknown, 11),
            ],
            doc.Blocks[2].ReadHoles());
        Assert.Empty(doc.Blocks[1].ReadHoles());
        Assert.Empty(doc.Blocks[2].ReadContourEntries());
        Assert.Empty(doc.Warnings);
        string rebuilt = string.Concat(doc.Blocks.SelectMany(b => b.RawLines.Prepend(b.Code)).Select(l => l + "\r\n"));
        Assert.Equal(data, Encoding.ASCII.GetBytes(rebuilt));
    }

    [Fact]
    public void InternalContourUsesTheSameEntriesAndAllowsOptionalPreparationPairs()
    {
        string[] ik =
        [
            "IK",
            "  h20u10 0",
            "  h20 30 0 -15 2",
            "   40 30 -5 0 0 45 3",
            "   40 10 0",
            "   20 10 0",
        ];
        byte[] data = Synthetic.Nc1File(Synthetic.Nc1Rectangle(), ik, ["BO", "  v 10s 5 3"]);
        using var stream = new MemoryStream(data);
        var doc = Assert.IsType<Nc1Document>(TdbFile.Open(stream));
        var block = doc.Blocks[2];

        Assert.Equal("IK", block.Code);
        Assert.Empty(block.Lines);
        Assert.Equal(ik.Skip(1), block.RawLines);
        var entries = block.ReadContourEntries().ToArray();
        Assert.Equal(5, entries.Length);
        Assert.All(entries, entry => Assert.Equal(Nc1Face.Rear, entry.Face));
        Assert.Equal((20m, 10m, Nc1DimensionReference.BottomEdge), (entries[0].X, entries[0].Y, entries[0].Reference));
        Assert.Equal(default, entries[0].FirstPreparation);
        Assert.Equal(new Nc1EdgePreparation(-15m, 2m), entries[1].FirstPreparation);
        Assert.Equal(default, entries[1].SecondPreparation);
        Assert.Equal(-5m, entries[2].SignedRadius);
        Assert.Equal(new Nc1EdgePreparation(45m, 3m), entries[2].SecondPreparation);
        Assert.Equal((entries[0].X, entries[0].Y), (entries[^1].X, entries[^1].Y));
        Assert.Single(doc.Blocks[3].ReadHoles());
        Assert.Empty(doc.Warnings);
    }

    [Fact]
    public void ExteriorContourAcceptsACompactNotchAndKeepsItsCoordinates()
    {
        string[] ak = ["AK", "  v0s0 0", "  5 0 0", "  5 0t2", "  5 5 0", "  0 5 0", "  0 0 0"];
        var block = Read(Synthetic.Nc1File(ak)).Blocks[1];
        var entries = block.ReadContourEntries().ToArray();

        Assert.Equal(Nc1DimensionReference.Axis, entries[0].Reference);
        Assert.Equal(Nc1NotchKind.Tangential, entries[2].Notch);
        Assert.Equal((5m, 0m, 2m), (entries[2].X, entries[2].Y, entries[2].SignedRadius));
        Assert.Equal(ak.Skip(1), block.RawLines);
    }

    [Theory]
    [InlineData("   20 30 0 5")] // incomplete preparation pair
    [InlineData("  u20 30 0")] // a different face than the first line
    [InlineData("   20e30 0")] // an unrecognized compact separator
    public void InvalidInteriorGeometryThrowsOnRequestWithOriginalLineAndOffset(string row)
    {
        List<string> input = [.. Synthetic.Nc1Header(), .. Synthetic.Nc1Rectangle(), "IK", "  h20 10 0", row, "EN"];
        var block = Read(Synthetic.Nc1(input)).Blocks[2];

        Assert.Equal(["  h20 10 0", row], block.RawLines);
        var exception = Assert.Throws<InvalidDataException>(() => block.ReadContourEntries().ToArray());
        Assert.Equal(LineOffset(input, 35), exception.Offset);
        Assert.EndsWith(" line 35", exception.Message);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void EmptyOrOpenInteriorContourIsStillAvailableAsRawText(int entryCount)
    {
        string[] ik = ["IK", .. new[] { "  v1 1 0", "  3 3 0" }.Take(entryCount)];
        var block = Read(Synthetic.Nc1File(ik)).Blocks[1];
        Assert.Equal(ik.Skip(1), block.RawLines);

        var exception = Assert.Throws<InvalidDataException>(() => block.ReadContourEntries().ToArray());
        Assert.EndsWith(" line 27", exception.Message);
    }

    [Fact]
    public void NumberedGeometryUsesTheDefinitionInEffectWhenTheBlockIsRead()
    {
        byte[] data = Synthetic.Nc1File(
            ["E1", "  -5 10.5 30", "  95 10.5 30", "  -5 10.5 130"],
            ["E0", "  0 0 15", "  100 0 15", "  0 100 15"],
            ["A1", "  0u0 0", "  25 0 0 -30 2", "  25 12 0", "  0 12 0", "  0 0 0"],
            ["B1", "  12u5s8 2.5"],
            ["I1", "  4s3 0", "  7 3 0", "  7 5 0", "  4 3 0"],
            ["S1", "  5u 7 0 5 Mark"],
            ["P0", "  3u 7 0"],
            ["K1", "  7u 2 0"],
            ["E1", "  10 0 20", "  110 0 20", "  10 100 20"],
            ["B1", "  6u 12 4"],
            ["BO", "  v6u 12 4"]);
        var doc = Read(data);
        Assert.Equal(["ST", "E1", "E0", "A1", "B1", "I1", "S1", "P0", "K1", "E1", "B1", "BO", "EN"],
            doc.Blocks.Select(block => block.Code));

        var first = doc.Blocks[1];
        Assert.Equal(new Nc1PlaneDefinition(1, new(-5, 10.5m, 30), new(95, 10.5m, 30), new(-5, 10.5m, 130)),
            first.Plane);
        Assert.Equal(["-5", "10.5", "30"], first.Lines[0].Values.Select(token => token.Text));
        Assert.All(new[] { 3, 4, 5, 6, 8 }, index => Assert.Same(first.Plane, doc.Blocks[index].Plane));
        Assert.Same(doc.Blocks[2].Plane, doc.Blocks[7].Plane);
        Assert.Equal(0, doc.Blocks[7].Plane!.Number);
        Assert.NotEqual(first.Plane, doc.Blocks[9].Plane);
        Assert.Same(doc.Blocks[9].Plane, doc.Blocks[10].Plane);
        Assert.Null(doc.Blocks[11].Plane);

        var exterior = doc.Blocks[3].ReadContourEntries().ToArray();
        Assert.Equal(5, exterior.Length);
        Assert.All(exterior, entry => Assert.Equal(Nc1Face.Unknown, entry.Face));
        Assert.Equal(Nc1DimensionReference.BottomEdge, exterior[0].Reference);
        Assert.Equal(new Nc1EdgePreparation(-30, 2), exterior[1].FirstPreparation);
        Assert.Empty(doc.Blocks[5].Lines);
        var interior = doc.Blocks[5].ReadContourEntries().ToArray();
        Assert.Equal(4, interior.Length);
        Assert.Equal((Nc1Face.Unknown, 4m, 3m), (interior[0].Face, interior[0].X, interior[0].Y));

        var hole = Assert.Single(doc.Blocks[4].ReadHoles());
        Assert.Equal((Nc1Face.Unknown, 12m, 5m, 8m), (hole.Face, hole.X, hole.Y, hole.Diameter));
        Assert.Equal(Nc1HoleOperation.Countersink, hole.Operation);
        Assert.Equal(2.5m, hole.Depth);
        Assert.Equal(Nc1Face.Front, Assert.Single(doc.Blocks[11].ReadHoles()).Face);
        Assert.Equal(["  5u 7 0 5 Mark"], doc.Blocks[6].RawLines);
        Assert.Empty(doc.Blocks[6].Lines);
        Assert.Empty(doc.Warnings);
        string rebuilt = string.Concat(doc.Blocks.SelectMany(block => block.RawLines.Prepend(block.Code)).Select(line => line + "\r\n"));
        Assert.Equal(data, Encoding.ASCII.GetBytes(rebuilt));
    }

    [Theory]
    [InlineData("PU")]
    [InlineData("KO")]
    public void ReadsMarkingGeometryWithRepeatedOrOmittedFace(string code)
    {
        string[] marking = [code, "  o10u12 0", "  o15 18 -2.5", "  25 12 1.25", "  10 12 0"];
        var block = Read(Synthetic.Nc1File(marking)).Blocks[1];
        Assert.Equal(marking.Skip(1), block.RawLines);
        Assert.Empty(block.Lines);
        Assert.Empty(block.ReadContourEntries());
        Assert.Empty(block.ReadHoles());

        var entries = block.ReadMarkingEntries().ToArray();
        Assert.Equal(4, entries.Length);
        Assert.All(entries, entry => Assert.Equal(Nc1Face.Top, entry.Face));
        Assert.Equal(new Nc1ContourEntry(Nc1Face.Top, 10, 12, Nc1DimensionReference.BottomEdge,
            0, Nc1NotchKind.None, default, default), entries[0]);
        Assert.Equal((15m, 18m, -2.5m), (entries[1].X, entries[1].Y, entries[1].SignedRadius));
        Assert.Equal((25m, 12m, 1.25m), (entries[2].X, entries[2].Y, entries[2].SignedRadius));
        Assert.Equal((entries[0].X, entries[0].Y), (entries[^1].X, entries[^1].Y));
    }

    [Theory]
    [InlineData("P4")]
    [InlineData("K4")]
    public void ReadsMarkingInAnAdditionalPlane(string code)
    {
        byte[] data = Synthetic.Nc1File(
            ["E4", "  5 10 15", "  105 10 15", "  5 10 115"],
            [code, "  -10s12.5 0", "  15 -18 1.25", "  20 25 0", "  -10 12.5 0"]);
        var doc = Read(data);
        var block = doc.Blocks[2];

        Assert.Same(doc.Blocks[1].Plane, block.Plane);
        var entries = block.ReadMarkingEntries().ToArray();
        Assert.Equal(4, entries.Length);
        Assert.All(entries, entry => Assert.Equal(Nc1Face.Unknown, entry.Face));
        Assert.Equal((-10m, 12.5m, Nc1DimensionReference.Axis), (entries[0].X, entries[0].Y, entries[0].Reference));
        Assert.Equal((15m, -18m, 1.25m), (entries[1].X, entries[1].Y, entries[1].SignedRadius));
        Assert.All(doc.Blocks.Where(current => current != block), current => Assert.Empty(current.ReadMarkingEntries()));
        string rebuilt = string.Concat(doc.Blocks.SelectMany(current => current.RawLines.Prepend(current.Code)).Select(line => line + "\r\n"));
        Assert.Equal(data, Encoding.ASCII.GetBytes(rebuilt));
    }

    [Theory]
    [InlineData("  h5 6 0", 29)] // The face changes inside the marking.
    [InlineData("  5 6 0 3 1", 29)] // Welding preparation belongs to cut contours.
    [InlineData("  5 6 0", 27)] // The contour is open.
    public void InvalidMarkingIsStillAvailableAsRawText(string row, int errorLine)
    {
        string[] raw = ["  v1 2 0", row];
        string[] lines = [.. Synthetic.Nc1Header(), "PU", .. raw, "EN"];
        var block = Read(Synthetic.Nc1(lines)).Blocks[1];

        Assert.Equal(raw, block.RawLines);
        var entries = block.ReadMarkingEntries();
        var exception = Assert.Throws<InvalidDataException>(() => entries.ToArray());
        Assert.Equal(LineOffset(lines, errorLine), exception.Offset);
        Assert.EndsWith($" line {errorLine}", exception.Message);
    }

    [Fact]
    public void ReadsTextMarksWithoutChangingOriginalSpacing()
    {
        string[] si =
        [
            "SI",
            "  h 11.50s  84.25  -15.00  008  2 NX  B  ",
            "  v19o7 90 12 rTurn  Me",
            "  u 14 u20 0 6zForce ALL",
            "  o 7 2 0 005  red  zone",
            "  h 10 8 0 5   zoom",
        ];
        byte[] data = Synthetic.Nc1File(si);
        var doc = Read(data);
        var block = doc.Blocks[1];

        Assert.Empty(block.Lines);
        Assert.Empty(block.ReadMarkingEntries());
        Assert.Equal(si.Skip(1), block.RawLines);
        Assert.Equal(
            [
                new Nc1TextMark(Nc1Face.Rear, 11.5m, 84.25m, Nc1DimensionReference.Axis, -15, 8, null, "2 NX  B  "),
                new Nc1TextMark(Nc1Face.Front, 19, 7, Nc1DimensionReference.TopEdge, 90, 12, 'r', "Turn  Me"),
                new Nc1TextMark(Nc1Face.Bottom, 14, 20, Nc1DimensionReference.BottomEdge, 0, 6, 'z', "Force ALL"),
                new Nc1TextMark(Nc1Face.Top, 7, 2, Nc1DimensionReference.Previous, 0, 5, null, "red  zone"),
                new Nc1TextMark(Nc1Face.Rear, 10, 8, Nc1DimensionReference.Previous, 0, 5, null, " zoom"),
            ],
            block.ReadTextMarks());
        string rebuilt = string.Concat(doc.Blocks.SelectMany(current => current.RawLines.Prepend(current.Code)).Select(line => line + "\r\n"));
        Assert.Equal(data, Encoding.ASCII.GetBytes(rebuilt));
    }

    [Fact]
    public void ReadsTextMarkInAnAdditionalPlaneWithoutAFaceLetter()
    {
        var doc = Read(Synthetic.Nc1File(
            ["E3", "  0 0 5", "  100 0 5", "  0 0 105"],
            ["S3", "  15.0u 24.00 000.00 9 2/H-3"]));
        var block = doc.Blocks[2];

        Assert.Same(doc.Blocks[1].Plane, block.Plane);
        Assert.Equal(new Nc1TextMark(Nc1Face.Unknown, 15, 24, Nc1DimensionReference.BottomEdge, 0, 9, null, "2/H-3"),
            Assert.Single(block.ReadTextMarks()));
        Assert.All(doc.Blocks.Where(current => current != block), current => Assert.Empty(current.ReadTextMarks()));
    }

    [Theory]
    [InlineData("  10 5 0 8 Mark")] // Missing face.
    [InlineData("  v10-5 0 8 Mark")] // Missing X/Y separator.
    [InlineData("  v10 5 3. 8 Mark")] // Malformed angle.
    [InlineData("  v10 5 0 8.5 Mark")] // Non-integer height.
    [InlineData("  v10 5 0 2147483648 Mark")] // Height exceeds the supported integer range.
    [InlineData("  v10 5 0 8r")] // Missing text.
    public void BadTextMarkStaysRawAndReportsItsSourceLine(string row)
    {
        string[] lines = [.. Synthetic.Nc1Header(), "SI", "  v1 2 0 3  First", row, "EN"];
        var block = Read(Synthetic.Nc1(lines)).Blocks[1];

        Assert.Equal(row, block.RawLines[1]);
        var marks = block.ReadTextMarks();
        var exception = Assert.Throws<InvalidDataException>(() => marks.ToArray());
        Assert.Equal(LineOffset(lines, 29), exception.Offset);
        Assert.EndsWith(" line 29", exception.Message);
    }

    [Fact]
    public void ReadsProfileSectionAndSeparatesConsecutiveInteriorContours()
    {
        var header = Synthetic.Nc1Header();
        header[9] = "  SO";
        string[] profile =
        [
            "PR",
            "  +-12 -8 -0", "  + 35 -8 1.25", "  + 35 28 0", "  + -12 28 0", "  + -12.00 -8.0 0",
            "  - 0 0 0", "  - 0 6 -1.5", "  - 8 0 0", "  - 0 0 0",
            "  - 11 11 0", "  - 11 15 0", "  - 16 11 2", "  - 11 11 0",
        ];
        byte[] data = Synthetic.Nc1([.. header, .. profile, "EN"]);
        var doc = Read(data);
        var block = doc.Blocks[1];

        Assert.Equal("SO", doc.ProfileTypeCode);
        Assert.Equal(profile.Skip(1), block.RawLines);
        Assert.Empty(block.Lines);
        Assert.Empty(block.ReadContourEntries());
        var contours = block.ReadProfileContours().ToArray();
        Assert.Equal([false, true, true], contours.Select(contour => contour.IsInterior));
        Assert.Equal([5, 4, 4], contours.Select(contour => contour.Vertices.Count));
        Assert.Equal(new Nc1ProfileVertex(-12, -8, 0), contours[0].Vertices[0]);
        Assert.Equal(new Nc1ProfileVertex(35, -8, 1.25m), contours[0].Vertices[1]);
        Assert.Equal(new Nc1ProfileVertex(0, 6, -1.5m), contours[1].Vertices[1]);
        Assert.Equal(new Nc1ProfileVertex(16, 11, 2), contours[2].Vertices[2]);
        Assert.All(contours, contour => Assert.Equal(contour.Vertices[0], contour.Vertices[^1]));
        Assert.All(doc.Blocks.Where(current => current != block), current => Assert.Empty(current.ReadProfileContours()));
        string rebuilt = string.Concat(doc.Blocks.SelectMany(current => current.RawLines.Prepend(current.Code)).Select(line => line + "\r\n"));
        Assert.Equal(data, Encoding.ASCII.GetBytes(rebuilt));
    }

    [Theory]
    [InlineData("  * 3 2 0")] // Unrecognized marker.
    [InlineData("  + 3 2")] // Missing radius.
    [InlineData("  + 3 2 0 5")] // Extra field.
    [InlineData("  + 3o 2 0")] // Attachment used by other block types.
    [InlineData("  - 3 2 0")] // Interior marker before the exterior contour closes.
    public void InvalidProfileVertexRetainsRawRowsAndReportsItsOffset(string row)
    {
        string[] lines = [.. Synthetic.Nc1Header(), "PR", "  + 0 0 0", row, "EN"];
        var block = Read(Synthetic.Nc1(lines)).Blocks[1];

        Assert.Equal(row, block.RawLines[1]);
        var contours = block.ReadProfileContours();
        var exception = Assert.Throws<InvalidDataException>(() => contours.ToArray());
        Assert.Equal(LineOffset(lines, 29), exception.Offset);
        Assert.EndsWith(" line 29", exception.Message);
    }

    [Fact]
    public void OpenProfileContourReportsTheFirstVertexOfThatContour()
    {
        string[] lines =
        [
            .. Synthetic.Nc1Header(), "PR", "  + 0 0 0", "  + 5 0 0", "  + 0 5 0", "  + 0 0 0",
            "  - 1 1 0", "  - 1 2 0", "EN",
        ];
        var block = Read(Synthetic.Nc1(lines)).Blocks[1];
        using var contours = block.ReadProfileContours().GetEnumerator();

        Assert.True(contours.MoveNext());
        Assert.False(contours.Current.IsInterior);
        var exception = Assert.Throws<InvalidDataException>(() => contours.MoveNext());
        Assert.Equal(LineOffset(lines, 32), exception.Offset);
        Assert.EndsWith(" line 32", exception.Message);
    }

    [Fact]
    public void EmptyProfileBlockStaysAccessible()
    {
        string[] lines = [.. Synthetic.Nc1Header(), "PR", "EN"];
        var block = Read(Synthetic.Nc1(lines)).Blocks[1];
        Assert.Empty(block.RawLines);
        var exception = Assert.Throws<InvalidDataException>(() => block.ReadProfileContours().ToArray());
        Assert.Equal(LineOffset(lines, 27), exception.Offset);
        Assert.EndsWith(" line 27", exception.Message);
    }

    [Fact]
    public void ReadsBendAxesAndDistinguishesMissingRadiusFromZero()
    {
        string[] ka =
        [
            "KA",
            "  -2.5 0 11 8.5 -45.25 6.5",
            "  23 10 23 -10 60.5",
            "  34 -6 32 -6 -90 0",
        ];
        byte[] data = Synthetic.Nc1File(ka);
        var doc = Read(data);
        var block = doc.Blocks[1];

        Assert.Equal(ka.Skip(1), block.RawLines);
        Assert.Empty(block.Lines);
        Assert.Equal(
            [
                new Nc1Bend(-2.5m, 0, 11, 8.5m, -45.25m, 6.5m),
                new Nc1Bend(23, 10, 23, -10, 60.5m, null),
                new Nc1Bend(34, -6, 32, -6, -90, 0),
            ],
            block.ReadBends());
        Assert.All(doc.Blocks.Where(current => current != block), current => Assert.Empty(current.ReadBends()));
        string rebuilt = string.Concat(doc.Blocks.SelectMany(current => current.RawLines.Prepend(current.Code)).Select(line => line + "\r\n"));
        Assert.Equal(data, Encoding.ASCII.GetBytes(rebuilt));
    }

    [Theory]
    [InlineData("  10 2 10 8")]
    [InlineData("  10 2 10 8 90 2 7")]
    [InlineData("  10 2 10 8 90s 2")]
    [InlineData("  10 2 10.00 2.0 90 2")]
    public void InvalidBendStaysRawAndReportsItsRow(string row)
    {
        string[] lines = [.. Synthetic.Nc1Header(), "KA", "  1 2 1 4 -45", row, "EN"];
        var block = Read(Synthetic.Nc1(lines)).Blocks[1];

        Assert.Equal(row, block.RawLines[1]);
        var bends = block.ReadBends();
        var exception = Assert.Throws<InvalidDataException>(() => bends.ToArray());
        Assert.Equal(LineOffset(lines, 29), exception.Offset);
        Assert.EndsWith(" line 29", exception.Message);
    }

    [Fact]
    public void ReadsCutPlanesToleranceRangesAndCamberPointsInFileOrder()
    {
        byte[] data = Synthetic.Nc1File(
            ["SC", "  1.5 -2 3 -20 0 10", "  90 4 -5  20.5 0.25 0"],
            ["TO", "  -1.25 2.5", "  0 0"],
            ["UE", "  o20 3.125", "  v 25 -2", "  u 38 1", "  h 50 -0.5"]);
        var doc = Read(data);
        Assert.Equal(["ST", "SC", "TO", "UE", "EN"], doc.Blocks.Select(block => block.Code));
        Assert.Equal(
            [
                new Nc1CutPlane(new Nc1PlanePoint(1.5m, -2, 3), -20, 0, 10),
                new Nc1CutPlane(new Nc1PlanePoint(90, 4, -5), 20.5m, 0.25m, 0),
            ],
            doc.Blocks[1].ReadCutPlanes());
        Assert.Equal([new Nc1LengthTolerance(-1.25m, 2.5m), new Nc1LengthTolerance(0, 0)],
            doc.Blocks[2].ReadLengthTolerances());
        Assert.Equal(
            [
                new Nc1CamberPoint(Nc1Face.Top, 20, 3.125m),
                new Nc1CamberPoint(Nc1Face.Front, 25, -2),
                new Nc1CamberPoint(Nc1Face.Bottom, 38, 1),
                new Nc1CamberPoint(Nc1Face.Rear, 50, -0.5m),
            ],
            doc.Blocks[3].ReadCamberPoints());
        Assert.All(doc.Blocks, block => Assert.Empty(block.Lines));
        Assert.Empty(doc.Blocks[2].ReadCutPlanes());
        Assert.Empty(doc.Blocks[3].ReadLengthTolerances());
        Assert.Empty(doc.Blocks[1].ReadCamberPoints());
        string rebuilt = string.Concat(doc.Blocks.SelectMany(block => block.RawLines.Prepend(block.Code)).Select(line => line + "\r\n"));
        Assert.Equal(data, Encoding.ASCII.GetBytes(rebuilt));
    }

    [Theory]
    [InlineData("SC", "  0 0 0 -1 0 0", "  1 2 3 0 0 -0", "normal vector is zero")]
    [InlineData("SC", "  0 0 0 -1 0 0", "  1 2 3 4 5", "three normal components")]
    [InlineData("TO", "  -2 5", "  5 -2", "minimum exceeds its maximum")]
    [InlineData("TO", "  -2 5", "  -2 5o", "minimum and maximum tolerance")]
    [InlineData("UE", "  o 10 2", "  q10 2", "must use a standard face")]
    [InlineData("UE", "  o 10 2", "  10 2", "face letter and two camber coordinates")]
    public void InvalidSectionDataKeepsTheRawRowAndReportsItsLocation(string code, string validRow, string row, string message)
    {
        string[] lines = [.. Synthetic.Nc1Header(), code, validRow, row, "EN"];
        var block = Read(Synthetic.Nc1(lines)).Blocks[1];

        Assert.Equal(row, block.RawLines[1]);
        var entries = code switch
        {
            "SC" => block.ReadCutPlanes().Cast<object>(),
            "TO" => block.ReadLengthTolerances().Cast<object>(),
            _ => block.ReadCamberPoints().Cast<object>(),
        };
        using var enumerator = entries.GetEnumerator();
        Assert.True(enumerator.MoveNext());
        var exception = Assert.Throws<InvalidDataException>(() => enumerator.MoveNext());
        Assert.Contains(message, exception.Message);
        Assert.Equal(LineOffset(lines, 29), exception.Offset);
        Assert.EndsWith(" line 29", exception.Message);
    }

    [Fact]
    public void CommentsKeepTheirPhysicalPositionsAcrossHeaderAndGeometry()
    {
        var header = Synthetic.Nc1Header();
        header[1] = "**part.nc1";
        header.Insert(2, "** header comment");
        header.Insert(11, "**numeric fields start below");
        header.Add("** between blocks");
        string[] geometry = Synthetic.Nc1Rectangle();
        string[] input =
        [
            "** preliminary", "**", .. header,
            .. geometry.Take(2), "** inside AK", .. geometry.Skip(2),
            "BO", "** before hole", "  v10u11 6",
            "E2", "  0 0 10", "** inside frame", "  100 0 10", "  0 100 10",
            "I2", "** before first point", "  1u2 0", "  2 2 0", "** inside I2", "  1 3 0", "  1 2 0",
            "IN", "  Drawing : d:5", "** between information entries", "  Drawing : ",
            "EN", "** trailing comment",
        ];
        byte[] data = Synthetic.Nc1(input);
        using var stream = new MemoryStream(data);
        Assert.Equal(TdbFileKind.Nc1, TdbFile.DetectKind(stream));
        var doc = Assert.IsType<Nc1Document>(TdbFile.Open(stream));

        Assert.Equal(["** preliminary", "**"], doc.LeadingComments);
        Assert.Equal("part.nc1", doc.Comment);
        Assert.Equal(Synthetic.Nc1Fields, doc.Fields);
        Assert.Equal(3, doc.Blocks[0].LineNumber);
        Assert.Equal("** between blocks", doc.Blocks[0].RawLines[^1]);
        Assert.Equal(["ST", "AK", "BO", "E2", "I2", "IN", "EN"], doc.Blocks.Select(block => block.Code));
        Assert.Equal(5, doc.Blocks[1].ReadContourEntries().Count());
        Assert.Equal(6m, Assert.Single(doc.Blocks[2].ReadHoles()).Diameter);
        Assert.Equal(new Nc1PlanePoint(0, 100, 10), doc.Blocks[3].Plane!.YAxisPoint);
        Assert.Equal(4, doc.Blocks[4].ReadContourEntries().Count());
        Assert.Equal(
            [new Nc1InformationEntry("Drawing", "d:5"), new Nc1InformationEntry("Drawing", "")],
            doc.Blocks[5].ReadInformation());
        Assert.Equal(["** trailing comment"], doc.Blocks[^1].RawLines);
        Assert.Empty(doc.Warnings);

        var fileLines = doc.LeadingComments.Concat(doc.Blocks.SelectMany(block => block.RawLines.Prepend(block.Code)));
        string rebuilt = string.Concat(fileLines.Select(line => line + "\r\n"));
        Assert.Equal(data, Encoding.ASCII.GetBytes(rebuilt));
    }

    [Theory]
    [InlineData("  Area without a separator")]
    [InlineData("  : missing description")]
    public void InvalidInformationAfterACommentReportsItsPhysicalLocation(string row)
    {
        string[] lines = [.. Synthetic.Nc1Header(), "IN", "  Finish : Coat  A", "** comment", row, "EN"];
        var doc = Read(Synthetic.Nc1(lines));
        var block = doc.Blocks[1];
        using var entries = block.ReadInformation().GetEnumerator();

        Assert.True(entries.MoveNext());
        Assert.Equal(new Nc1InformationEntry("Finish", "Coat  A"), entries.Current);
        var exception = Assert.Throws<InvalidDataException>(() => entries.MoveNext());
        Assert.Equal(LineOffset(lines, 30), exception.Offset);
        Assert.EndsWith(" line 30", exception.Message);
        Assert.Equal(row, block.RawLines[2]);
        Assert.Empty(doc.Blocks[0].ReadInformation());
    }

    [Fact]
    public void CommentsDoNotHideInvalidInteriorGeometryOrDataAfterEn()
    {
        string[] interior = [.. Synthetic.Nc1Header(), "IK", "** skipped", "  v1 0 0", "** also skipped", "  u2 2 0", "EN"];
        var block = Read(Synthetic.Nc1(interior)).Blocks[1];
        var exception = Assert.Throws<InvalidDataException>(() => block.ReadContourEntries().ToArray());
        Assert.Equal(LineOffset(interior, 31), exception.Offset);
        Assert.EndsWith(" line 31", exception.Message);

        string[] trailing = [.. Synthetic.Nc1Header(), "EN", "** legal comment", "  invalid data"];
        Throws(Synthetic.Nc1(trailing), LineOffset(trailing, 29), 29);
    }

    [Fact]
    public void ACommentWithoutAnStBlockIsNotDetectedAsNc1()
    {
        using var stream = new MemoryStream(Synthetic.Nc1(["** heading", "not ST", "ST"]));
        Assert.Equal(TdbFileKind.Unknown, TdbFile.DetectKind(stream));
    }

    [Theory]
    [InlineData("A9")]
    [InlineData("B9")]
    [InlineData("I9")]
    [InlineData("S9")]
    public void NumberedGeometryRequiresAPrecedingDefinition(string code)
    {
        string[] lines = [.. Synthetic.Nc1Header(), code, "E9", "  0 0 0", "  100 0 0", "  0 100 0", "EN"];
        Throws(Synthetic.Nc1(lines), LineOffset(lines, 27), 27);
    }

    [Theory]
    [InlineData("  0 0")]
    [InlineData("  0 0u 0")]
    [InlineData("  0 0 0 0")]
    public void PlaneDefinitionRequiresPlainXyzCoordinates(string row)
    {
        string[] lines = [.. Synthetic.Nc1Header(), "E9", row, "  100 0 0", "  0 100 0", "EN"];
        Throws(Synthetic.Nc1(lines), LineOffset(lines, 28), 28);
    }

    [Theory]
    [InlineData(2, 27)]
    [InlineData(4, 31)]
    public void PlaneDefinitionRequiresExactlyThreeRows(int count, int errorLine)
    {
        string[] rows = ["  0 0 0", "  100 0 0", "  0 100 0", "  0 0 100"];
        string[] lines = [.. Synthetic.Nc1Header(), "E9", .. rows.Take(count), "EN"];
        Throws(Synthetic.Nc1(lines), LineOffset(lines, errorLine), errorLine);
    }

    [Theory]
    [InlineData("A9", "  v5 6 0")]
    [InlineData("B9", "  v5 6 8")]
    public void NumberedGeometryRowsOmitTheFaceLetter(string code, string row)
    {
        string[] lines = [.. Synthetic.Nc1Header(), "E9", "  0 0 0", "  100 0 0", "  0 100 0", code, row, "EN"];
        Throws(Synthetic.Nc1(lines), LineOffset(lines, 32), 32);
    }

    [Fact]
    public void InvalidNumberedInteriorContourRetainsItsRawRows()
    {
        const string row = "  v5 6 0";
        string[] lines = [.. Synthetic.Nc1Header(), "E9", "  0 0 0", "  100 0 0", "  0 100 0", "I9", row, "EN"];
        var block = Read(Synthetic.Nc1(lines)).Blocks[2];
        Assert.Equal([row], block.RawLines);
        var exception = Assert.Throws<InvalidDataException>(() => block.ReadContourEntries().ToArray());
        Assert.Equal(LineOffset(lines, 32), exception.Offset);
        Assert.EndsWith(" line 32", exception.Message);
    }

    [Fact]
    public void MinusZeroAndSuffixesAreKeptAsWritten()
    {
        string[] ak =
        [
            "AK",
            "  o      0s      0       0       0       0       0       0",
            "        100      0   12345      -0       6       0       0",
            "        100      0w      0       0       0       0       0",
            "          0      0       0       0       0       0       0",
        ];
        var doc = Read(Synthetic.Nc1File(ak, ["BO", "  u     10o     20      7", "  u     10u     30      7"]));
        var values = doc.Blocks[1].Lines;
        Assert.Equal(new Nc1Token("-0", 0m, null), values[1].Values[3]);
        Assert.Equal(new Nc1Token("0w", 0m, 'w'), values[2].Values[1]);
        Assert.Equal(new Nc1Token("0s", 0m, 's'), values[0].Values[0]);
        Assert.Equal(['o', 'u'], doc.Blocks[2].Lines.Select(l => l.Values[0].Suffix!.Value));
    }

    [Fact]
    public void DecimalNumbersAreAccepted()
    {
        string[] ak = [.. Synthetic.Nc1Rectangle()];
        ak[2] = "        100.5    0       0       0       0       0       0";
        var doc = Read(Synthetic.Nc1File(ak));
        Assert.Equal(100.5m, doc.Blocks[1].Lines[1].Values[0].Number);
    }

    [Fact]
    public void UnknownCodeIsKeptRaw()
    {
        var doc = Read(Synthetic.Nc1File(Synthetic.Nc1Rectangle(), ["XY", "  anything 1 2 3", "", "zz"]));
        var block = doc.Blocks[2];
        Assert.Equal("XY", block.Code);
        Assert.Equal(["  anything 1 2 3", "", "zz"], block.RawLines);
        Assert.Empty(block.Lines);
    }

    [Fact]
    public void RawLinesGiveTheFileBack()
    {
        byte[] data = Synthetic.Nc1File(Synthetic.Nc1Rectangle(), ["BO", "  v     20s     25      9"]);
        var doc = Read(data);
        string rebuilt = string.Concat(doc.Blocks.SelectMany(b => b.RawLines.Prepend(b.Code)).Select(l => l + "\r\n"));
        Assert.Equal(data, Encoding.ASCII.GetBytes(rebuilt));
    }

    [Fact]
    public void QuantityThatIsNotAnIntegerIsNull()
    {
        string[] fields = [.. Synthetic.Nc1Fields];
        fields[5] = "many";
        var doc = Read(Synthetic.Nc1([.. Synthetic.Nc1Header(fields), .. Synthetic.Nc1Rectangle(), "EN"]));
        Assert.Null(doc.Quantity);
    }

    [Fact]
    public void OpenContourGivesAWarning()
    {
        string[] ak = [.. Synthetic.Nc1Rectangle()];
        ak[^1] = "          0      1       0       0       0       0       0";
        var doc = Read(Synthetic.Nc1File(ak));
        string warning = Assert.Single(doc.Warnings);
        Assert.Contains("line 27", warning);
    }

    [Fact]
    public void SuffixesDoNotOpenAContour()
    {
        string[] ak = [.. Synthetic.Nc1Rectangle()];
        ak[^1] = "          0s     0w      0       0       0       0       0";
        Assert.Empty(Read(Synthetic.Nc1File(ak)).Warnings);
    }

    [Fact]
    public void NonAsciiByteIsRejectedAtItsOffset()
    {
        byte[] data = Synthetic.Nc1File(Synthetic.Nc1Rectangle());
        data[4] = 0xB2; // inside the comment on line 2
        Throws(data, 4, 2);
    }

    [Theory]
    [InlineData((byte)'\t')]
    [InlineData((byte)0)]
    [InlineData((byte)0x7F)]
    public void ControlByteIsRejected(byte control)
    {
        byte[] data = Synthetic.Nc1File(Synthetic.Nc1Rectangle());
        data[5] = control;
        Throws(data, 5, 2);
    }

    [Fact]
    public void LoneLineFeedIsRejected()
    {
        byte[] data = Synthetic.Nc1File(Synthetic.Nc1Rectangle());
        int crOfLine2 = Array.IndexOf(data, (byte)'\r', 4);
        data[crOfLine2] = (byte)' ';
        Throws(data, crOfLine2 + 1, 2);
    }

    [Fact]
    public void LoneCarriageReturnIsRejected()
    {
        byte[] data = Synthetic.Nc1File(Synthetic.Nc1Rectangle());
        int lfOfLine2 = Array.IndexOf(data, (byte)'\n', 4);
        data[lfOfLine2] = (byte)' ';
        Throws(data, lfOfLine2 - 1, 2);
    }

    [Fact]
    public void MissingFinalLineBreakIsRejected()
    {
        byte[] data = Synthetic.Nc1File(Synthetic.Nc1Rectangle());
        Throws(data[..^2], data.Length - 4, 33);
        Throws(data[..^1], data.Length - 2, 33); // the CR has no LF after it
    }

    [Fact]
    public void FirstNonCommentLineMustBeSt()
    {
        var lines = Synthetic.Nc1Header();
        lines[0] = "SX";
        Throws(Synthetic.Nc1([.. lines, .. Synthetic.Nc1Rectangle(), "EN"]), 0, 1);
        Throws([], 0, 1);
        Throws(Synthetic.Ascii("ST"), 0, 1); // not even one whole line: cut
    }

    [Fact]
    public void DataAfterEnIsRejected()
    {
        List<string> lines = [.. Synthetic.Nc1Header(), .. Synthetic.Nc1Rectangle(), "EN", "  x"];
        Throws(Synthetic.Nc1(lines), LineOffset(lines, 34), 34);
    }

    [Fact]
    public void EnMustBeTheLastBlock()
    {
        List<string> lines = [.. Synthetic.Nc1Header(), "EN", .. Synthetic.Nc1Rectangle()];
        Throws(Synthetic.Nc1(lines), LineOffset(lines, 28), 28);

        List<string> cut = [.. Synthetic.Nc1Header(), .. Synthetic.Nc1Rectangle()];
        byte[] data = Synthetic.Nc1(cut);
        Throws(data, data.Length, 33);
    }

    [Fact]
    public void SecondStBlockIsRejected()
    {
        List<string> lines = [.. Synthetic.Nc1Header(), .. Synthetic.Nc1Rectangle(), "ST", "EN"];
        Throws(Synthetic.Nc1(lines), LineOffset(lines, 33), 33);
    }

    [Theory]
    [InlineData(1, "*  part.nc1")] // the ST comment must start with "**"
    [InlineData(2, "")] // field 1 empty
    [InlineData(4, "x")] // field 3 without the two spaces
    [InlineData(10, "          ")] // field 9 blank
    [InlineData(10, "      12ab")] // field 9 not a number
    [InlineData(10, "   100  99x")] // invalid second length
    [InlineData(10, "  100 99 98")] // only two lengths fit
    [InlineData(21, "      1.5.")] // field 20 not a number
    [InlineData(21, "       -.5")] // field 20 not a number
    [InlineData(22, " x")] // nonempty piece text needs two spaces
    [InlineData(25, " ")] // a single space is not a piece text field
    public void BadStLayoutIsRejected(int index, string replacement)
    {
        var lines = Synthetic.Nc1Header();
        lines[index] = replacement;
        List<string> all = [.. lines, .. Synthetic.Nc1Rectangle(), "EN"];
        Throws(Synthetic.Nc1(all), LineOffset(all, index + 1), index + 1);
    }

    [Fact]
    public void StMustBeFollowedByABlockCode()
    {
        List<string> lines = [.. Synthetic.Nc1Header(), "  x", .. Synthetic.Nc1Rectangle(), "EN"];
        Throws(Synthetic.Nc1(lines), LineOffset(lines, 27), 27);
    }

    [Fact]
    public void FileThatEndsInsideStIsRejected()
    {
        var lines = Synthetic.Nc1Header().Take(10).ToList();
        byte[] data = Synthetic.Nc1(lines);
        Throws(data, data.Length, 11);
    }

    [Fact]
    public void NumberOutOfRangeIsRejected()
    {
        string[] ak = [.. Synthetic.Nc1Rectangle()];
        ak[2] = "        " + new string('9', 40) + "      0       0       0       0       0       0";
        List<string> lines = [.. Synthetic.Nc1Header(), .. ak, "EN"];
        Throws(Synthetic.Nc1(lines), LineOffset(lines, 29), 29);
    }

    [Theory]
    [InlineData(1, "  v      0u      0       0       0       0       0")] // 6 numbers
    [InlineData(1, "         0u      0       0       0       0       0       0")] // no label letter
    [InlineData(2, "        100      0       0       0       0       0")] // 6 numbers
    [InlineData(2, "  o    100      0       0       0       0       0       0")] // label letter on a later line
    [InlineData(2, "        100      0       0       0       0       0       x")] // not a number
    [InlineData(2, "        100      0       0       0       0       0      1ab")] // two letters
    [InlineData(2, "        100      -       0       0       0       0       0")] // lone minus
    public void BadAkLineIsRejected(int index, string replacement)
    {
        string[] ak = [.. Synthetic.Nc1Rectangle()];
        ak[index] = replacement;
        List<string> lines = [.. Synthetic.Nc1Header(), .. ak, "EN"];
        Throws(Synthetic.Nc1(lines), LineOffset(lines, 27 + index), 27 + index);
    }

    [Fact]
    public void EmptyAkBlockIsRejected()
    {
        List<string> lines = [.. Synthetic.Nc1Header(), "AK", "EN"];
        Throws(Synthetic.Nc1(lines), LineOffset(lines, 27), 27);
    }

    [Theory]
    [InlineData("  v     20s     25       9      1     l2")] // incomplete extension
    [InlineData("  v     20s     o25      9")] // two reference codes
    [InlineData("  v     20s     25")] // 3 tokens
    [InlineData("        20s     25       9      1")] // no label letter
    [InlineData("  vv    20s     25       9")] // label of two letters
    public void BadBoLineIsRejected(string line)
    {
        List<string> lines = [.. Synthetic.Nc1Header(), .. Synthetic.Nc1Rectangle(), "BO", line, "EN"];
        Throws(Synthetic.Nc1(lines), LineOffset(lines, 34), 34);
    }

    [Fact]
    public void OverlongLineIsRejected()
    {
        List<string> lines = [.. Synthetic.Nc1Header(), .. Synthetic.Nc1Rectangle(), "XY", new string('a', 4096), "EN"];
        Assert.Equal(4096, Read(Synthetic.Nc1(lines)).Blocks[2].RawLines[0].Length);

        lines[^2] = new string('a', 4097);
        Throws(Synthetic.Nc1(lines), LineOffset(lines, 34), 34);
    }

    [Fact]
    public void FileOverTheSizeLimitIsRejected()
    {
        var e = Assert.Throws<InvalidDataException>(() => Read(new byte[16 * 1024 * 1024 + 1]));
        Assert.Contains("16 MiB", e.Message);
    }

    [Fact]
    public void MalformedBoBlockWithManyLinesRejectsEarlyWithoutLargeAllocation()
    {
        var lines = new List<string>(Synthetic.Nc1Header());
        lines.AddRange(Synthetic.Nc1Rectangle());
        lines.Add("BO");
        for (int i = 0; i < 50_000; i++) lines.Add("");
        lines.Add("EN");
        byte[] data = Synthetic.Nc1(lines);

        long before = GC.GetAllocatedBytesForCurrentThread();
        var e = Assert.Throws<InvalidDataException>(() => Read(data));
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Contains("a BO line must start with a face letter", e.Message);
        Assert.True(allocated < 500_000, $"Allocated {allocated} bytes, expected < 500 KB");
    }
}
