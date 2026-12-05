using System.Text;
using Xunit;

namespace TdbIO.Tests;

public class ObjectGroupTests
{
    private const string Group = """
        TITLE_OBJECT_GROUP
        {
            Version= 1.05
            Count= 2
            SECTION_OBJECT_GROUP
            {
                1
                1
                co_part
                proCLASS
                albl_Class
                ==
                albl_Equals
                3
                0
                &&
            }
            SECTION_OBJECT_GROUP
            {
                0
                0
                TemplateCategory
                USER_FIELD
                USER_FIELD
                CUSTOM_OPERATOR
                Custom comparison
                "VALUE"
                1
                Empty
            }
        }
        """;

    [Fact]
    public void DetectsAndReadsSavedRuleFieldsWithoutAFileExtension()
    {
        string input = Group.Replace("VALUE", "Valu\u00e9", StringComparison.Ordinal);
        using var stream = new MemoryStream([.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(input)]);
        Assert.Equal(TdbFileKind.ObjectGroup, TdbFile.DetectKind(stream));
        Assert.Equal(0, stream.Position);

        var document = Assert.IsType<ObjectGroupDocument>(TdbFile.Open(stream));
        Assert.Equal("1.05", document.Version);
        Assert.Equal("utf-8", document.EncodingName);
        Assert.Collection(document.Rules,
            rule => Assert.Equal(new(1, true, "co_part", "proCLASS", "albl_Class", "==", "albl_Equals", "3", 0, "&&"), rule),
            rule => Assert.Equal(new(0, false, "TemplateCategory", "USER_FIELD", "USER_FIELD", "CUSTOM_OPERATOR",
                "Custom comparison", "\"Valu\u00e9\"", 1, "Empty"), rule));
    }

    [Theory]
    [InlineData("\r\n")]
    [InlineData("\n")]
    public void KeepsControlSeparatorsInsideAValue(string lineBreak)
    {
        string input = Group.ReplaceLineEndings(lineBreak).Replace("VALUE", "A\u0002B", StringComparison.Ordinal);
        using var stream = new MemoryStream(Encoding.ASCII.GetBytes(input));
        var document = Assert.IsType<ObjectGroupDocument>(TdbFile.Open(stream));
        Assert.Equal("\"A\u0002B\"", document.Rules[1].Value);
    }

    [Theory]
    [InlineData("Count= 2", "Count= 3")]
    [InlineData("Count= 2", "Count= 1")]
    [InlineData("Count= 2", "Count= 2147483647")]
    [InlineData("Count= 2", "Count= -1")]
    [InlineData("Count= 2", "Lines= 2")]
    [InlineData("SECTION_OBJECT_GROUP", "SECTION_UNKNOWN")]
    [InlineData("Empty", "Empty\n}")]
    public void RejectsMalformedOrInconsistentDefinitions(string from, string to)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(Group.Replace(from, to, StringComparison.Ordinal)));
        var error = Assert.Throws<InvalidDataException>(() => TdbFile.Open(stream));
        Assert.Contains(" line ", error.Message);
    }

    [Fact]
    public void RejectsAnUnsupportedVersion()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(Group.Replace("1.05", "2.00", StringComparison.Ordinal)));
        Assert.Equal(TdbFileKind.ObjectGroup, TdbFile.DetectKind(stream));
        Assert.Throws<NotSupportedException>(() => TdbFile.Open(stream));
    }

    [Fact]
    public void RejectsALongerIdentifierWithTheSamePrefix()
    {
        using var stream = new MemoryStream(Encoding.ASCII.GetBytes("TITLE_OBJECT_GROUP_EXTRA\n"));
        Assert.Equal(TdbFileKind.Unknown, TdbFile.DetectKind(stream, "example.VObjGrp"));
    }

    [Fact]
    public void MatchesBracketedBranchesAndIgnoresDisabledRows()
    {
        var rules = new ObjectGroupRule[]
        {
            Rule("co_object", "proOBJECT_TYPE", "==", "albl_Part", opening: 1),
            Rule("co_part", "proNAME", "==", "\"Roof\u0002panel\"\u0002SLAB*", closing: 1, connector: "||"),
            Rule("unsupported", "ignored", "==", "other", connector: "&&") with { Enabled = false },
            Rule("co_part", "proPROFILE", "==", "P100[*]10", opening: 1),
            Rule("co_part", "proCLASS", ">=", "4", closing: 1, connector: "Empty"),
        };
        var predicate = Assert.IsType<Predicate<ModelObject>>(Internal.ObjectGroupFilter.Compile(rules));

        Assert.True(predicate(Part("SLAB roof", "box", 1)));
        Assert.True(predicate(Part("Roof panel", "box", 1)));
        Assert.True(predicate(Part("plate", "P100*10", 4)));
        Assert.False(predicate(Part("Slab roof", "P100X10", 5)));
        Assert.False(predicate(Part("plate", "P100*10", 3)));
    }

    [Theory]
    [InlineData("==", false)]
    [InlineData("!=", true)]
    public void MatchesSavedObjectTypesForNativePartsBoltsWeldsAndReinforcement(string comparison, bool exclude)
    {
        var bar = new ModelReinforcement(default, 1, null, null, null);
        var generatedGroup = new ModelGeneratedReinforcementGroup(default, 1, null, null);
        var bolt = new ModelBolt(1, Guid.Empty, 9, 0, 1, null, null, null, null, [], []);
        var weld = new ModelWeld(2, Guid.Empty, 13, 0, 1, null, null, 0);
        var pour = new ModelPourObject(default, 1, null, null);
        var part = Part("BEAM", "box", 1);
        var cuttingOperand = Part("CUT", "box", 1);
        cuttingOperand.IsCuttingOperand = true;

        var rule = Rule("co_object", "proOBJECT_TYPE", comparison,
            "albl_Reinforcement_bar albl_BoltGroup albl_Weld albl_Pour_object albl_Part");
        var predicate = Assert.IsType<Predicate<ModelObject>>(Internal.ObjectGroupFilter.Compile([rule]));

        Assert.All(new ModelObject[] { bar, generatedGroup, bolt, weld, pour, part },
            item => Assert.Equal(!exclude, predicate(item)));
        Assert.Equal(exclude, predicate(cuttingOperand));
        Assert.Equal(exclude, predicate(new ModelObject(3, Guid.Empty, 1, 0, 1, null, null)));
        Assert.Null(Internal.ObjectGroupFilter.Compile([rule with { Value = "albl_Reinforcement_bar unknown" }]));
    }

    [Fact]
    public void PreservesUnresolvedTemplateValuesButHonorsDefiniteExclusions()
    {
        var rule = Rule("TemplateCategory", "MAINPART.NAME", "*CONTAINS*", "SLAB");
        var predicate = Assert.IsType<Predicate<ModelObject>>(Internal.ObjectGroupFilter.Compile([rule]));
        var assembly = new ModelAssembly(2, Guid.Empty, 3, 0, 0, null, "ASSEMBLY", "A", 1, 1, 0, 0);
        Assert.True(predicate(assembly));
        assembly.MainPart = Part("COLUMN", "box", 1);
        Assert.False(predicate(assembly));
        assembly.MainPart = Part("BASE SLAB", "box", 1);
        Assert.True(predicate(assembly));

        var requiredType = Rule("co_object", "proOBJECT_TYPE", "==", "albl_Assembly");
        predicate = Assert.IsType<Predicate<ModelObject>>(Internal.ObjectGroupFilter.Compile([requiredType, rule]));
        Assert.False(predicate(Part("SLAB", "box", 1)));
    }

    [Theory]
    [InlineData("TSD_STATUS", "New", "==", "New", true)]
    [InlineData("TSD_STATUS", "Updated", "==", "New", false)]
    [InlineData("TSD_STATUS", null, "!=", "New Updated Unchanged", true)]
    [InlineData("TSD_STATUS", "Unchanged", "!=", "New Updated Unchanged", false)]
    [InlineData("TEDDS_DOCUMENT", "Yes", "!=", "Yes", false)]
    [InlineData("TEDDS_DOCUMENT", null, "!=", "Yes", true)]
    public void MatchesStoredStringAttributesInIntegrationGroups(string property, string? stored, string operation,
        string value, bool expected)
    {
        var rule = Rule("co_part", property, operation, value);
        var predicate = Assert.IsType<Predicate<ModelObject>>(Internal.ObjectGroupFilter.Compile([rule]));
        var attributes = stored is null ? null : new Dictionary<string, string> { [property] = stored };
        Assert.Equal(expected, predicate(Part("BEAM", "box", 1, attributes)));
        Assert.False(predicate(new ModelObject(2, Guid.Empty, 5, 0, 1, null, null, attributes)));
    }

    [Fact]
    public void RejectsUnsupportedRulesAndUnbalancedExpressionsAsAWhole()
    {
        var rule = Rule("co_part", "proNAME", "==", "SLAB");
        Assert.Null(Internal.ObjectGroupFilter.Compile([rule, rule with { Category = "unsupported" }]));
        Assert.Null(Internal.ObjectGroupFilter.Compile([rule with { OpeningParentheses = 1 }]));
        Assert.Null(Internal.ObjectGroupFilter.Compile([rule with { Connector = "||" }, rule, rule]));
    }

    private static ObjectGroupRule Rule(string category, string property, string comparison, string value,
        int opening = 0, int closing = 0, string connector = "&&") =>
        new(opening, true, category, property, property, comparison, comparison, value, closing, connector);

    private static ModelPart Part(string name, string profile, int classNumber,
        IReadOnlyDictionary<string, string>? attributes = null) =>
        new(1, Guid.Empty, 2, 0, 1, null, null, name, profile, "Concrete", "P", 1, 1, classNumber, "",
            null, null, 100, null, stringAttributes: attributes);

}
