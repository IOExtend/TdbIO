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

    [Fact]
    public void EvaluatesTheSavedObjectGroupInTheNativeModel()
    {
        string content = Legacy.Replace("All", "Parts", StringComparison.Ordinal)
            .Replace("\n10\n", "\n3\n", StringComparison.Ordinal)
            .Replace("ATTRIBUTE_NAME", "(SETTING\u0002NOT\u0002DEFINED)", StringComparison.Ordinal);
        var representation = ObjectRepresentationDocument.Create(Encoding.ASCII.GetBytes(content), null);
        var evaluator = representation.CreateEvaluator(Groups());

        Assert.Equal(ObjectRepresentationIssue.None, evaluator.Issue);
        Assert.Equal(new ObjectRepresentationAppearance(null, 77), evaluator.Evaluate(Part()));
        Assert.Null(evaluator.Evaluate(new ModelObject(2, Guid.Empty, 5, 0, 1, null, null)));
    }

    [Fact]
    public void CombinesAnEarlierOpacityWithALaterColorAndSkipsAnAsIsVisibilityRow()
    {
        var explicitColor = new ObjectRepresentationRgb(224, 81, 141);
        var evaluator = ObjectRepresentationEvaluator.Create(
            [new("Missing", 99, -1, "IgnoredAttribute", null, []),
             new("Parts", -1, 5, null, null, []),
             new("All", 12345, 3, null, explicitColor, [])], Groups());

        Assert.Equal(ObjectRepresentationIssue.None, evaluator.Issue);
        Assert.Equal(new ObjectRepresentationAppearance(explicitColor, 128), evaluator.Evaluate(Part()));
        Assert.Equal(new ObjectRepresentationAppearance(explicitColor, 77),
            evaluator.Evaluate(new ModelObject(2, Guid.Empty, 5, 0, 1, null, null)));
    }

    [Theory]
    [InlineData("Parts", 5, ObjectRepresentationIssue.UnresolvedGroup)]
    [InlineData("All", 11, ObjectRepresentationIssue.UnsupportedVisibility)]
    public void ReportsAnUnusableRepresentationBeforeApplyingAnyRules(string group, int visibility,
        ObjectRepresentationIssue issue)
    {
        var evaluator = ObjectRepresentationEvaluator.Create(
            [new("All", -2, 7, null, null, []), new(group, -2, visibility, null, null, [])], null);

        Assert.Equal(issue, evaluator.Issue);
        Assert.Null(evaluator.Evaluate(Part()));
    }

    [Fact]
    public void PreservesTheOpacityOfAnUnsupportedColorSetting()
    {
        var evaluator = ObjectRepresentationEvaluator.Create(
            [new("All", -1, 5, "CustomProperty", new(224, 81, 141), [])], null);

        Assert.Equal(ObjectRepresentationIssue.UnsupportedColor, evaluator.Issue);
        Assert.Equal(new ObjectRepresentationAppearance(null, 128), evaluator.Evaluate(Part()));
    }

    private static ModelPart Part() => new(1, Guid.Empty, 2, 0, 1, null, null, "BEAM", "box", "Concrete",
        "P", 1, 1, 1, "", null, null, 100, null);

    private static IReadOnlyDictionary<string, ObjectGroupDocument> Groups()
    {
        string text = """
            TITLE_OBJECT_GROUP
            {
                Version= 1.05
                Count= 1
                SECTION_OBJECT_GROUP
                {
                    0
                    1
                    co_object
                    proOBJECT_TYPE
                    albl_Object_type
                    ==
                    albl_Equals
                    albl_Part
                    0
                    Empty
                }
            }
            """;
        return new Dictionary<string, ObjectGroupDocument>
        {
            ["Parts"] = ObjectGroupDocument.Create(Encoding.ASCII.GetBytes(text), null),
        };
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
