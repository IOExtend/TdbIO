namespace TdbIO;

/// <summary>One section of a drawing file (<c>.dg</c>) or drawing layout file (<c>.lay</c>).</summary>
/// <param name="Offset">The offset of the section header in the unpacked file.</param>
/// <param name="Count">The number of rows.</param>
/// <param name="RowSize">The size of a row after its flag byte.</param>
/// <param name="Rows">The rows in file order. Each row contains the flag byte 0x04 and <paramref name="RowSize"/> body bytes.</param>
public readonly record struct DrawingSection(long Offset, uint Count, uint RowSize, ReadOnlyMemory<byte> Rows);
