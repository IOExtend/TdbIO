namespace TdbIO;

/// <summary>Source text associated with a stored TrimBIM object.</summary>
/// <param name="ObjectIndex">The index of the object in the placement vector.</param>
/// <param name="Name">The stored display name, when present.</param>
/// <param name="TypeName">The stored source class name, when present.</param>
/// <param name="Description">The stored description, when present.</param>
public readonly record struct TrimBimObjectLabel(int ObjectIndex, string? Name, string? TypeName, string? Description);
