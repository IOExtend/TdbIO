using TdbIO.Internal;

namespace TdbIO;

/// <summary>Decoded row of table 132 (<c>object_modification</c>, size 20): object modification timestamp and dependency.</summary>
/// <param name="ModificationId">The modification event identifier (primary key).</param>
/// <param name="Id">The stored object identifier or the sentinel value in initialization events.</param>
/// <param name="ModType">The modification type code.</param>
/// <param name="DependencyId">The stored dependency identifier. Its target table depends on the type code.</param>
/// <param name="ModTime">The stored time reference at byte 16.</param>
public readonly record struct ObjectModificationRow(int ModificationId, int Id, int ModType, int DependencyId, int ModTime)
{
    /// <summary>The expected row body size in bytes: 20.</summary>
    public const int ExpectedRowSize = 20;

    /// <summary>The table key in model database sections: 132.</summary>
    public const int TableKey = 132;

    /// <summary>Decodes a row body into an <see cref="ObjectModificationRow"/>.</summary>
    public static ObjectModificationRow Decode(ReadOnlySpan<byte> body)
    {
        if (body.Length < ExpectedRowSize)
            throw new ArgumentException($"Row body length {body.Length} is smaller than expected size {ExpectedRowSize}.", nameof(body));
        return new(
            Bytes.I32(body, 0),
            Bytes.I32(body, 4),
            Bytes.I32(body, 8),
            Bytes.I32(body, 12),
            Bytes.I32(body, 16));
    }

    /// <summary>Decodes the body of <paramref name="row"/> into an <see cref="ObjectModificationRow"/>.</summary>
    public static ObjectModificationRow Decode(TableRow row) => Decode(row.Body.Span);
}
