using System.Text;
using TdbIO.Internal;

namespace TdbIO;

/// <summary>Decoded row of table 50 (<c>string</c>, size 45): string pool chunk.</summary>
/// <param name="Id">The string chunk identifier (primary key).</param>
/// <param name="NextId">Identifier of the next chunk in a chained string, or negative if terminating.</param>
/// <param name="HashId">Hash code of the string.</param>
/// <param name="RefCount">Reference count.</param>
/// <param name="Text">The text of this chunk decoded on its own, or empty when its bytes cannot be decoded on their own.
/// A value longer than one chunk is split over a chain, and a cut can fall inside a UTF-8 character, so the text of a
/// chained value is the decoded join of the <see cref="RawBytes"/> of its chunks, as <see cref="Db1Document.ReadModel"/>
/// reads it, not the join of these texts.</param>
/// <param name="RawBytes">The raw bytes of this chunk (up to 29 bytes).</param>
public readonly record struct StringPoolRow(int Id, int NextId, int HashId, int RefCount, string Text, ReadOnlyMemory<byte> RawBytes = default)
{
    /// <summary>The expected row body size in bytes: 45.</summary>
    public const int ExpectedRowSize = 45;

    /// <summary>The table key in model database sections: 50.</summary>
    public const int TableKey = 50;

    /// <summary>Decodes a row body into a <see cref="StringPoolRow"/>, choosing the encoding of its text values from their bytes.</summary>
    public static StringPoolRow Decode(ReadOnlySpan<byte> body) => Decode(body, null);

    /// <summary>Decodes a row body into a <see cref="StringPoolRow"/>, reading its text values in <paramref name="textEncoding"/>.</summary>
    /// <param name="body">The row body.</param>
    /// <param name="textEncoding">The encoding of the text values, or null to choose it from the bytes of each value:
    /// ASCII, UTF-8, then code page 1251 or 1252.</param>
    public static StringPoolRow Decode(ReadOnlySpan<byte> body, Encoding? textEncoding) => Decode(body, textEncoding, null);

    // codePage: the code page chosen for the whole file for the values that are neither ASCII nor UTF-8 (RowText).
    internal static StringPoolRow Decode(ReadOnlySpan<byte> body, Encoding? textEncoding, int? codePage)
    {
        if (body.Length < ExpectedRowSize)
            throw new ArgumentException($"Row body length {body.Length} is smaller than expected size {ExpectedRowSize}.", nameof(body));
        int id = Bytes.I32(body, 0);
        int nextId = Bytes.I32(body, 4);
        int hashId = Bytes.I32(body, 8);
        int refCount = Bytes.I32(body, 12);
        var rawChunk = body.Slice(16, 29).ToArray();
        string text;
        try
        {
            text = Bytes.Text(body, 16, 29, textEncoding, codePage);
        }
        catch (InvalidDataException)
        {
            // Not an error of the file: a chunk is a piece of a value, and only the joined chain is a value. ModelBuilder
            // decodes the joined RawBytes and reports a chain that does not decode.
            text = string.Empty;
        }
        return new(id, nextId, hashId, refCount, text, rawChunk);
    }

    /// <summary>Decodes the body of <paramref name="row"/> into a <see cref="StringPoolRow"/>.</summary>
    public static StringPoolRow Decode(TableRow row) => Decode(row.Body.Span, row.Text?.Encoding, row.Text?.CodePage);
}
