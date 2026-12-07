using System.Text;
using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public sealed class LegacyReferenceInfoTests
{
    [Fact]
    public void ReadsImportMessagesClassCountsAndSavedBounds()
    {
        const string message = "Importé\n";
        byte[] imported = Encoding.UTF8.GetBytes(message);
        using var file = new MemoryStream(Gzip(Concat(
            LegacyReferenceRecord(4, Concat(Le32(3), Le32(imported.Length), imported)),
            LegacyReferenceRecord(9, Concat(Le32(4), Le32(2), Le32(29), Le32(120))),
            LegacyReferenceRecord(6, Concat(Le32(99), Le32(374))),
            LegacyReferenceRecord(7, Concat(Le32(5), Le32(15), Le32(18), Le32(9), Le32(0))),
            LegacyReferenceRecord(3, Concat(Le32(4), Le32(3), Le32(29), Le32(17))),
            LegacyReferenceRecord(17, Concat(Le32(3), Le32(0))),
            LegacyReferenceRecord(1, Bounds(-1.25, -2, 3, 4, 5.5, 3)))));

        Assert.Equal(TdbFileKind.Unknown, TdbFile.DetectKind(file, "other.tsfodat"));
        Assert.Equal(TdbFileKind.LegacyReferenceInfo, TdbFile.DetectKind(file, "INFO.TSFODAT"));
        var document = Assert.IsType<LegacyReferenceInfoDocument>(TdbFile.Open(file, "info.tsfodat"));
        Assert.Equal(new[] { message, string.Empty }, document.ImportMessages);
        Assert.Equal(new LegacyReferenceClassCount[] { new(2, 29, 120), new(3, 29, 17) }, document.ClassCounts);
        Assert.Equal(new LegacyReferencePrimitiveCounts(15, 18, 9, 0), document.PrimitiveCounts);
        Assert.Equal(new LegacyReferenceCacheBounds(new(-1.25, -2, 3), new(4, 5.5, 3)), document.SavedBounds);
        Assert.Equal(1, document.UnsupportedRecordCount);
    }

    [Fact]
    public void ReadsAnEmptyInfoTable()
    {
        using var file = new MemoryStream(Gzip([]));
        Assert.Equal(TdbFileKind.LegacyReferenceInfo, TdbFile.DetectKind(file, "info.tsfodat"));
        var document = Assert.IsType<LegacyReferenceInfoDocument>(TdbFile.Open(file, "info.tsfodat"));
        Assert.Empty(document.ImportMessages);
        Assert.Empty(document.ClassCounts);
        Assert.Null(document.SavedBounds);
        Assert.Null(document.PrimitiveCounts);
        Assert.Equal(0, document.UnsupportedRecordCount);
    }

    [Fact]
    public void RejectsInvalidRecordLengthsAndMessageEncoding()
    {
        Reject(LegacyReferenceRecord(1, [3, 0]), 8);
        Reject(LegacyReferenceRecord(1, Le32(3)), 8);
        Reject(LegacyReferenceRecord(1, Concat(Le32(3), Le32(uint.MaxValue), [65])), 8);
        Reject(LegacyReferenceRecord(1, Concat(Le32(3), Le32(1), [255])), 16);
        Reject(LegacyReferenceRecord(1, Concat(Le32(4), Le32(2), Le32(4))), 4);
        Reject(LegacyReferenceRecord(1, Concat(Le32(5), new byte[12])), 4);
        Reject(LegacyReferenceRecord(1, Bounds(0, 1, 2, 3, 4, 5)[..^1]), 4);
        Reject(LegacyReferenceRecord(1, Le32(99))[..^1], 8);
    }

    [Fact]
    public void RejectsDuplicatesAndInvalidBounds()
    {
        byte[] first = LegacyReferenceRecord(1, Bounds(0, 1, 2, 3, 4, 5));
        Reject(Concat(first, LegacyReferenceRecord(1, Le32(99))), first.Length);
        Reject(Concat(first, LegacyReferenceRecord(2, Bounds(0, 1, 2, 3, 4, 5))), first.Length + 8);
        Reject(LegacyReferenceRecord(1, Bounds(0, 1, 2, 3, 0, 5)), 8);
        Reject(LegacyReferenceRecord(1, Bounds(0, 1, 2, 3, 4, double.NaN)), 36);
        byte[] counts = Concat(Le32(5), new byte[16]);
        Reject(Concat(LegacyReferenceRecord(1, counts), LegacyReferenceRecord(2, counts)), 36);
    }

    private static byte[] Bounds(params double[] coordinates) =>
        Concat(Le32(6), Concat(coordinates.Select(value => Le64(BitConverter.DoubleToUInt64Bits(value))).ToArray()));

    private static void Reject(byte[] bytes, long offset)
    {
        using var file = new MemoryStream(Gzip(bytes));
        var exception = Assert.Throws<InvalidDataException>(() => TdbFile.Open(file, "info.tsfodat"));
        Assert.Equal(offset, exception.Data[Internal.FormatError.OffsetKey]);
    }
}
