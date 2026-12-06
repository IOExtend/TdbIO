using System.Text;
using Xunit;

namespace TdbIO.Tests;

public sealed class XsUserSettingsTests
{
    [Theory]
    [InlineData("PHAS 7", 7)]
    [InlineData("\uFEFFREFE ignored\r\n\tPHAS\t123 \r\nVIEWS 0\n", 123)]
    [InlineData("OTHER 1\nPHAS 0\nPHASE 2", 0)]
    [InlineData("", null)]
    [InlineData("\uFEFF\r\nREFE malformed\nPHASE 12", null)]
    public void ReadsOnlyTheSavedPhaseRecord(string input, int? expected)
    {
        Assert.Equal(expected, XsUserSettings.ReadCurrentPhaseNumber(Encoding.UTF8.GetBytes(input)));
    }

    [Theory]
    [InlineData("PHAS")]
    [InlineData("PHAS no")]
    [InlineData("PHAS 2147483648")]
    [InlineData("PHAS 3.5")]
    [InlineData("PHAS 3 5")]
    public void InvalidPhaseReportsItsOffsetAndLine(string record)
    {
        const string header = "\uFEFF\r\nOTHER 1\n";
        var input = Encoding.UTF8.GetBytes(header + record);
        var error = Assert.Throws<InvalidDataException>(() => XsUserSettings.ReadCurrentPhaseNumber(input));
        Assert.Equal((long)Encoding.UTF8.GetByteCount(header), error.Data["Offset"]);
        Assert.EndsWith("line 3", error.Message);
    }

    [Fact]
    public void RepeatedPhaseReportsTheSecondRecord()
    {
        var error = Assert.Throws<InvalidDataException>(() => XsUserSettings.ReadCurrentPhaseNumber("PHAS 3\nPHAS 3"u8));
        Assert.Equal(7L, error.Data["Offset"]);
        Assert.EndsWith("line 2", error.Message);
    }
}
