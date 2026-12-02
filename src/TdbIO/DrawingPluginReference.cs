namespace TdbIO;

/// <summary>A stored drawing plug-in object and its link to a name.</summary>
/// <param name="Offset">The offset of the row flag in the unpacked file.</param>
/// <param name="Id">The drawing object ID of the plug-in.</param>
/// <param name="NameTextHeadId">The ID of the text chain containing the plug-in name.</param>
/// <param name="ViewNumber">The stored view number, which may be zero.</param>
public readonly record struct DrawingPluginReference(long Offset, uint Id, uint NameTextHeadId, uint ViewNumber);
