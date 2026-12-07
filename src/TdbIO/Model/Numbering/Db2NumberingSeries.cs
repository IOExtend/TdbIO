namespace TdbIO;

/// <summary>A numbering series in a model records file (<c>.db2</c>).</summary>
/// <param name="Offset">The offset of the row marker in the unpacked file.</param>
/// <param name="Label">The stored label, including the slash and the decimal number.</param>
/// <param name="Prefix">The text before the last slash.</param>
/// <param name="StartNumber">The signed start number after the last slash.</param>
/// <param name="Field52">The raw word at offset 52 of the row body.</param>
/// <param name="Field56">The raw word at offset 56 of the row body.</param>
/// <param name="Field72">The raw word at offset 72 of the row body.</param>
public readonly record struct Db2NumberingSeries(
    long Offset, string Label, string Prefix, int StartNumber, uint Field52, uint Field56, uint Field72)
{
    /// <summary>The part position stored for this series.</summary>
    public uint PartPosition => Field52;

    /// <summary>The assembly position stored for this series.</summary>
    public uint AssemblyPosition => Field56;

    /// <summary>The reinforcement position stored for this series.</summary>
    public uint ReinforcementPosition => Field72;
}
