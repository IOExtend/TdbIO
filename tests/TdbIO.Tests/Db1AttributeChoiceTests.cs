using System.Buffers.Binary;
using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public class Db1AttributeChoiceTests
{
    [Fact]
    public void ResolvesAStoredCodeByExactNameInsteadOfAnIdOrListIndex()
    {
        var schema = ReadSchema([(120, "OPTION_SHAPE")], [(151, 120, 0, 17, "j_trimmed"), (152, 120, 1, -8, "j_square")]);
        var document = ReadModel(
            Db1Section(38, 24, [1], (4, Association(113), 300, 301)),
            Db1Section(48, 44, [1], (4, AttributeValue(10, "OPTION_SHAPE", -8), 298, 298)));

        var result = Assert.Single(document.ReadAttributeChoices(schema));

        Assert.Equal(77, result.Assignment.FatherId);
        Assert.Equal(113, result.Assignment.NameId);
        Assert.Equal((300L, 301L), (result.Row.CreationTimeId, result.Row.DeletionTimeId));
        Assert.Equal((10, "OPTION_SHAPE", -8d), (result.Value.Id, result.Value.Name, result.Value.Value));
        Assert.Equal(120u, result.Definition.Id);
        Assert.Equal((1u, -8, "j_square"), (result.Choice.Index, result.Choice.ValueCode, result.Choice.Label));
    }

    [Theory]
    [InlineData("option_shape", -8, 0, 4, 4)]
    [InlineData("OPTION_SHAPE", -8.125, 0, 4, 4)]
    [InlineData("OPTION_SHAPE", -8, 1, 4, 4)]
    [InlineData("OPTION_SHAPE", 1, 0, 4, 4)]
    [InlineData("OPTION_SHAPE", -8, 0, 12, 4)]
    [InlineData("OPTION_SHAPE", -8, 0, 4, 12)]
    public void SkipsInactiveRowsAndValuesWithoutAnExactChoice(string name, double code, int type, byte assignmentMarker, byte valueMarker)
    {
        var schema = ReadSchema([(120, "OPTION_SHAPE")], [(151, 120, 1, -8, "j_square")]);
        var document = ReadModel(
            Db1Section(38, 24, [1], (assignmentMarker, Association(), 300, 301)),
            Db1Section(48, 44, [1], (valueMarker, AttributeValue(10, name, code, type), 298, 298)));

        Assert.Empty(document.ReadAttributeChoices(schema));
    }

    [Fact]
    public void SkipsDuplicateNamesCodesAndActiveValuesInsteadOfSelectingOne()
    {
        var definitions = new[] { (120u, "OPTION_SHAPE"), (121u, "OPTION_SHAPE") };
        var uniqueChoice = new[] { (151u, 120u, 0u, -8, "j_square") };
        var duplicateChoices = new[] { uniqueChoice[0], (152u, 120u, 1u, -8, "j_other") };
        var association = Db1Section(38, 24, [1], (4, Association(), 300, 301));
        var oneValue = Db1Section(48, 44, [1], (4, AttributeValue(10, "OPTION_SHAPE", -8), 298, 298));
        var twoValues = Db1Section(48, 44, [1], (4, AttributeValue(10, "OPTION_SHAPE", -8), 298, 298),
            (4, AttributeValue(10, "OPTION_SHAPE", 88), 299, 299));
        var model = ReadModel(association, oneValue);

        Assert.Empty(model.ReadAttributeChoices(ReadSchema(definitions, uniqueChoice)));
        Assert.Empty(model.ReadAttributeChoices(ReadSchema(definitions[..1], duplicateChoices)));
        Assert.Empty(ReadModel(association, twoValues)
            .ReadAttributeChoices(ReadSchema(definitions[..1], uniqueChoice)));
    }

    private static Db1Document ReadModel(params byte[][] sections) =>
        Db1Document.Create(Db1TablesPayload([Db1Section(null, 4, [1]), .. sections]));

    private static byte[] Association(int nameId = 0) =>
        Concat(Le32(41), Le32(10), Le32(77), Le32(0), Le32(0), Le32(nameId));

    private static byte[] AttributeValue(int id, string name, double code, int type = 0)
    {
        var row = new byte[44];
        BinaryPrimitives.WriteInt32LittleEndian(row, id);
        BinaryPrimitives.WriteInt32LittleEndian(row.AsSpan(4), type);
        BinaryPrimitives.WriteDoubleLittleEndian(row.AsSpan(8), code);
        Ascii(name).CopyTo(row, 16);
        return row;
    }

    private static DbvAttributeSchema ReadSchema((uint Id, string Name)[] definitions,
        (uint Id, uint AttributeId, uint Index, int Code, string Label)[] choices)
    {
        var definitionRows = definitions.Select(definition =>
        {
            var row = new byte[104];
            BinaryPrimitives.WriteUInt32LittleEndian(row, definition.Id);
            Ascii(definition.Name).CopyTo(row, 4);
            return ((byte)1, row, 0x401u, 0x401u);
        }).ToArray();
        var choiceRows = choices.Select(choice =>
        {
            var row = new byte[77];
            Concat(Le32(choice.Id), Le32(choice.AttributeId), Le32(choice.Index), Le32(choice.Code)).CopyTo(row, 0);
            Ascii(choice.Label).CopyTo(row, 16);
            return ((byte)1, row, 0x402u, 0x402u);
        }).ToArray();
        var parts = new DbvParts
        {
            Name = "Environment",
            Prologue = [1, 3, 0, 0, 0, 1],
            Sections =
            [
                DbvSection(104, [1, 1, 0, 0, 0, 0, 0, 1], definitionRows),
                DbvSection(77, [1, 1, 1, 0, 0, 0], choiceRows),
            ],
        };
        return Assert.IsType<DbvAttributeSchema>(DbvDocument.Create(parts.Build()).ReadAttributeSchema());
    }
}
