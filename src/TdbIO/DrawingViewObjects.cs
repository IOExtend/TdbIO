using TdbIO.Internal;

namespace TdbIO;

/// <summary>A stored link from a drawing view to a model object and an optional assembly.</summary>
/// <param name="Offset">The offset of the row flag in the unpacked file.</param>
/// <param name="Id">The stored link identifier within the drawing.</param>
/// <param name="ViewNumber">The stored number of the containing view.</param>
/// <param name="ModelObjectGuid">The stored model object GUID, or an empty GUID when absent.</param>
/// <param name="AssemblyGuid">The stored assembly GUID, or an empty GUID when absent.</param>
/// <param name="RawBody">The original row bytes following the row flag.</param>
public readonly record struct DrawingViewObjectLink(long Offset, uint Id, uint ViewNumber,
    Guid ModelObjectGuid, Guid AssemblyGuid, ReadOnlyMemory<byte> RawBody);

/// <summary>A model object detail associated with a stored drawing view object link.</summary>
/// <param name="Offset">The offset of the row flag in the unpacked file.</param>
/// <param name="Id">The stored detail identifier within the drawing.</param>
/// <param name="ViewObjectLinkId">The stored identifier of the associated section 43 link.</param>
/// <param name="ModelObjectGuid">The stored GUID of this detail's model object.</param>
/// <param name="SupplementalValueMask">The stored mask for the six supplemental fields.</param>
/// <param name="StoredCode">The raw code following the mask.</param>
/// <param name="SupplementalValueFlag">The stored flag that enables the supplemental fields when equal to one.</param>
/// <param name="RawBody">The original row bytes following the row flag.</param>
public readonly record struct DrawingViewObjectDetail(long Offset, uint Id, uint ViewObjectLinkId,
    Guid ModelObjectGuid, uint SupplementalValueMask, uint StoredCode, uint SupplementalValueFlag,
    ReadOnlyMemory<byte> RawBody)
{
    /// <summary>Reads an enabled supplemental field in its original slot order.</summary>
    /// <param name="slot">The zero-based field index, from zero to five.</param>
    /// <returns>The original stored value, or null when the flag and mask do not enable the slot.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The index lies outside the six slots.</exception>
    public double? GetSupplementalValue(int slot)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(slot);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(slot, 6);
        if (SupplementalValueFlag != 1 || (SupplementalValueMask & (1u << slot)) == 0)
            return null;

        return Bytes.F64(RawBody.Span, 104 + slot * sizeof(double));
    }
}
