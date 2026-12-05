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
}
