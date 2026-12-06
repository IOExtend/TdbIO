using System.Text;
using Xunit;

namespace TdbIO.Tests;

public class RectangularGridPresetTests
{
    [Fact]
    public void ReadsLegacyGridCoordinatesAndMagneticSetting()
    {
        using var stream = Open("""
            dia_grid_dialog.xcoord "100 2*400"
            dia_grid_dialog.ycoord "0 250"
            dia_grid_dialog.zcoord "150 300 100"
            dia_grid_dialog.xtext "A B"
            dia_grid_dialog.ytext "1 2"
            dia_grid_dialog.Magnetic 1
            dia_grid_dialog.MagneticEnabled 0
            dia_grid_dialog.Color 5
            """);

        Assert.Equal(TdbFileKind.RectangularGridPreset, TdbFile.DetectKind(stream, "grid.grd"));
        var preset = Assert.IsType<RectangularGridPresetDocument>(TdbFile.Open(stream, "grid.grd"));
        Assert.Equal(new GridAxisPosition[] { new(100, "A"), new(500, "B"), new(900, null) },
            preset.GetAxisPositions(GridAxis.X).ToArray());
        Assert.Equal([0, 250], preset.GetAxisPositions(GridAxis.Y).Select(position => position.Coordinate));
        Assert.Equal([150, 300, 100], preset.GetAxisPositions(GridAxis.Z).Select(position => position.Coordinate));
        Assert.True(preset.IsMagnetic);
        Assert.False(preset.MagneticEnabled);
        Assert.Equal("5", preset.Settings["Color"]);
        Assert.Null(preset.Origin);
        Assert.Null(preset.Extensions);
    }

    [Fact]
    public void ReadsDeclaredEncodingOriginAndExtensions()
    {
        var encoding = CodePagesEncodingProvider.Instance.GetEncoding(1252)!;
        using var stream = new MemoryStream(encoding.GetBytes("""
            encoding 1252
            Type 0
            xcoord "0"
            ycoord "0"
            zcoord "0"
            Name "Entrée"
            x0 20
            y0 -30
            z0 45
            xleft 100
            xright 200
            yleft 300
            yright 400
            zleft 500
            zright 600
            Magnetic 0
            FontSize 16
            """));

        Assert.Equal(TdbFileKind.RectangularGridPreset, TdbFile.DetectKind(stream, "grid.GRD"));
        var preset = Assert.IsType<RectangularGridPresetDocument>(TdbFile.Open(stream, "grid.GRD"));
        Assert.Equal("Entrée", preset.Name);
        Assert.Equal(new ModelVector3D(20, -30, 45), preset.Origin);
        Assert.Equal(new RectangularGridExtensions(100, 200, 300, 400, 500, 600), preset.Extensions);
        Assert.False(preset.IsMagnetic);
        Assert.Equal("16", preset.Settings["FontSize"]);
    }

    [Theory]
    [InlineData("dia_grid_dialog.Magnetic 5", "Magnetic")]
    [InlineData("dia_grid_dialog.xleft NaN", "xleft")]
    [InlineData("dia_grid_dialog.zcoord \"2\"", "repeated")]
    [InlineData("dia_grid_dialog.xtext unquoted", "quoted")]
    public void RejectsMalformedPresetFields(string field, string message)
    {
        using var stream = Open("""
            dia_grid_dialog.xcoord "0"
            dia_grid_dialog.ycoord "0"
            dia_grid_dialog.zcoord "0"
            """ + "\n" + field);

        Assert.Contains(message, Assert.Throws<InvalidDataException>(() => TdbFile.Open(stream, "grid.grd")).Message);
    }

    [Fact]
    public void DoesNotDetectAnUnrelatedEncodingHeader()
    {
        using var stream = Open("encoding 1252\nType 0\nName \"other\"");
        Assert.Equal(TdbFileKind.Unknown, TdbFile.DetectKind(stream, "grid.grd"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("grid.rgrd")]
    [InlineData("grid.rgd")]
    public void RequiresTheRectangularPresetFileName(string? name)
    {
        using var stream = Open("encoding 1252\nType 0\nxcoord \"50 100\"\nycoord \"0 15\"\nzcoord \"0\"");
        Assert.Equal(TdbFileKind.Unknown, TdbFile.DetectKind(stream, name));
    }

    private static MemoryStream Open(string text) => new(Encoding.UTF8.GetBytes(text));
}
