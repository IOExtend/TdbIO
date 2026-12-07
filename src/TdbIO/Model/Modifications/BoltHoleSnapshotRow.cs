namespace TdbIO;

/// <summary>A saved bolt hole snapshot from DB1 table 10000212.</summary>
/// <param name="BoltId">The stored bolt group identifier.</param>
/// <param name="Ordinal">The one-based ordinal within the saved bolt group.</param>
/// <param name="PartId">The stored identifier of the affected part.</param>
/// <param name="Raw12">The stored word at byte 12.</param>
/// <param name="PointZ">The saved axial point coordinate in millimetres.</param>
/// <param name="Length">The saved signed axial length in millimetres.</param>
public readonly record struct BoltHoleSnapshotRow(int BoltId, int Ordinal, int PartId, int Raw12, double PointZ, double Length)
{
    /// <summary>The expected row body size in bytes.</summary>
    public const int ExpectedRowSize = 32;

    /// <summary>The table key in model database sections.</summary>
    public const int TableKey = 10000212;

    /// <summary>Decodes the snapshot body in <paramref name="body"/>.</summary>
    public static BoltHoleSnapshotRow Decode(ReadOnlySpan<byte> body)
    {
        if (body.Length < ExpectedRowSize)
            throw new ArgumentException($"Row body length {body.Length} is smaller than expected size {ExpectedRowSize}.", nameof(body));
        return new(Internal.Bytes.I32(body, 0), Internal.Bytes.I32(body, 4), Internal.Bytes.I32(body, 8),
            Internal.Bytes.I32(body, 12), Internal.Bytes.F64(body, 16), Internal.Bytes.F64(body, 24));
    }

    /// <summary>Decodes the body of <paramref name="row"/> into a bolt hole snapshot.</summary>
    public static BoltHoleSnapshotRow Decode(TableRow row) => Decode(row.Body.Span);
}

/// <summary>A saved bolt hole snapshot and its original table row.</summary>
/// <param name="Row">The original row, with its marker and transaction bounds.</param>
/// <param name="Snapshot">The decoded values from the row body.</param>
public readonly record struct Db1BoltHoleSnapshot(TableRow Row, BoltHoleSnapshotRow Snapshot);
