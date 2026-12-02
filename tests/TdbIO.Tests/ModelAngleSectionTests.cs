using System.Text.Json;
using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public sealed class ModelAngleSectionTests
{
    [Theory]
    [InlineData("L", "100*6", 0, 100, 100, 6, 1)]
    [InlineData("L", "120.5*70*8", 10, 120.5, 70, 8, 1)]
    [InlineData("L", "100*6", 0, 100, 100, 6, 2)]
    public void ReadsNominalDimensionsAndSupportedOffsets(string prefix, string parameters, int form,
        double height, double width, double thickness, int plane)
    {
        var model = Open(prefix, parameters, form, plane).ReadModel();
        var part = Assert.Single(model.Parts);
        Assert.Equal(new ModelAngleSection(height, width, thickness), part.AngleSection);

        using var json = JsonDocument.Parse(model.ToJson());
        var item = json.RootElement.GetProperty("parts")[0];
        Assert.Equal(width, item.GetProperty("angleSection").GetProperty("width").GetDouble());
        if (plane == 1)
        {
            Assert.Equal(new ModelAngleSectionPlacement(30.25, -55.5, -10, 4.5), part.AngleSectionPlacement);
            Assert.Equal(-55.5, item.GetProperty("angleSectionPlacement").GetProperty("endOffset").GetDouble());
        }
        else
        {
            Assert.Null(part.AngleSectionPlacement);
            Assert.False(item.TryGetProperty("angleSectionPlacement", out _));
        }
    }

    [Theory]
    [InlineData("", "L100*6", 0)]
    [InlineData("L", "100*6", 60)]
    [InlineData("L", "100*6*7", 0)]
    [InlineData("L", "100*100", 0)]
    [InlineData("L", "100*20*5*2", 10)]
    public void UnsupportedProfileDoesNotPublishAngleGeometry(string prefix, string parameters, int form)
    {
        var part = Assert.Single(Open(prefix, parameters, form, 1).ReadModel().Parts);
        Assert.Null(part.AngleSection);
        Assert.Null(part.AngleSectionPlacement);
    }

    private static Db1Document Open(string prefix, string parameters, int form, int plane)
    {
        var identity = new byte[72];
        Le32(15).CopyTo(identity, 0);
        Le32(2).CopyTo(identity, 28);
        var part = new byte[64];
        Le32(15).CopyTo(part, 0);
        Le32(33).CopyTo(part, 4);
        Le32(52).CopyTo(part, 8);
        var attributes = new byte[372];
        Le32(33).CopyTo(attributes, 0);
        Le32(2).CopyTo(attributes, 4);
        Le32(form).CopyTo(attributes, 8);
        Ascii(prefix).CopyTo(attributes, 116);
        Le32(51).CopyTo(attributes, 180);
        byte[] pool = TextRow(51, 0, 0, Ascii(parameters))[1..46];
        var position = new byte[52];
        Le32(52).CopyTo(position, 0);
        Le32(BitConverter.SingleToInt32Bits(30.25f)).CopyTo(position, 4);
        Le32(BitConverter.SingleToInt32Bits(-55.5f)).CopyTo(position, 16);
        Le32(plane).CopyTo(position, 28);
        Le32(BitConverter.SingleToInt32Bits(-10)).CopyTo(position, 32);
        Le32(1).CopyTo(position, 44);
        Le32(BitConverter.SingleToInt32Bits(4.5f)).CopyTo(position, 48);

        byte[] data = Db1TablesPayload(
            Db1Section(null, 4, [1]),
            Db1Section(1, 72, [1], (4, identity, 1, 2)),
            Db1Section(10, 64, [1], (4, part, 1, 2)),
            Db1Section(44, 372, [1], (4, attributes, 1, 2)),
            Db1Section(50, 45, [1], (4, pool, 1, 2)),
            Db1Section(119, 52, [1], (4, position, 1, 2)));
        using var stream = new MemoryStream(Gzip(data));
        return Assert.IsType<Db1Document>(TdbFile.Open(stream));
    }
}
