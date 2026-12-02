namespace TdbIO;

/// <summary>A numeric property of a drawing file.</summary>
/// <param name="Offset">The offset of the row flag in the unpacked file.</param>
/// <param name="Id">The stored property identifier.</param>
/// <param name="TypeCode">The raw property type code, 0 or 1.</param>
/// <param name="Name">The ASCII name of the property.</param>
/// <param name="Value">The stored double-precision value.</param>
public readonly record struct DrawingNumericProperty(long Offset, uint Id, uint TypeCode, string Name, double Value);

/// <summary>A text property of a drawing file.</summary>
/// <param name="Offset">The offset of the row flag in the unpacked file.</param>
/// <param name="Id">The stored property identifier.</param>
/// <param name="Name">The ASCII name of the property.</param>
/// <param name="Value">The text decoded with <see cref="TdbReadOptions.TextEncoding"/> or ASCII by default.</param>
public readonly record struct DrawingTextProperty(long Offset, uint Id, string Name, string Value);
