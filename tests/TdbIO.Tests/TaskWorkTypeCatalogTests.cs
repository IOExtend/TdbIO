using System.Text;
using Xunit;

namespace TdbIO.Tests;

public sealed class TaskWorkTypeCatalogTests
{
    [Fact]
    public void ReadsAndResolvesDefinitionsInFileOrder()
    {
        using var stream = Data("""
            <WorktypesList>
              <Worktype id="Work20" name="Plastering">
                <Consumption>9.5</Consumption><ReportProperty>AREA</ReportProperty><Time>2</Time>
                <UdaNameForActual>ACTUAL_A</UdaNameForActual><UdaNameForActualEnd>ACTUAL_B</UdaNameForActualEnd>
                <UdaNameForPlanned>PLANNED_A</UdaNameForPlanned><UdaNameForPlannedEnd>PLANNED_B</UdaNameForPlannedEnd>
              </Worktype>
              <Worktype id="Work10" name="Scaffolding"><Time>0</Time></Worktype>
            </WorktypesList>
            """);

        var catalog = TaskWorkTypeCatalog.Read(stream);
        Assert.True(stream.CanRead);
        Assert.Equal(["Work20", "Work10"], catalog.WorkTypes.Select(item => item.Code));
        var workType = Assert.IsType<TaskWorkType>(catalog.FindByCode("Work20"));
        Assert.Equal("Plastering", workType.Name);
        Assert.Equal("AREA", workType.ReportProperty);
        Assert.Equal(9.5, workType.Quantity);
        Assert.Equal(2, workType.Hours);
        Assert.Equal(4.75, workType.QuantityPerHour);
        Assert.Equal("ACTUAL_A", workType.ActualStartAttribute);
        Assert.Equal("ACTUAL_B", workType.ActualEndAttribute);
        Assert.Equal("PLANNED_A", workType.PlannedStartAttribute);
        Assert.Equal("PLANNED_B", workType.PlannedEndAttribute);
        Assert.Null(catalog.FindByCode("Work10")!.QuantityPerHour);
        Assert.Null(catalog.FindByCode("work20"));
        Assert.Null(catalog.FindByCode(null));
    }

    [Theory]
    [InlineData("<Other />")]
    [InlineData("<!DOCTYPE WorktypesList><WorktypesList />")]
    [InlineData("<WorktypesList><Worktype name='A' /></WorktypesList>")]
    [InlineData("<WorktypesList><Worktype id='A' name='A' /><Worktype id='A' name='B' /></WorktypesList>")]
    [InlineData("<WorktypesList><Worktype id='A' name='A'><Time>NaN</Time></Worktype></WorktypesList>")]
    [InlineData("<WorktypesList><Worktype id='A' name='A'><Time>1</Time><Time>2</Time></Worktype></WorktypesList>")]
    public void RejectsMalformedDefinitions(string source)
    {
        using var stream = Data(source);
        Assert.Throws<InvalidDataException>(() => TaskWorkTypeCatalog.Read(stream));
    }

    private static MemoryStream Data(string source) => new(Encoding.UTF8.GetBytes(source));
}
