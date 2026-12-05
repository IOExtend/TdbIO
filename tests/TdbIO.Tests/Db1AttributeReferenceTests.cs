using System.Text;
using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public class Db1AttributeReferenceTests
{
    [Fact]
    public void UsesAnExistingValueAndRecoversUnlinkedNamesFromHistoricalValueRows()
    {
        var doc = Model(
            Db1Section(38, 24, [1], (4, Reference(1, 20, 100, 19), 200, 200),
                (4, Reference(2, 21, 101, 2885685993), 201, 201),
                (12, Reference(5, 99, 105, 19), 204, 209)),
            Db1Section(39, 24, [1], (4, Reference(3, 22, 102, 809301192), 202, 202),
                (4, Reference(4, 23, 103, 11), 203, 203)),
            Db1Section(48, 44, [1], (4, Value(44, 16, 20, Ascii("SAVED_TEXT")), 100, 100),
                (12, Value(44, 16, 21, Ascii("KNOWN_CODE")), 101, 104)),
            Db1Section(49, 120, [1], (12, Value(120, 8, 22, [0xC9, .. Ascii("VALUE")]), 102, 104)));

        var entries = doc.ReadAttributeReferences().ToArray();

        Assert.Equal([38, 38, 39, 39], entries.Select(x => x.TableKey));
        Assert.Equal([100, 101, 102, 103], entries.Select(x => x.ObjectId));
        Assert.Equal(["SAVED_TEXT", "KNOWN_CODE", "ÉVALUE", null], entries.Select(x => x.Name));
        Assert.Equal(19u, entries[0].NameCode);
        Assert.Equal(20, entries[0].ValueId);
        Assert.Equal(100L, entries[0].ValueRow!.Value.CreationTimeId);
        Assert.All(entries.Skip(1), entry => Assert.Null(entry.ValueRow));
    }

    [Fact]
    public void UsesAnOptionalEnvironmentNameWithoutSupplyingAValue()
    {
        var doc = Model(Db1Section(38, 24, [1], (4, Reference(1, 99, 100, 2509961995), 200, 200)));
        var schema = Schema("SCHEMA_CODE");

        Assert.Null(Assert.Single(doc.ReadAttributeReferences()).Name);
        var entry = Assert.Single(doc.ReadAttributeReferences(schema));
        Assert.Equal("SCHEMA_CODE", entry.Name);
        Assert.Equal(99, entry.ValueId);
        Assert.Null(entry.ValueRow);
    }

    [Fact]
    public void DoesNotChooseBetweenDifferentNamesWithTheSameCode()
    {
        const uint collision = 1144689782;
        var doc = Model(
            Db1Section(38, 24, [1], (4, Reference(1, 20, 100, collision), 200, 200),
                (4, Reference(2, 21, 101, collision), 201, 201)),
            Db1Section(48, 44, [1], (4, Value(44, 16, 20, Ascii("ATTR_MOOTCBOOJ")), 100, 100)));
        var entries = doc.ReadAttributeReferences(Schema("ATTR_RRRWCNWQN")).ToArray();

        Assert.Equal("ATTR_MOOTCBOOJ", entries[0].Name);
        Assert.NotNull(entries[0].ValueRow);
        Assert.Null(entries[1].Name);
        Assert.Null(entries[1].ValueRow);
    }

    [Fact]
    public void RecoversTheNameWithoutSelectingADuplicateValueRow()
    {
        var doc = Model(
            Db1Section(38, 24, [1], (4, Reference(1, 20, 100, 423497765), 200, 200)),
            Db1Section(48, 44, [1], (4, Value(44, 16, 20, Ascii("SAVED_TEXT")), 100, 100),
                (4, Value(44, 16, 20, Ascii("SAVED_TEXT")), 101, 101)));

        var entry = Assert.Single(doc.ReadAttributeReferences());
        Assert.Equal("SAVED_TEXT", entry.Name);
        Assert.Null(entry.ValueRow);
    }

    [Fact]
    public void ObjectModelKeepsSeparateReferencesForTheSameName()
    {
        var doc = Model(
            Db1Section(1, 72, [1], (4, Value(72, 0, 100, []), 100, 100)),
            Db1Section(38, 24, [1], (4, Reference(1, 20, 100, 423497765, 10), 200, 200),
                (4, Reference(2, 21, 100, 423497765, 11), 201, 201),
                (4, Reference(3, 20, 101, 423497765), 202, 202)),
            Db1Section(48, 44, [1], (4, Value(44, 16, 20, Ascii("SAVED_TEXT")), 300, 300)));

        var model = doc.ReadModel();
        var obj = Assert.Single(model.Objects);
        var entries = model.GetAttributeReferences(obj.Id).ToArray();

        Assert.Equal(["SAVED_TEXT", "SAVED_TEXT"], entries.Select(reference => reference.Name));
        Assert.Equal([10, 11], entries.Select(reference => reference.Row.AsNumAttr().OwnerId));
        Assert.NotNull(entries[0].ValueRow);
        Assert.Null(entries[1].ValueRow);
        Assert.Equal(0d, obj.GetNumericAttribute("SAVED_TEXT"));
        Assert.Equal(3, Assert.Single(model.GetAttributeReferences(101)).Row.AsNumAttr().Id);
        Assert.Empty(model.GetAttributeReferences(102));
    }

    private static Db1Document Model(params byte[][] sections) =>
        Db1Document.Create(Db1TablesPayload([Db1Section(null, 4, [1]), .. sections]), Encoding.Latin1);

    private static byte[] Reference(int id, int value, int objectId, uint code, int ownerId = 0) =>
        Concat(Le32(id), Le32(value), Le32(objectId), Le32(ownerId), Le32(0), Le32(code));

    private static byte[] Value(int size, int nameOffset, int id, byte[] name)
    {
        var row = new byte[size];
        Le32(id).CopyTo(row, 0);
        name.CopyTo(row, nameOffset);
        return row;
    }

    private static DbvAttributeSchema Schema(string name)
    {
        var definition = Value(104, 4, 1, Ascii(name));
        var parts = new DbvParts
        {
            Name = "Environment",
            Prologue = [1, 3, 0, 0, 0, 1],
            Sections = [DbvSection(104, [1, 1, 0, 0, 0, 0, 0, 1], (1, definition, 0x401, 0x401))],
        };
        return Assert.IsType<DbvAttributeSchema>(DbvDocument.Create(parts.Build()).ReadAttributeSchema());
    }
}
