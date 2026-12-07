namespace TdbIO;

/// <summary>A stored TrimBIM color with byte-sized channels.</summary>
/// <param name="Red">The red channel.</param>
/// <param name="Green">The green channel.</param>
/// <param name="Blue">The blue channel.</param>
/// <param name="Alpha">The opacity, where 0 is transparent and 255 is opaque.</param>
public readonly record struct TrimBimColor(byte Red, byte Green, byte Blue, byte Alpha);
