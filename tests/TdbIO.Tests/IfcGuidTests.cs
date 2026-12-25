using System.Globalization;
using TdbIO.Internal;
using Xunit;

namespace TdbIO.Tests;

public sealed class IfcGuidTests
{
    [Fact]
    public void IfcGuid_ProducesStandard22CharGlobalId()
    {
        var guid = Guid.NewGuid();
        string ifcGuid = IfcGuid.ToIfcGuid(guid);
        Assert.Equal(22, ifcGuid.Length);

        // BuildingSMART IFC character set
        foreach (char c in ifcGuid)
        {
            Assert.True(
                char.IsAsciiLetterOrDigit(c) || c == '_' || c == '$',
                $"Character '{c}' is not valid in IFC GUID");
        }
    }

    [Fact]
    public void IfcGuid_DeterministicFromElementId()
    {
        string guid1 = IfcGuid.FromElementId(42, "Part");
        string guid2 = IfcGuid.FromElementId(42, "Part");
        string guidOther = IfcGuid.FromElementId(43, "Part");

        Assert.Equal(22, guid1.Length);
        Assert.Equal(guid1, guid2);
        Assert.NotEqual(guid1, guidOther);
    }

    [Theory]
    [InlineData("sv-SE")]
    [InlineData("fa-IR")]
    [InlineData("ru-RU")]
    public void IfcGuid_FromNegativeElementId_IsTheSameInEveryCulture(string cultureName)
    {
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            string expected = IfcGuid.FromElementId(-5, "Part");
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
            Assert.Equal(expected, IfcGuid.FromElementId(-5, "Part"));
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }
}
