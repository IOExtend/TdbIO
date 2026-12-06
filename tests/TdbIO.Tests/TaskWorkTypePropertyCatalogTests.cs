using System.Text;
using Xunit;

namespace TdbIO.Tests;

public sealed class TaskWorkTypePropertyCatalogTests
{
    [Fact]
    public void ReadsUnitsAndResolvesEitherNameInFileOrder()
    {
        using var stream = Xml("""
            <ModelOrganizeProperties>
              <PresentedProperties Display_name="Rate" REPORT_property_name="WEIGHT / COUNT"
                Display_type="kg/item" Property_type="calc" Hidden="true" />
              <PresentedProperties Display_name="WEIGHT / COUNT" REPORT_property_name="EXTERNAL.NetWeight"
                Display_type="ton" Property_type="kg" Hidden="0" />
              <PresentedProperties Display_name="Rate" REPORT_property_name="OTHER"
                Display_type="" Property_type="pcs" Hidden="1" />
            </ModelOrganizeProperties>
            """);

        var catalog = TaskWorkTypePropertyCatalog.Read(stream);

        var entries = catalog.Properties;
        Assert.Equal(3, entries.Count);
        Assert.Equal(new("Rate", "WEIGHT / COUNT", "kg/item", "calc", true), entries[0]);
        Assert.Equal(new("WEIGHT / COUNT", "EXTERNAL.NetWeight", "ton", "kg", false), entries[1]);
        Assert.Equal(new("Rate", "OTHER", "", "pcs", true), entries[2]);
        Assert.Same(entries[0], catalog.FindByName("Rate"));
        Assert.Same(entries[0], catalog.FindByName("WEIGHT / COUNT"));
        Assert.Same(entries[1], catalog.FindByName("EXTERNAL.NetWeight"));
        Assert.Same(entries[2], catalog.FindByName("OTHER"));
        Assert.Null(catalog.FindByName("rate"));
        Assert.Null(catalog.FindByName(null));
        Assert.True(stream.CanRead);
    }

    [Theory]
    [InlineData("<WorktypesList />")]
    [InlineData("<ModelOrganizeProperties><PresentedProperties /></ModelOrganizeProperties>")]
    [InlineData("""
        <ModelOrganizeProperties><PresentedProperties Display_name="Rate" REPORT_property_name="AREA"
          Property_type="m2" Hidden="false" /></ModelOrganizeProperties>
        """)]
    [InlineData("""
        <ModelOrganizeProperties><PresentedProperties Display_name="Rate" REPORT_property_name="AREA"
          Display_type="m2" Property_type="m2" Hidden="unexpected" /></ModelOrganizeProperties>
        """)]
    [InlineData("<!DOCTYPE ModelOrganizeProperties []><ModelOrganizeProperties />")]
    public void RejectsMalformedDefinitions(string input)
    {
        using var stream = Xml(input);
        Assert.Throws<InvalidDataException>(() => TaskWorkTypePropertyCatalog.Read(stream));
    }

    private static MemoryStream Xml(string value) => new(Encoding.UTF8.GetBytes(value));
}
