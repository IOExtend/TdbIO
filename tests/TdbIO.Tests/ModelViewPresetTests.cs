using System.Text;
using Xunit;

namespace TdbIO.Tests;

public class ModelViewPresetTests
{
    [Fact]
    public void ReadsDeclaredEncodingAndSavedValuesIndependentlyOfEnableFlags()
    {
        const string text = """
            encoding 1252
            v1_floor 0
            v1_coordinate 0
            v1_name "Étage"
            v1_perspective 1
            v1_perspective_enable 0
            v1_depth_up 70.5
            v1_depth_down 200.25
            v1_depth_up_enable 1
            v1_depth_down_enable 0
            aViewFilter ""
            Representation "Concrete"
            ViewUpdateRepresentationEnable 1
            GridVisibility 0
            GridPlaneVisibility 1
            PourBreakVisibility 1
            RebarVisibility 1
            RebarInJointVisibility 0
            v1_view_type 8
            """;
        using var stream = new MemoryStream(Encoding.Latin1.GetBytes(text));
        Assert.Equal(TdbFileKind.ModelViewPreset, TdbFile.DetectKind(stream, "model.MVI"));
        Assert.Equal(TdbFileKind.Unknown, TdbFile.DetectKind(stream, "model.txt"));
        var preset = Assert.IsType<ModelViewPresetDocument>(TdbFile.Open(stream, "model.MVI"));

        Assert.Equal("windows-1252", preset.EncodingName);
        Assert.Equal("Étage", preset.ViewName);
        Assert.Equal("", preset.FilterName);
        Assert.Equal("Concrete", preset.RepresentationName);
        Assert.True(preset.RepresentationEnabled);
        Assert.Equal(ModelViewProjection.Perspective, preset.Projection);
        Assert.False(preset.ProjectionEnabled);
        Assert.Equal(70.5, preset.DepthUp);
        Assert.Equal(200.25, preset.DepthDown);
        Assert.True(preset.DepthUpEnabled);
        Assert.False(preset.DepthDownEnabled);
        Assert.False(preset.GridVisible);
        Assert.True(preset.GridPlanesVisible);
        Assert.True(preset.PourBreaksVisible);
        Assert.True(preset.ReinforcementVisible);
        Assert.False(preset.ReinforcementInsideComponentsVisible);
        Assert.Null(preset.PlanePoints);
        Assert.Equal("8", preset.Settings["v1_view_type"]);
    }

    [Fact]
    public void ReadsLegacyPrefixedPlaneCoordinatesWithoutNormalizingThem()
    {
        const string text = """
            dia_model_view_attr.v1_floor 0
            dia_model_view_attr.v1_perspective 0
            dia_model_view_attr.v1_xyz_enable 1
            dia_model_view_attr.v1_x1 10
            dia_model_view_attr.v1_y1 20
            dia_model_view_attr.v1_z1 -3
            dia_model_view_attr.v1_x2 110
            dia_model_view_attr.v1_y2 20
            dia_model_view_attr.v1_z2 -4
            dia_model_view_attr.v1_x3 10
            dia_model_view_attr.v1_y3 120
            dia_model_view_attr.v1_z3 -5
            """;
        using var stream = new MemoryStream(Synthetic.Ascii(text));
        var preset = Assert.IsType<ModelViewPresetDocument>(TdbFile.Open(stream, "model.mvi"));

        Assert.Equal(ModelViewProjection.Orthographic, preset.Projection);
        Assert.True(preset.PlanePointsEnabled);
        Assert.Equal((new ModelVector3D(10, 20, -3), new ModelVector3D(110, 20, -4),
            new ModelVector3D(10, 120, -5)), preset.PlanePoints);
        Assert.Null(preset.DepthUpEnabled);
        Assert.Null(preset.FilterName);
        Assert.DoesNotContain("dia_model_view_attr.v1_x1", preset.Settings.Keys);
    }

    [Fact]
    public void IncompletePlaneAndMissingProjectionRemainUnset()
    {
        using var stream = new MemoryStream(Synthetic.Ascii("v1_floor 0\nv1_x1 10\nv1_xyz_enable 1\n"));
        var preset = Assert.IsType<ModelViewPresetDocument>(TdbFile.Open(stream, "model.mvi"));
        Assert.Equal(ModelViewProjection.Unknown, preset.Projection);
        Assert.Null(preset.PlanePoints);
        Assert.True(preset.PlanePointsEnabled);
    }

    [Theory]
    [InlineData("GridVisibility 2", "GridVisibility")]
    [InlineData("v1_depth_down NaN", "v1_depth_down")]
    [InlineData("v1_name unquoted", "v1_name")]
    [InlineData("dia_model_view_attr.v1_floor 2", "repeated")]
    public void RejectsInvalidValuesAndDuplicateNormalizedKeys(string line, string message)
    {
        using var stream = new MemoryStream(Synthetic.Ascii($"v1_floor 0\n{line}\n"));
        Assert.Contains(message, Assert.Throws<InvalidDataException>(() => TdbFile.Open(stream, "model.mvi")).Message);
    }

    [Fact]
    public void ExtensionAloneDoesNotIdentifyTheFormat()
    {
        using var stream = new MemoryStream(Synthetic.Ascii("encoding 1252\nType 0\n"));
        Assert.Equal(TdbFileKind.Unknown, TdbFile.DetectKind(stream, "model.mvi"));
    }
}
