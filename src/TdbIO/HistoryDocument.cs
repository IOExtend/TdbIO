using TdbIO.Internal;

namespace TdbIO;

/// <summary>The header of a <c>history.db</c> SQLite database. Use <see cref="ReadChanges(string, TdbReadOptions?)"/> to read its changes.</summary>
public sealed class HistoryDocument : TdbDocument
{
    private HistoryDocument(ushort pageSize, uint pageCount, long length, IReadOnlyList<string> warnings)
        : base(TdbFileKind.History, warnings)
    {
        PageSize = pageSize;
        PageCount = pageCount;
        Length = length;
    }

    /// <summary>The raw page size field (big-endian u16 at offset 16); no special values are decoded.</summary>
    public ushort PageSize { get; }

    /// <summary>The page count (big-endian u32 at offset 28).</summary>
    public uint PageCount { get; }

    /// <summary>The length of the file in bytes. A warning is given when it is not page size times page count.</summary>
    public long Length { get; }

    /// <summary>Reads revisions and object actions from the main SQLite file of a saved model.</summary>
    /// <param name="path">The main database file. Any journal or write-ahead log beside it is ignored.</param>
    /// <param name="options">Read options. <see cref="TdbReadOptions.MaxUnpackedLength"/> limits the file size.</param>
    /// <exception cref="InvalidDataException">The file is malformed, over the limit, or has an unsupported schema.</exception>
    public static HistoryChanges ReadChanges(string path, TdbReadOptions? options = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return ReadChanges(file, options);
    }

    /// <summary>Reads revisions and object actions from a main SQLite file. The stream is read from its current position
    /// and remains open. This method reads the pages in the stream as stored and does not replay a journal.</summary>
    /// <param name="stream">The readable stream containing the main SQLite file.</param>
    /// <param name="options">Read options. <see cref="TdbReadOptions.MaxUnpackedLength"/> limits the input size.</param>
    /// <exception cref="InvalidDataException">The input is malformed, over the limit, or has an unsupported schema.</exception>
    public static HistoryChanges ReadChanges(Stream stream, TdbReadOptions? options = null)
    {
        long limit = (options ?? TdbReadOptions.Default).MaxUnpackedLength;
        return HistoryChangeReader.Read(InputReader.ReadAll(stream, limit, [], nameof(TdbReadOptions.MaxUnpackedLength)));
    }

    /// <summary>Reads the document from the first bytes of the file (at least 32) and the file length.</summary>
    internal static HistoryDocument Create(ReadOnlySpan<byte> head, long length)
    {
        var warnings = new List<string>();
        var (pageSize, pageCount) = HistoryReader.Read(head, length, warnings);
        return new HistoryDocument(pageSize, pageCount, length, warnings);
    }
}
