using TdbIO.Internal;

namespace TdbIO;

/// <summary>A table 78 record joining two reinforcement objects in the stored order.</summary>
/// <param name="Id">The identifier of the splice object.</param>
/// <param name="FirstReinforcementId">The first operand identifier.</param>
/// <param name="SecondReinforcementId">The second operand identifier.</param>
/// <param name="Field12">The stored word at offset 12.</param>
/// <param name="Field16">The stored word at offset 16.</param>
/// <param name="SpliceTypeCode">The stored splice type code. Code 2 denotes a centred lap.</param>
/// <param name="LapLength">The stored lap length in millimetres.</param>
/// <param name="Field32">The stored floating-point value at offset 32.</param>
/// <param name="Field40">The stored floating-point value at offset 40.</param>
/// <param name="Field48">The stored word at offset 48.</param>
public readonly record struct ReinforcementSpliceRow(int Id, int FirstReinforcementId, int SecondReinforcementId,
    int Field12, int Field16, int SpliceTypeCode, double LapLength, double Field32, double Field40, int Field48)
{
    /// <summary>The expected size of the row body, in bytes.</summary>
    public const int ExpectedRowSize = 52;

    /// <summary>The table key in model database sections.</summary>
    public const int TableKey = 78;

    /// <summary>Decodes the stored record without interpreting unknown values.</summary>
    public static ReinforcementSpliceRow Decode(ReadOnlySpan<byte> body)
    {
        if (body.Length < ExpectedRowSize)
            throw new ArgumentException($"Row body length {body.Length} is smaller than expected size {ExpectedRowSize}.", nameof(body));
        return new(Bytes.I32(body, 0), Bytes.I32(body, 4), Bytes.I32(body, 8), Bytes.I32(body, 12), Bytes.I32(body, 16),
            Bytes.I32(body, 20), Bytes.F64(body, 24), Bytes.F64(body, 32), Bytes.F64(body, 40), Bytes.I32(body, 48));
    }
}
