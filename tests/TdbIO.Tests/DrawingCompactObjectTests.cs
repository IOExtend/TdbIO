using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public sealed class DrawingCompactObjectTests
{
    private const int AssociationOrdinal = 16;
    private const int TextOrdinal = 17;
    private const int PluginOrdinal = 26;
    private const int PositionOrdinal = 32;
    private const int PreambleEnd = 26 + 7;

    [Fact]
    public void ReadsPluginReferencesAndTheirStoredNames()
    {
        byte[] text = Section(45, TextRow(101, 0, 2, Ascii("ExamplePlugin"))[..46]);
        byte[] plugins = Section(64, PluginRow(88, 101, 9), PluginRow(87, 101, 0));
        var drawing = Open((TextOrdinal, text), (PluginOrdinal, plugins));
        long firstRow = RowStart(PluginOrdinal) + text.Length - 8;

        Assert.Equal([new DrawingPluginReference(firstRow, 88, 101, 9),
            new DrawingPluginReference(firstRow + 65, 87, 101, 0)], drawing.ReadPluginReferences());
        var name = Assert.Single(drawing.ReadTextSection().Chains);
        Assert.All(drawing.ReadPluginReferences(), plugin => Assert.Equal(name.HeadId, plugin.NameTextHeadId));
        Assert.Equal(Ascii("ExamplePlugin"), name.Text.ToArray());
    }

    [Fact]
    public void ReadsStoredPositionPairsAndSelectsTheirAssociationType()
    {
        byte[] links = Section(32, AssociationRow(802, 264, 500, 96), AssociationRow(801, 311, 501, 96),
            AssociationRow(800, 311, 501, 97));
        byte[] positions = Section(120, PositionRow(96, -1.25, 20.5, 0, 0, 1), PositionRow(97, 3, 4, 5, -6, 20));
        var drawing = Open((AssociationOrdinal, links), (PositionOrdinal, positions));
        long firstLink = RowStart(AssociationOrdinal);
        long firstPosition = RowStart(PositionOrdinal) + links.Length - 8;

        Assert.Equal([new DrawingMarkPositionLink(firstLink + 33, 801, 501, 96),
            new DrawingMarkPositionLink(firstLink + 66, 800, 501, 97)], drawing.ReadMarkPositionLinks());
        Assert.Equal([new DrawingMarkPosition(firstPosition, 96, -1.25, 20.5, 0, 0, 1),
            new DrawingMarkPosition(firstPosition + 121, 97, 3, 4, 5, -6, 20)], drawing.ReadMarkPositions());
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void InvalidPositionCoordinateReportsTheFieldOffset(double value)
    {
        var drawing = Open((PositionOrdinal, Section(120, PositionRow(96, 1, 2, 3, value, 1))));
        var error = Assert.Throws<InvalidDataException>(() => drawing.ReadMarkPositions().ToArray());
        Assert.Equal(RowStart(PositionOrdinal) + 49L, error.Data["Offset"]);
    }

    [Fact]
    public void EmptySectionsReturnNoReferencesOrPositions()
    {
        var drawing = Open((AssociationOrdinal, Section(32)), (PluginOrdinal, Section(64)), (PositionOrdinal, Section(120)));
        Assert.Empty(drawing.ReadPluginReferences());
        Assert.Empty(drawing.ReadMarkPositionLinks());
        Assert.Empty(drawing.ReadMarkPositions());
    }

    [Fact]
    public void InvalidPluginWidthReportsTheWidthField()
    {
        var drawing = Open((PluginOrdinal, Section(63)));
        var error = Assert.Throws<InvalidDataException>(() => drawing.ReadPluginReferences().ToArray());
        Assert.Equal(RowStart(PluginOrdinal) - 4L, error.Data["Offset"]);
    }

    private static DrawingDocument Open(params (int Ordinal, byte[] Bytes)[] sections)
    {
        byte[][] content = Enumerable.Repeat(Section(7), PositionOrdinal + 1).ToArray();
        foreach (var (ordinal, bytes) in sections) content[ordinal] = bytes;
        byte[] payload = Concat(DrawingPayload()[..26], [0, 0, 0, 0x80, 0, 0, 0], Concat(content));
        return Assert.IsType<DrawingDocument>(TdbFile.Open(new MemoryStream(Gzip(payload))));
    }

    private static int RowStart(int ordinal) => PreambleEnd + 8 * (ordinal + 1);

    private static byte[] Section(int width, params byte[][] rows) => Concat(Le32(rows.Length), Le32(width), Concat(rows));

    private static byte[] PluginRow(uint id, uint name, uint view) =>
        Concat([4], Le32(id), Le32(name), Le32(view), new byte[52]);

    private static byte[] AssociationRow(uint id, uint type, uint mark, uint position) =>
        Concat([4], Le32(id), Le32(type), Le32(mark), new byte[16], Le32(position));

    private static byte[] PositionRow(uint id, double firstX, double firstY, double secondX, double secondY, uint field61) =>
        Concat([4], Le32(0), Le32(id), new byte[16], Double(firstX), Double(firstY), Double(secondX), Double(secondY),
            Le32(0), Le32(field61), new byte[56]);

    private static byte[] Double(double value) => Le64(BitConverter.DoubleToUInt64Bits(value));
}
