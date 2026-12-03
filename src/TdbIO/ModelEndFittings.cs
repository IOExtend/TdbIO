namespace TdbIO;

/// <summary>The unambiguous fitting operations assigned to the ends of a straight part.</summary>
/// <param name="Start">The fitting at the start, or null when missing or conflicting.</param>
/// <param name="End">The fitting at the end, or null when missing or conflicting.</param>
public readonly record struct ModelEndFittings(ModelPlaneOperation? Start, ModelPlaneOperation? End);
