using System.Buffers.Binary;
using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public sealed class Db1NumberingReferenceTests
{
    [Fact]
    public void PreservesAssociationOrderAndTimeIdsAndResolvesCurrentEntriesById()
    {
        var document = Model(
            Db1Section(94, 68, [1], (4, Entry(68, 900), 18, 20)),
            Db1Section(95, 76, [1], (4, Entry(76, 901), 17, 19)),
            Db1Section(96, 44, [1], (4, Entry(44, 902), 12, 16)),
            Db1Section(105, 12, [1],
                (12, Reference(110, 22, 902), 20, 26),
                (4, Reference(110, 28, 900), 26, 31),
                (4, Reference(207, 0, 901), 29, 29)));

        var entries = document.ReadNumberingReferences().ToArray();

        Assert.Equal([110, 110, 207], entries.Select(item => item.Association.Id));
        Assert.Equal([20L, 26L, 29L], entries.Select(item => item.Row.CreationTimeId));
        Assert.Equal([26L, 31L, 29L], entries.Select(item => item.Row.DeletionTimeId));
        Assert.Equal([22, 28, 0], entries.Select(item => item.Association.Field4));
        Assert.True(entries[0].Row.IsDeleted);
        Assert.True(entries[1].Row.IsActive);
        Assert.Equal([96, 94, 95], entries.Select(item => item.ActiveEntryTableKey));
        Assert.Equal(902, entries[0].ActiveEntryRow!.Value.AsReinforcementNumbering().Id);
        Assert.Equal(900, entries[1].ActiveEntryRow!.Value.AsPartNumbering().Id);
        Assert.Equal(901, entries[2].ActiveEntryRow!.Value.AsAssemblyNumbering().Id);

        var model = document.ReadModel();
        Assert.Equal(entries.Take(2), model.GetNumberingReferences(110));
        Assert.Equal(entries[2], Assert.Single(model.GetNumberingReferences(207)));
        Assert.Empty(model.GetNumberingReferences(208));
    }

    [Fact]
    public void KeepsZeroMissingAndAmbiguousReferencesWithoutResolvingAnEntry()
    {
        var document = Model(
            Db1Section(94, 68, [1], (4, Entry(68, 900), 10, 10), (4, Entry(68, 0), 10, 10)),
            Db1Section(95, 76, [1], (4, Entry(76, 900), 10, 10)),
            Db1Section(96, 44, [1], (12, Entry(44, 901), 10, 15)),
            Db1Section(105, 12, [1],
                (4, Reference(101, 0, 0), 20, 20),
                (4, Reference(102, 0, 900), 20, 20),
                (4, Reference(103, 0, 901), 20, 20),
                (12, Reference(104, 0, 902), 20, 21)));

        var entries = document.ReadNumberingReferences().ToArray();

        Assert.Equal([0, 900, 901, 902], entries.Select(item => item.Association.NumberingEntryId));
        Assert.All(entries, item =>
        {
            Assert.Null(item.ActiveEntryTableKey);
            Assert.Null(item.ActiveEntryRow);
        });
        Assert.Empty(Model(Db1Section(94, 68, [1], (4, Entry(68, 900), 10, 10))).ReadNumberingReferences());
    }

    private static Db1Document Model(params byte[][] sections)
    {
        byte[] data = Db1TablesPayload([Db1Section(null, 4, [1]), .. sections]);
        using var stream = new MemoryStream(Gzip(data));
        return Assert.IsType<Db1Document>(TdbFile.Open(stream));
    }

    private static byte[] Entry(int length, int id)
    {
        var body = new byte[length];
        BinaryPrimitives.WriteInt32LittleEndian(body, id);
        return body;
    }

    private static byte[] Reference(int id, int stamp, int target)
    {
        var body = Entry(12, id);
        BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(4), stamp);
        BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(8), target);
        return body;
    }
}
