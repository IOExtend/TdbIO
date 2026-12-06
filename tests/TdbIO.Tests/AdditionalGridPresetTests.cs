using System.Text;
using Xunit;

namespace TdbIO.Tests;

public class AdditionalGridPresetTests
{
    internal const string Radial = """
        encoding 1252
        Type 0
        xcoord "350 2*200"
        ycoord "-25 2*15 -8"
        zcoord "300 -450 700"
        xtext "A B C"
        ytext "1 2"
        ztext "Low Middle High"
        Name "Ring"
        """;

    internal const string Line = """
        dia_grid_plane_dialog.Label "P 4"
        dia_grid_plane_dialog.DepthInViewPlane 4500
        dia_grid_plane_dialog.LineExtLeftBelow "100 125"
        dia_grid_plane_dialog.LineExtRightAbove "200 225"
        dia_grid_plane_dialog.MagneticGridPlaneEnable 1
        dia_grid_plane_dialog.MagneticGridPlane 1
        dia_grid_plane_dialog.DrwVisibilityEnabled 0
        dia_grid_plane_dialog.DrwVisibility 1
        dia_grid_plane_dialog.Color 5
        """;

    [Fact]
    public void ExpandsRadialIncrementsAndSignedAnglesAndPreservesAbsoluteElevations()
    {
        using var stream = Open(Radial);
        Assert.Equal(TdbFileKind.Unknown, TdbFile.DetectKind(stream));
        Assert.Equal(TdbFileKind.RectangularGridPreset, TdbFile.DetectKind(stream, "grid.grd"));
        Assert.Equal(TdbFileKind.RadialGridPreset, TdbFile.DetectKind(stream, "grid.RGRD"));
        var grid = Assert.IsType<RadialGridPresetDocument>(TdbFile.Open(stream, "grid.rgrd"));

        Assert.Equal("Ring", grid.Name);
        Assert.Equal([350d, 550d, 750d], grid.GetRadii().Select(x => x.Coordinate));
        Assert.Equal(new (double Degrees, string? Label)[] { (-25, "1"), (-10, "2"), (5, null), (-3, null) },
            grid.GetAngles());
        Assert.Equal([300d, -450d, 700d], grid.GetElevations().Select(x => x.Coordinate));
    }

    [Fact]
    public void ReadsGridLineValuesAndEnableSwitchesIndependently()
    {
        using var stream = Open(Line);
        Assert.Equal(TdbFileKind.GridLinePreset, TdbFile.DetectKind(stream, "grid.grdp"));
        Assert.Equal(TdbFileKind.Unknown, TdbFile.DetectKind(stream, "grid.grd"));
        var preset = Assert.IsType<GridLinePresetDocument>(TdbFile.Open(stream, "grid.grdp"));

        Assert.Equal("P 4", preset.Label);
        Assert.Equal(4500, preset.DepthInViewPlane);
        Assert.Equal((100d, 125d), preset.LeftBelow);
        Assert.Equal((200d, 225d), preset.RightAbove);
        Assert.True(preset.IsMagnetic);
        Assert.True(preset.MagneticEnabled);
        Assert.True(preset.DrawingVisibility);
        Assert.False(preset.DrawingVisibilityEnabled);
        Assert.Equal("5", preset.Settings["Color"]);
    }

    [Theory]
    [InlineData("LineExtLeftBelow \"200\"", "two numbers")]
    [InlineData("LineExtLeftBelow \"1 NaN\"", "finite")]
    [InlineData("DrwVisibility -1", "0 or 1")]
    public void RejectsMalformedGridLineSettings(string value, string error)
    {
        using var stream = Open("dia_grid_plane_dialog.Label \"\"\n" + "dia_grid_plane_dialog." + value);
        Assert.Contains(error, Assert.Throws<InvalidDataException>(() => TdbFile.Open(stream, "grid.grdp")).Message);
    }

    private static MemoryStream Open(string text) => new(Encoding.UTF8.GetBytes(text));
}
