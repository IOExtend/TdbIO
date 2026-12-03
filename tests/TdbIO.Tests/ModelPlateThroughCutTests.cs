using Xunit;

namespace TdbIO.Tests;

public sealed class ModelPlateThroughCutTests
{
    private static readonly ModelPlateGeometry Plate = new(4, new(0, 0, 1),
        [new(-5, -5, -2), new(25, -5, -2), new(25, 10, -2), new(-5, 10, -2)],
        [new(-5, -5, 2), new(25, -5, 2), new(25, 10, 2), new(-5, 10, 2)]);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ResolvesBothSectionsOfAnInclinedToolInMillimetres(bool reverse)
    {
        ModelVector3D[] near = [new(0, 0, -8), new(8, 0, -14), new(8, 5, -14), new(0, 5, -8)];
        ModelVector3D[] far = [new(15, 0, 12), new(23, 0, 6), new(23, 5, 6), new(15, 5, 12)];
        var prism = reverse
            ? new ModelPlateGeometry(25, new(-0.6, 0, -0.8), far, near)
            : new ModelPlateGeometry(25, new(0.6, 0, 0.8), near, far);
        var operation = Cut(prism);

        Assert.True(operation.IsPolygonalContourCut);
        Assert.Same(prism, operation.ResolveContourCutGeometry());
        var resolved = Assert.IsType<ModelPlateThroughCutGeometry>(operation.ResolvePlateThroughCutGeometry(Plate));
        Assert.Equal([new(7.5, 0, 2), new(20, 0, 2), new(20, 5, 2), new(7.5, 5, 2)], resolved.PositiveFaceContour);
        Assert.Equal(new ModelVector3D(-3, 0, 0), resolved.InPlaneShiftToNegativeFace);
    }

    [Theory]
    [InlineData(12, 11, true)]
    [InlineData(2, 11, false)]
    [InlineData(1, 11, false)]
    [InlineData(12, 38, false)]
    public void ResolvesOnlyThroughCrossingsOfPartCutOperands(double top, int relationType, bool crosses)
    {
        var prism = new ModelPlateGeometry(top + 8, new(0, 0, 1),
            [new(0, 0, -8), new(8, 0, -8), new(8, 5, -8), new(0, 5, -8)],
            [new(0, 0, top), new(8, 0, top), new(8, 5, top), new(0, 5, top)]);
        var operation = Cut(prism, relationType);
        var cut = operation.ResolvePlateThroughCutGeometry(Plate);

        Assert.Equal(relationType == 11, operation.IsPolygonalContourCut);
        Assert.Equal(crosses, cut is not null);
        if (cut is not null)
        {
            Assert.Null(cut.InPlaneShiftToNegativeFace);
            Assert.Equal([new(0, 0, 2), new(8, 0, 2), new(8, 5, 2), new(0, 5, 2)], cut.PositiveFaceContour);
        }
    }

    private static ModelPartGeometryOperation Cut(ModelPlateGeometry geometry, int relationType = 11)
    {
        var operand = new ModelPart(15, Guid.Empty, 11, 1, 1, null, null, "", "BL", "", "", 1, 0, 0, "",
            null, null, 0, null) { CenteredPlateGeometry = geometry };
        return new(new(1, relationType, 14, operand.Id, "", 0), operand);
    }
}
