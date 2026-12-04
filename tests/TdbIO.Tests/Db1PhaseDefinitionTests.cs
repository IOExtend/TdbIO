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

    private static Db1Document Open(Encoding? encoding, params byte[][] sections) =>
        Db1Document.Create(Db1TablesPayload([Db1Section(null, 4, [1]), .. sections]), encoding);

    private static byte[] Phase(int id, int number, byte[] name)
    {
        var body = Body(992, id, number);
        name.CopyTo(body, 8);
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
