using System.Text;
using TdbIO.Internal;
using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public sealed class Db1ProjectInfoTests
{
    private const int DescriptionNameCode = 0x4238ce83;

    [Theory]
    [InlineData(1392)]
    [InlineData(1536)]
    public void ReadsTheActiveProjectRecordAndItsDescription(int size)
    {
        var body = new byte[size];
        Le32(41).CopyTo(body, 0);
        (int Offset, string Value)[] fields =
        [
            (8, "P123"), (90, "Projet Étage"), (172, "Builder"), (254, "Location"), (336, "Address"),
            (418, "Postal box"), (500, "Town"), (582, "Region"), (664, "Postal code"), (746, "Country"),
            (828, "Designer"), (910, "2030-04-12"), (992, "2031-06-25"), (1113, "Object"),
            (1195, "Info1"), (1277, "Info2"),
        ];
        foreach (var (offset, value) in fields)
            Encoding.Latin1.GetBytes(value).CopyTo(body, offset);
        var doc = Open(Encoding.Latin1,
            Db1Section(34, size, [1], (12, new byte[size], 1, 5), (4, body, 6, 9)),
            Db1Section(39, 24, [1],
                (4, Association(51, 4, 41), 6, 9),
                (12, Association(52, 4, 7), 6, 9),
                (4, Association(53, 5, 7), 6, 9)),
            Db1Section(49, 120, [1],
                (4, Description(4, "ProjectDescription", "Other"), 6, 9),
                (4, Description(5, "ProjectDescription", "Saved description"), 6, 9)));

        var info = Assert.IsType<Db1ProjectInfo>(doc.ReadProjectInfo());
        Assert.Equal(41, info.Id);
        Assert.Equal(body, info.Row.Body.ToArray());
        Assert.Equal(6L, info.Row.CreationTimeId);
        Assert.Equal(9L, info.Row.DeletionTimeId);
        Assert.Equal(fields.Select(field => field.Value),
            [info.ProjectNumber, info.Name, info.Builder, info.Location, info.Address, info.PostalBox,
                info.Town, info.Region, info.PostalCode, info.Country, info.Designer, info.StartDate,
                info.EndDate, info.Object, info.Info1, info.Info2]);
        Assert.Equal("Saved description", info.Description);
    }

    [Fact]
    public void ReturnsNoProjectInfoWhenTheActiveProjectRowIsMissingOrAmbiguous()
    {
        var doc = Open(null,
            Db1Section(34, 100, [1], (4, new byte[100], 1, 1)),
            Db1Section(34, 1392, [1], (12, new byte[1392], 1, 4)));
        Assert.Null(doc.ReadProjectInfo());

        doc = Open(null, Db1Section(34, 1392, [1], (4, new byte[1392], 1, 1)),
            Db1Section(34, 1536, [1], (4, new byte[1536], 1, 1)));
        Assert.Null(doc.ReadProjectInfo());
    }

    [Theory]
    [InlineData(4, "ProjectDescription", false, "")]
    [InlineData(12, "ProjectDescription", false, null)]
    [InlineData(4, "Other", false, null)]
    [InlineData(4, "ProjectDescription", true, null)]
    public void RequiresAUniqueActiveAndNamedDescriptionValue(int marker, string name, bool duplicate, string? expected)
    {
        var body = Description(4, name, "");
        var doc = Open(null,
            Db1Section(34, 1392, [1], (4, new byte[1392], 1, 1)),
            Db1Section(39, 24, [1], (4, Association(51, 4, 7), 1, 1)),
            Db1Section(49, 120, [1], ((byte)marker, body, 1, 2), (duplicate ? (byte)4 : (byte)12, body, 1, 2)));
        Assert.Equal(expected, Assert.IsType<Db1ProjectInfo>(doc.ReadProjectInfo()).Description);
    }

    [Fact]
    public void ReportsTheFileOffsetOfInvalidProjectText()
    {
        var body = new byte[1392];
        body[90] = (byte)'A';
        body[91] = 0xff;
        var doc = Open(new UTF8Encoding(false, true), Db1Section(34, 1392, [1], (4, body, 1, 1)));
        var row = Assert.Single(doc.ReadTables().Single(section => section.Key == 34).Rows);

        var error = Assert.Throws<InvalidDataException>(() => doc.ReadProjectInfo());

        Assert.Equal(row.Offset + 92, error.Data[FormatError.OffsetKey]);
    }

    private static Db1Document Open(Encoding? encoding, params byte[][] sections) =>
        Db1Document.Create(Db1TablesPayload([Db1Section(null, 4, [1]), .. sections]), encoding);

    private static byte[] Association(int id, int value, int owner) =>
        Concat(Le32(id), Le32(value), Le32(owner), Le32(0), Le32(0), Le32(DescriptionNameCode));

    private static byte[] Description(int id, string name, string text)
    {
        var body = new byte[120];
        Le32(id).CopyTo(body, 0);
        Ascii(name).CopyTo(body, 8);
        Ascii(text).CopyTo(body, 29);
        return body;
    }
}
