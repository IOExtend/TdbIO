using Xunit;

namespace TdbIO.Tests;

public sealed class TeklaClassPaletteTests
{
    [Theory]
    [InlineData(0, 0, 0, 0)]
    [InlineData(1, 157, 157, 169)]
    [InlineData(2, 231, 83, 92)]
    [InlineData(3, 91, 151, 35)]
    [InlineData(4, 30, 67, 131)]
    [InlineData(5, 32, 202, 157)]
    [InlineData(6, 255, 229, 0)]
    [InlineData(7, 146, 56, 177)]
    [InlineData(8, 181, 103, 51)]
    [InlineData(9, 192, 41, 141)]
    [InlineData(10, 174, 199, 102)]
    [InlineData(11, 12, 138, 207)]
    [InlineData(12, 175, 129, 192)]
    [InlineData(13, 244, 177, 0)]
    [InlineData(14, 61, 0, 163)]
    [InlineData(15, 157, 157, 169)]
    [InlineData(100, 231, 83, 92)]
    [InlineData(int.MaxValue, 157, 157, 169)]
    public void ReturnsTheDefaultClassColor(int classNumber, byte red, byte green, byte blue) =>
        Assert.Equal(new ObjectRepresentationRgb(red, green, blue), TeklaClassPalette.GetColor(classNumber));

    [Theory]
    [InlineData(-1)]
    [InlineData(int.MinValue)]
    public void NegativeNumbersHaveNoDefaultClassColor(int classNumber) =>
        Assert.Null(TeklaClassPalette.GetColor(classNumber));
}
