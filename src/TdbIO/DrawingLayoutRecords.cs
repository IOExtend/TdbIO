namespace TdbIO;

/// <summary>A named size record of a drawing layout.</summary>
/// <param name="Offset">The offset of the row flag in the file.</param>
/// <param name="Id">The stored size identifier.</param>
/// <param name="TypeCode">The raw size type code.</param>
/// <param name="Name">The stored name of the size.</param>
/// <param name="StoredSize">The dimensions in millimetres, or null when both stored values are zero.</param>
/// <param name="TableSetId">The stored identifier of the primary table set.</param>
public readonly record struct DrawingLayoutSize(
    long Offset, uint Id, uint TypeCode, string Name, DrawingSize? StoredSize, uint TableSetId);

/// <summary>A named table set of a drawing layout.</summary>
/// <param name="Offset">The offset of the row flag in the file.</param>
/// <param name="Id">The identifier that size records can refer to.</param>
/// <param name="TypeCode">The raw table set type code.</param>
/// <param name="Name">The stored name of the table set.</param>
public readonly record struct DrawingLayoutTableSet(long Offset, uint Id, uint TypeCode, string Name);

/// <summary>A table record of a drawing layout.</summary>
/// <param name="Offset">The offset of the row flag in the file.</param>
/// <param name="Id">The stored table identifier.</param>
/// <param name="TypeCode">The raw table type code, 262 or 263.</param>
/// <param name="Name">The stored table name.</param>
/// <param name="TableSetId">The stored table-set identifier. The corresponding set may be absent from the file.</param>
/// <param name="ReferencedTableId">The stored reference to another table, or null when the field is zero.</param>
public readonly record struct DrawingLayoutTable(
    long Offset, uint Id, uint TypeCode, string Name, uint TableSetId, uint? ReferencedTableId)
{
    /// <summary>The stored scale factor of the table.</summary>
    public double Scale { get; init; }

    /// <summary>The stored horizontal offset between the anchor points.</summary>
    public double XOffset { get; init; }

    /// <summary>The stored vertical offset between the anchor points.</summary>
    public double YOffset { get; init; }

    /// <summary>The raw code for the table's anchor point.</summary>
    public uint TableCornerCode { get; init; }

    /// <summary>The raw code for the anchor point on the reference object.</summary>
    public uint ReferenceCornerCode { get; init; }

    /// <summary>The stored table flags.</summary>
    public uint Flags { get; init; }
}

/// <summary>A stored option of a version 9.52 drawing layout.</summary>
/// <param name="Offset">The offset of the row flag in the file.</param>
/// <param name="Id">The stored record identifier.</param>
/// <param name="OptionId">The stored option identifier.</param>
/// <param name="ValueTypeCode">The stored code for the option's value type.</param>
/// <param name="TextValue">The stored text slot, which may be empty.</param>
/// <param name="IntegerValue">The stored signed integer slot.</param>
/// <param name="RealValue">The stored floating-point slot.</param>
public readonly record struct DrawingLayoutOption(
    long Offset, uint Id, uint OptionId, uint ValueTypeCode, string TextValue, int IntegerValue, double RealValue);

/// <summary>A stored frame record of a version 9.52 drawing layout.</summary>
/// <param name="Offset">The offset of the row flag in the file.</param>
/// <param name="Id">The stored record identifier.</param>
/// <param name="Number">The stored frame number.</param>
/// <param name="FrameTypeCode">The stored frame type code.</param>
/// <param name="EnabledCode">The stored enabled field.</param>
/// <param name="ColorCode">The stored color code.</param>
/// <param name="Left">The stored left edge distance.</param>
/// <param name="Top">The stored top edge distance.</param>
/// <param name="Right">The stored right edge distance.</param>
/// <param name="Bottom">The stored bottom edge distance.</param>
public readonly record struct DrawingLayoutFrame(
    long Offset, uint Id, uint Number, uint FrameTypeCode, uint EnabledCode, uint ColorCode,
    double Left, double Top, double Right, double Bottom);
