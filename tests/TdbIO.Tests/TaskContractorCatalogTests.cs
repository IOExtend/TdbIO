using System.Text;
using Xunit;

namespace TdbIO.Tests;

public sealed class TaskContractorCatalogTests
{
    [Fact]
    public void ReadsExactCodesAndPreservesAnExplicitlyEmptyName()
    {
        using var input = Data("""
            <ContractorsList xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">
              <Contractor id="Contractor20" name="" />
              <Contractor id="Contractor10" name="Подрядчик" />
            </ContractorsList>
            """);
        var catalog = TaskContractorCatalog.Read(input);

        Assert.True(input.CanRead);
        Assert.Equal(["Contractor20", "Contractor10"], catalog.Contractors.Select(item => item.Code));
        Assert.Equal(string.Empty, catalog.FindByCode("Contractor20")?.Name);
        Assert.Equal("Подрядчик", catalog.FindByCode("Contractor10")?.Name);
        Assert.Null(catalog.FindByCode("contractor10"));
        Assert.Null(catalog.FindByCode(null));
    }

    [Theory]
    [InlineData("<WorktypesList />")]
    [InlineData("<!DOCTYPE ContractorsList><ContractorsList />")]
    [InlineData("<ContractorsList><Contractor name='Example' /></ContractorsList>")]
    [InlineData("<ContractorsList><Contractor id=' ' name='Example' /></ContractorsList>")]
    [InlineData("<ContractorsList><Contractor id='Code' /></ContractorsList>")]
    [InlineData("<ContractorsList><Contractor id='A' name='A' /><Contractor id='A' name='B' /></ContractorsList>")]
    [InlineData("<ContractorsList /><SecondRoot />")]
    public void RejectsMalformedCatalogs(string source)
    {
        using var input = Data(source);
        Assert.Throws<InvalidDataException>(() => TaskContractorCatalog.Read(input));
    }

    private static MemoryStream Data(string source) => new(Encoding.UTF8.GetBytes(source));
}
