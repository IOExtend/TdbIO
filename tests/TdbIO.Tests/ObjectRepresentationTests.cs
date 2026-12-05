using System.Text;
using Xunit;

namespace TdbIO.Tests;

public class ObjectRepresentationTests
{
    private const string Legacy = """
        REPRESENTATIONS
        {
        Version= 1.03
        Count= 1
        SECTION_UTILITY_LIMITS
        {
        0
        1
        2
        3
        }
        SECTION_OBJECT_REP
        {
        All
        -2
        10
        }
        SECTION_OBJECT_REP_BY_ATTRIBUTE
        {
        ATTRIBUTE_NAME
        }
        }
        """;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReadsBothStoredLayouts(bool custom)
    {
        string content = Legacy.Replace("ATTRIBUTE_NAME", "(SETTING\u0002NOT\u0002DEFINED)", StringComparison.Ordinal);
        if (custom)
        {
            content = content.Replace("1.03", "1.04", StringComparison.Ordinal)
                .Replace("\nAll\n-2\n", "\nTest\u0002group\n123456\n", StringComparison.Ordinal);
            content = content.Insert(content.LastIndexOf('}'), "SECTION_OBJECT_REP_RGB_VALUE\n{\n10\n24\n255\n}\n");
        }
        using var stream = new MemoryStream([.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(content)]);
        Assert.Equal(TdbFileKind.ObjectRepresentation, TdbFile.DetectKind(stream));
        var document = Assert.IsType<ObjectRepresentationDocument>(TdbFile.Open(stream));
        var rule = Assert.Single(document.Rules);
        Assert.Equal(custom ? "1.04" : "1.03", document.Version);
        Assert.Equal(custom ? "Test group" : "All", rule.GroupName);
        Assert.Equal(custom ? 123456 : -2, rule.ColorCode);
        Assert.Equal(10, rule.VisibilityCode);
        Assert.Null(rule.AttributeName);
        Assert.Equal(custom ? new ObjectRepresentationRgb(10, 24, 255) : (ObjectRepresentationRgb?)null, rule.Rgb);
        Assert.Equal([0d, 1, 2, 3], rule.UtilityLimits);
    }

    [Theory]
    [InlineData(-1, null)]
    [InlineData(0, 0)]
    [InlineData(1, 26)]
    [InlineData(2, 51)]
    [InlineData(3, 77)]
    [InlineData(4, 102)]
    [InlineData(5, 128)]
    [InlineData(6, 153)]
    [InlineData(7, 179)]
    [InlineData(8, 204)]
    [InlineData(9, 230)]
    [InlineData(10, 255)]
    [InlineData(11, null)]
    public void ExposesNativeVisibilityAsOpacity(int visibility, int? opacity)
    {
        var rule = new ObjectRepresentationRule("All", -2, visibility, null, null, []);
        Assert.Equal(opacity, (int?)rule.Opacity);
    }

    [Theory]
    [InlineData("Count= 1", "Count= 2")]
    [InlineData("Count= 1", "Count= -1")]
    [InlineData("1.03", "1.04")]
    [InlineData("ATTRIBUTE_NAME", "ATTRIBUTE_NAME\nEXTRA")]
    [InlineData("\n2\n", "\nNaN\n")]
    public void RejectsIncompleteOrInconsistentRows(string original, string replacement)
    {
        using var stream = new MemoryStream(Encoding.ASCII.GetBytes(Legacy.Replace(original, replacement, StringComparison.Ordinal)));
        var error = Assert.Throws<InvalidDataException>(() => TdbFile.Open(stream));
        Assert.Contains(" line ", error.Message);
    }

    [Fact]
    public void RejectsOutOfRangeCustomRgb()
    {
        string content = Legacy.Replace("1.03", "1.04", StringComparison.Ordinal)
            .Insert(Legacy.LastIndexOf('}'), "SECTION_OBJECT_REP_RGB_VALUE\n{\n-1\n0\n256\n}\n");
        using var stream = new MemoryStream(Encoding.ASCII.GetBytes(content));
        Assert.Contains("RGB", Assert.Throws<InvalidDataException>(() => TdbFile.Open(stream)).Message);
    }
}
