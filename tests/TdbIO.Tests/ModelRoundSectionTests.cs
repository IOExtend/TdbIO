using System.Text.Json;
using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public sealed class ModelRoundSectionTests
{
    [Theory]
    [InlineData("D", "23.5", 0, 23.5, 0.0)]
    [InlineData("D", "60", 50, 60.0, 0.0)]
    [InlineData("PD", "40*10", 10, 40.0, 20.0)]
    [InlineData("PD", "82.5*6.25", 0, 82.5, 70.0)]
    public void ResolvesTheStoredProfileFamilyAndParameters(string family, string parameters,
        int form, double outer, double inner)
    {
        var model = Open(family, parameters, form).ReadModel();
        Assert.Equal(new ModelRoundSection(outer, inner), Assert.Single(model.Parts).RoundSection);
        using var json = JsonDocument.Parse(model.ToJson());
        var section = json.RootElement.GetProperty("parts")[0].GetProperty("roundSection");
        Assert.Equal(outer, section.GetProperty("outerDiameter").GetDouble());
        Assert.Equal(inner, section.GetProperty("innerDiameter").GetDouble());
    }

    [Theory]
    [InlineData("PD", "40", 10)]
    [InlineData("PD", "40*30*6", 10)]
    [InlineData("PD", "40*20", 10)]
    [InlineData("PD", "40*0", 10)]
    [InlineData("D", "0", 0)]
    [InlineData("D", "40", 62)]
    [InlineData("", "D40", 0)]
    public void LeavesUnsupportedOrAmbiguousProfilesUnresolved(string family, string parameters, int form)
    {
        var model = Open(family, parameters, form).ReadModel();
        Assert.Null(Assert.Single(model.Parts).RoundSection);
    }

    private static Db1Document Open(string family, string parameters, int form)
    {
        var identity = new byte[72];
        Le32(15).CopyTo(identity, 0);
        Le32(2).CopyTo(identity, 28);
        var part = new byte[64];
        Le32(15).CopyTo(part, 0);
        Le32(33).CopyTo(part, 4);
        var attributes = new byte[372];
        Le32(33).CopyTo(attributes, 0);
        Le32(2).CopyTo(attributes, 4);
        Le32(form).CopyTo(attributes, 8);
        Ascii(family).CopyTo(attributes, 116);
        Le32(51).CopyTo(attributes, 180);
        byte[] pool = TextRow(51, 0, 0, Ascii(parameters))[1..46];

        byte[] data = Db1TablesPayload(
            Db1Section(null, 4, [1]),
            Db1Section(1, 72, [1], (4, identity, 1, 2)),
            Db1Section(10, 64, [1], (4, part, 1, 2)),
            Db1Section(44, 372, [1], (4, attributes, 1, 2)),
            Db1Section(50, 45, [1], (4, pool, 1, 2)));
        using var stream = new MemoryStream(Gzip(data));
        return Assert.IsType<Db1Document>(TdbFile.Open(stream));
    }
}
