using System.Text;
using TdbIO.Internal;
using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public sealed class Db1PhaseDefinitionTests
{
    private static readonly uint[] PhaseDescriptors = [1, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];

    [Fact]
    public void ReadsPhaseNumbersAndNamesFromRecognizedUnkeyedSections()
    {
        var doc = Open(Encoding.Latin1,
            Db1Section(null, 992, [1], (4, Phase(20, 100, Ascii("OTHER SECTION")), 1, 1)),
            Db1Section(null, 992, PhaseDescriptors,
                (12, Phase(21, 101, Ascii("Old")), 2, 4), (4, Phase(22, 101, [0xc9, .. Ascii("tage")]), 5, 5)),
            Db1Section(2, 992, PhaseDescriptors, (4, Phase(23, 102, []), 6, 6)));

        var phases = doc.ReadPhaseDefinitions().ToArray();
        Assert.Equal([21, 22], phases.Select(phase => phase.Id));
        Assert.Equal([101, 101], phases.Select(phase => phase.PhaseNumber));
        Assert.Equal(["Old", "Étage"], phases.Select(phase => phase.Name));
        Assert.True(phases[0].Row.IsDeleted);
        Assert.True(phases[1].Row.IsActive);
    }

    [Fact]
    public void ResolvesOnlyUniqueActiveCommentAssociations()
    {
        const int commentCode = 0x73dc0c3f;
        var doc = Open(Encoding.Latin1,
            Db1Section(null, 992, PhaseDescriptors,
                (12, Phase(20, 101, Ascii("Old")), 1, 4),
                (4, Phase(20, 101, Ascii("Updated")), 5, 5),
                (4, Phase(21, 102, Ascii("Empty")), 5, 5),
                (4, Phase(22, 103, Ascii("Inactive")), 5, 5),
                (4, Phase(23, 104, Ascii("Wrong name")), 5, 5),
                (4, Phase(24, 105, Ascii("Duplicate value")), 5, 5),
                (4, Phase(25, 106, Ascii("Duplicate link")), 5, 5)),
            Db1Section(39, 24, [1],
                (12, Body(24, 1, 50, 20, 0, 0, commentCode), 1, 4),
                (4, Body(24, 2, 51, 20, 0, 0, commentCode), 5, 5),
                (4, Body(24, 3, 52, 21, 0, 0, commentCode), 5, 5),
                (4, Body(24, 4, 53, 22, 0, 0, commentCode), 5, 5),
                (4, Body(24, 5, 54, 23, 0, 0, commentCode), 5, 5),
                (4, Body(24, 6, 55, 24, 0, 0, commentCode), 5, 5),
                (4, Body(24, 7, 51, 25, 0, 0, commentCode), 5, 5),
                (4, Body(24, 8, 54, 25, 0, 0, commentCode), 5, 5)),
            Db1Section(49, 120, [1],
                (4, Value(50, "COMMENT", Ascii("Previous")), 2, 2),
                (4, Value(51, "COMMENT", [0xc9, .. Ascii("tage")]), 5, 5),
                (4, Value(52, "COMMENT", []), 5, 5),
                (12, Value(53, "COMMENT", Ascii("Deleted")), 2, 5),
                (4, Value(54, "OTHER", Ascii("Unrelated")), 5, 5),
                (4, Value(55, "COMMENT", Ascii("First")), 5, 5),
                (4, Value(55, "COMMENT", Ascii("Second")), 5, 5)));

        Assert.Equal([null, "Étage", "", null, null, null, null],
            doc.ReadPhaseDefinitions().Select(phase => phase.Comment));
    }

    [Fact]
    public void ReportsTheFileOffsetOfAnUnterminatedPhaseName()
    {
        var doc = Open(null, Db1Section(null, 992, PhaseDescriptors,
            (4, Phase(21, 101, Enumerable.Repeat((byte)'A', 984).ToArray()), 1, 1)));
        var row = Assert.Single(doc.ReadTables().Single(section => section.RowSize == 992).Rows);

        var error = Assert.Throws<InvalidDataException>(() => doc.ReadPhaseDefinitions().ToArray());

        Assert.Equal(row.Offset + 9, error.Data[FormatError.OffsetKey]);
    }

    [Fact]
    public void ResolvesTheUniquePhaseDefinitionMatchingTheModificationTime()
    {
        var doc = Open(null,
            Db1Section(null, 992, PhaseDescriptors,
                (4, Phase(21, 101, Ascii("Phase 101")), 40, 49),
                (12, Phase(21, 102, Ascii("Phase 102")), 40, 49),
                (4, Phase(22, 103, Ascii("Phase 103")), 49, 49),
                (4, Phase(23, 104, Ascii("Phase 104")), 40, 49),
                (4, Phase(23, 105, Ascii("Phase 105")), 41, 49),
                (4, Phase(24, 106, Ascii("Phase 106")), 40, 49)),
            Db1Section(1, 72, [1], (4, Body(72, 24), 40, 49)),
            Db1Section(132, 20, [1],
                (4, Body(20, 1, 21, 98, 0, 50), 52, 52),
                (4, Body(20, 2, 21, 98, 1, 50), 52, 52),
                (4, Body(20, 3, 21, 98, 0, 50), 53, 53),
                (4, Body(20, 4, 22, 98, 0, 50), 52, 52),
                (4, Body(20, 5, 23, 98, 0, 50), 52, 52),
                (4, Body(20, 6, 24, 98, 0, 50), 52, 52)));

        var events = doc.ReadModificationEvents().ToArray();
        Assert.Equal(doc.ReadPhaseDefinitions().First().Row, events[0].PhaseDefinitionTimeReference);
        Assert.Null(events[0].TimeReference);
        Assert.All(events.Skip(1), item => Assert.Null(item.PhaseDefinitionTimeReference));
        Assert.Equal(1, events[^1].TimeReference?.TableKey);
        Assert.Equal(events.Take(3), doc.ReadModel().GetModificationEvents(21));
    }

    [Theory]
    [InlineData(3, false, false, 0, true)]
    [InlineData(4, false, true, 0, true)]
    [InlineData(6, true, true, 10, true)]
    [InlineData(7, true, false, 1, true)]
    [InlineData(8, true, false, 1, true)]
    [InlineData(3, true, false, 1, false)]
    [InlineData(4, false, false, 0, false)]
    [InlineData(6, true, false, 1, false)]
    [InlineData(7, true, false, 10, false)]
    [InlineData(8, false, true, 1, false)]
    [InlineData(9, true, false, 1, false)]
    public void ResolvesTheDefinitionWrittenDuringAPhaseUpdate(int offset, bool active, bool deleted, int valueGap,
        bool expected)
    {
        const int commentCode = 0x73dc0c3f;
        const int phaseWriteTime = 60;
        int stamp = phaseWriteTime + offset;
        int newValueTime = stamp - 1 - valueGap;
        var associations = new List<(byte, byte[], int, int)>();
        if (active) associations.Add((4, Body(24, 31, 51, 21, 0, 0, commentCode), stamp - 1, stamp - 1));
        if (deleted) associations.Add((12, Body(24, 32, 50, 21, 0, 0, commentCode), 30, stamp - 1));
        var doc = Open(null,
            Db1Section(null, 992, PhaseDescriptors, (4, Phase(21, 101, Ascii("Phase 101")), 38, phaseWriteTime)),
            Db1Section(39, 24, [1], associations.ToArray()),
            Db1Section(49, 120, [1], (4, Value(50, "COMMENT", Ascii("Previous")), 28, 28),
                (4, Value(51, "COMMENT", Ascii("Changed")), newValueTime, newValueTime)),
            Db1Section(132, 20, [1], (4, Body(20, 1, 21, 98, 0, stamp), 40, stamp + 1)));

        var item = Assert.Single(doc.ReadModificationEvents());
        Assert.Equal(expected ? Assert.Single(doc.ReadPhaseDefinitions()).Row : (TableRow?)null,
            item.UpdatedPhaseDefinitionRow);
        Assert.Null(item.PhaseDefinitionTimeReference);
        if (active) Assert.Equal(39, item.TimeReference?.TableKey);
    }

    [Fact]
    public void LeavesAmbiguousAndInactivePhaseDefinitionsUnresolved()
    {
        var doc = Open(null,
            Db1Section(null, 992, PhaseDescriptors,
                (4, Phase(21, 101, Ascii("First")), 38, 60),
                (4, Phase(21, 102, Ascii("Second")), 38, 60),
                (12, Phase(22, 103, Ascii("Deleted")), 38, 60)),
            Db1Section(132, 20, [1],
                (4, Body(20, 1, 21, 98, 0, 63), 40, 64),
                (12, Body(20, 2, 22, 98, 0, 63), 40, 64)));

        Assert.All(doc.ReadModificationEvents(), item => Assert.Null(item.UpdatedPhaseDefinitionRow));
    }

    private static Db1Document Open(Encoding? encoding, params byte[][] sections) =>
        Db1Document.Create(Db1TablesPayload([Db1Section(null, 4, [1]), .. sections]), encoding);

    private static byte[] Phase(int id, int number, byte[] name)
    {
        var body = Body(992, id, number);
        name.CopyTo(body, 8);
        return body;
    }

    private static byte[] Value(int id, string name, byte[] text)
    {
        var body = Body(120, id);
        Ascii(name).CopyTo(body, 8);
        text.CopyTo(body, 29);
        return body;
    }

    private static byte[] Body(int size, params int[] words)
    {
        var body = new byte[size];
        for (int index = 0; index < words.Length; index++)
            Le32(words[index]).CopyTo(body, index * sizeof(int));
        return body;
    }
}
