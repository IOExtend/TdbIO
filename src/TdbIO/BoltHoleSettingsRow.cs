namespace TdbIO;

/// <summary>A saved special hole definition from DB1 table 152.</summary>
/// <param name="Id">The definition identifier.</param>
/// <param name="TypeCode">The stored hole type code. The verified layout uses 0 for slotted and 1 for oversized.</param>
/// <param name="LongHoleX">The stored X allowance in millimetres.</param>
/// <param name="LongHoleY">The stored Y allowance in millimetres.</param>
/// <param name="Raw16">The stored word at body offset 16.</param>
/// <param name="Raw20">The stored word at body offset 20.</param>
/// <param name="Raw24">The stored word at body offset 24.</param>
public readonly record struct BoltHoleSettingsRow(int Id, int TypeCode, float LongHoleX, float LongHoleY,
    int Raw16, int Raw20, int Raw24)
{
    /// <summary>The table key.</summary>
    public const int TableKey = 152;

    /// <summary>The expected row body size in bytes.</summary>
    public const int ExpectedRowSize = 28;

    /// <summary>Decodes the saved definition from the given body.</summary>
    public static BoltHoleSettingsRow Decode(ReadOnlySpan<byte> body)
    {
        if (body.Length < ExpectedRowSize)
            throw new ArgumentException("The row body is too short for a bolt hole definition.", nameof(body));
        return new(Internal.Bytes.I32(body, 0), Internal.Bytes.I32(body, 4), Internal.Bytes.F32(body, 8),
            Internal.Bytes.F32(body, 12), Internal.Bytes.I32(body, 16), Internal.Bytes.I32(body, 20),
            Internal.Bytes.I32(body, 24));
    }
}
