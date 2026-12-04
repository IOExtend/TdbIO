using TdbIO.Internal;

namespace TdbIO;

/// <summary>The stored identifier and GUID of an individual generated reinforcing member.</summary>
/// <param name="Id">The member identifier.</param>
/// <param name="Guid">The stored GUID of the member.</param>
public readonly record struct GeneratedReinforcementMemberIdentityRow(int Id, Guid Guid)
{
    /// <summary>The table key in model database sections.</summary>
    public const int TableKey = 131;

    /// <summary>The expected row body size, in bytes.</summary>
    public const int ExpectedRowSize = 20;

    /// <summary>Decodes the member identifier and GUID from a stored row body.</summary>
    public static GeneratedReinforcementMemberIdentityRow Decode(ReadOnlySpan<byte> body)
    {
        if (body.Length < ExpectedRowSize)
            throw new ArgumentException($"Row body length {body.Length} is smaller than expected size {ExpectedRowSize}.", nameof(body));

        return new(Bytes.I32(body, 0), Bytes.Guid(body, 4));
    }
}
