using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public class Db1TransactionIndexTests
{
    [Fact]
    public void ReadsSignedStepsAndRepeatedTailSequencesInFileOrder()
    {
        using var stream = new MemoryStream(Gzip(Payload()));
        var document = Assert.IsType<Db1Document>(TdbFile.Open(stream));
        var index = Assert.IsType<Db1TransactionIndex>(document.ReadTransactionIndex());

        Assert.Equal(896, index.FirstTimeId);
        Assert.Equal(1024, index.EndTimeIdExclusive);
        Assert.Equal(
            [
                new Db1TransactionStep(2, 896, 960),
                new Db1TransactionStep(0, 960, 960),
                new Db1TransactionStep(2, 960, 928),
                new Db1TransactionStep(1, 928, 1024),
            ],
            index.Steps);
        Assert.Equal([2u, 2u, 1u], index.TrailingSequences);
        var entry1 = new IdMapEntry(1, Guid.Parse("01234567-89ab-4222-8222-222222222222"), 896);
        var entry2 = new IdMapEntry(2, Guid.Parse("76543210-ba98-4111-8111-111111111111"), -13);
        Assert.Equal([entry2, entry2, entry1], index.TrailingEntries);
        Assert.Equal(entry1, index.FirstTimeIdEntry);
        Assert.Equal(entry2, index.FindIdMapEntry(2));
        Assert.Null(index.FindIdMapEntry(0));
        Assert.Null(index.FindIdMapEntry(3));
        Assert.Null(index.FindIdMapEntry(uint.MaxValue));
        Assert.Equal(
            [new Db1TransactionRange(2, 896, 928), new Db1TransactionRange(1, 928, 1024)],
            index.Ranges);
        Assert.Equal(index.Ranges[0], index.FindRange(927));
        Assert.Equal(index.Ranges[1], index.FindRange(928));
        Assert.Equal(entry1, index.FindIdMapEntry(index.FindRange(928)!.Value.IdMapSequence));
        Assert.Null(index.FindRange(1024));
        Assert.Single(document.ReadTables());
    }

    [Theory]
    [InlineData(43, 1, 896, 43)]
    [InlineData(64, 1, 896, 64)]
    [InlineData(65, 1, 896, null)]
    [InlineData(0, 1, 896, null)]
    [InlineData(43, 2, 896, null)]
    [InlineData(43, 1, 897, null)]
    public void FinalAllocationCountRequiresMatchingRangesAndEntries(int count, int unit, int first, int? expected)
    {
        // The middle range has a stationary step before the final 64-slot allocation.
        int[] words = [4, 1, 2, 2, 3, 0, 0, 32, -32, 4, 1024, 0, 0, 992, 2];
        var document = Db1Document.Create(Db1Payload(
            [(2, Guid.NewGuid(), unit), (3, Guid.NewGuid(), first), (1, Guid.NewGuid(), count)],
            Concat(words.Select(Le32).ToArray()), FirstSectionLead(), Db1Section(null, 4, [1])));
        var index = Assert.IsType<Db1TransactionIndex>(document.ReadTransactionIndex());

        Assert.Equal(expected, index.FinalAllocationTimeIdCount);
        Assert.Equal(1024, index.EndTimeIdExclusive);
    }

    [Theory]
    [InlineData("00112233-4455-6677-8899-00fc01020304", true)]
    [InlineData("00112233-4455-6677-8899-00fa01020304", true)]
    [InlineData("00112233-4455-6677-8899-00f801020304", false)]
    [InlineData("00112233-4455-6677-8899-00fc55550304", false)]
    public void EarlierAllocationRequiresTheGuidSequence(string countGuid, bool hasEarlierAllocation)
    {
        int[] words = [8, 1, 2, 2, 3, 4, 5, 5, 6, 0, 0, 32, -32, 0, 0, 32, -32, 7, 1024, 0, 0, 992, 2];
        var document = Db1Document.Create(Db1Payload(
            [(3, Guid.Parse("00112233-4455-6677-8899-010001020304"), 1),
             (1, Guid.Parse(countGuid), 43),
             (2, Guid.Parse("00112233-4455-6677-8899-00fe01020304"), 1),
             (4, Guid.NewGuid(), 62), (6, Guid.NewGuid(), 768), (5, Guid.NewGuid(), 1)],
            Concat(words.Select(Le32).ToArray()), FirstSectionLead(), Db1Section(null, 4, [1])));
        var index = Assert.IsType<Db1TransactionIndex>(document.ReadTransactionIndex());

        var final = new Db1TransactionAllocation(new(6, 960, 1024), 62);
        var earlier = new Db1TransactionAllocation(new(3, 832, 896), 43);
        Db1TransactionAllocation[] expected = hasEarlierAllocation ? [earlier, final] : [final];
        Assert.Equal(expected, index.Allocations);
        Assert.Equal(62, index.FinalAllocationTimeIdCount);
    }

    [Fact]
    public void RollbackCanRemoveSeveralRangesAndAllocateBelowTheInitialCounter()
    {
        int[] words = [6, 1, 2, 2, 1, 0, 2, 0, -32, 160, -64, 0, -64, 3, 1024, 0, 0, 992, 2];
        var document = Db1Document.Create(Payload(words));
        var index = Assert.IsType<Db1TransactionIndex>(document.ReadTransactionIndex());

        Assert.Equal(832, index.FirstTimeId);
        Assert.Null(index.FirstTimeIdEntry);
        Assert.Equal(
            [
                new Db1TransactionRange(1, 800, 896),
                new Db1TransactionRange(0, 896, 928),
                new Db1TransactionRange(2, 928, 1024),
            ],
            index.Ranges);
        Assert.Null(index.FindRange(799));
        Assert.Equal(index.Ranges[0], index.FindRange(800));
        Assert.Equal(index.Ranges[1], index.FindRange(896));
        Assert.Equal(index.Ranges[2], index.FindRange(928));
    }

    [Fact]
    public void FinalZeroSequenceMeansThereIsNoTrailingSequence()
    {
        byte[] words = Concat(Le32(0), Le32(1), Le32(1024), Le32(0), Le32(0), Le32(992), Le32(2));
        var document = Db1Document.Create(Db1Payload([], words, FirstSectionLead(), Db1Section(null, 4, [1])));
        var index = Assert.IsType<Db1TransactionIndex>(document.ReadTransactionIndex());
        Assert.Equal(index.FirstTimeId, index.EndTimeIdExclusive);
        Assert.Empty(index.Steps);
        Assert.Empty(index.Ranges);
        Assert.Null(index.FindRange(index.FirstTimeId));
        Assert.Empty(index.TrailingSequences);
        Assert.Empty(index.TrailingEntries);
        Assert.Null(index.FirstTimeIdEntry);
    }

    [Theory]
    [InlineData(0, -1)] // unsigned step count cannot fit
    [InlineData(1, 3)] // sequence missing from the id map
    [InlineData(5, -31)] // adjustment outside the counter unit
    [InlineData(5, 0)] // adjustments no longer sum to zero
    [InlineData(9, 4)] // tail and id-map counts disagree
    [InlineData(12, 0)] // zero before the final possible sequence
    [InlineData(13, 3)] // tail sequence missing from the id map
    [InlineData(15, 991)] // last counter disagrees with final counter
    public void MalformedIndexThrowsOnRequestWhileTablesStillRead(int word, int value)
    {
        var document = Db1Document.Create(Payload(word, value));
        Assert.Single(document.ReadTables());
        var error = Assert.Throws<InvalidDataException>(() => document.ReadTransactionIndex());
        Assert.Contains("transaction index", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void NoIndexForBareMapTextOnlyOrUnknownMap()
    {
        var bare = Db1Document.Create(Db1Payload([]));
        var textOnly = Db1Document.Create(Db1Payload([], TextSectionSignature, [0], TextSectionCloser));
        var unknownMap = Db1Document.Create(Concat(XsteelHead(), IdMapBody([], first: 2)));

        Assert.Null(bare.ReadTransactionIndex());
        Assert.Null(textOnly.ReadTransactionIndex());
        Assert.Null(unknownMap.ReadTransactionIndex());
    }

    private static byte[] Payload(int changedWord = -1, int value = 0)
    {
        int[] words = [4, 2, 0, 2, 1, -32, 32, 64, -64, 3, 1024, 2, 2, 1, 0, 992, 2];
        if (changedWord >= 0) words[changedWord] = value;
        return Payload(words);
    }

    private static byte[] Payload(int[] words) =>
        Db1Payload(
            [(2, Guid.Parse("76543210-ba98-4111-8111-111111111111"), -13),
             (1, Guid.Parse("01234567-89ab-4222-8222-222222222222"), 896)],
            Concat(words.Select(Le32).ToArray()), FirstSectionLead(), Db1Section(null, 4, [1]));
}
