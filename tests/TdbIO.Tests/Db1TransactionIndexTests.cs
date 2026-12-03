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
        Assert.Single(document.ReadTables());
    }

    [Fact]
    public void FinalZeroSequenceMeansThereIsNoTrailingSequence()
    {
        byte[] words = Concat(Le32(0), Le32(1), Le32(1024), Le32(0), Le32(0), Le32(992), Le32(2));
        var document = Db1Document.Create(Db1Payload([], words, FirstSectionLead(), Db1Section(null, 4, [1])));
        var index = Assert.IsType<Db1TransactionIndex>(document.ReadTransactionIndex());
        Assert.Equal(index.FirstTimeId, index.EndTimeIdExclusive);
        Assert.Empty(index.Steps);
        Assert.Empty(index.TrailingSequences);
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
        return Db1Payload(
            [(2, Guid.Parse("11111111-1111-4111-8111-111111111111"), 0),
             (1, Guid.Parse("22222222-2222-4222-8222-222222222222"), 0)],
            Concat(words.Select(Le32).ToArray()), FirstSectionLead(), Db1Section(null, 4, [1]));
    }
}
