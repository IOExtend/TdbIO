namespace TdbIO;

/// <summary>A stored numeric property of a material grade.</summary>
/// <param name="Offset">The unpacked offset of the row marker.</param>
/// <param name="GradeName">The grade name as stored in the property row.</param>
/// <param name="Name">The catalog property name.</param>
/// <param name="Value">The stored value. Signed 32-bit integers are represented exactly.</param>
/// <param name="IsInteger">Whether the value is stored as a signed 32-bit integer.</param>
public readonly record struct MaterialCatalogProperty(int Offset, string GradeName, string Name, double Value, bool IsInteger);

/// <summary>A catalog definition of a user or design material property.</summary>
/// <param name="Offset">The unpacked offset of the row marker.</param>
/// <param name="Id">The stored definition identifier.</param>
/// <param name="Name">The property name used by grade property rows.</param>
/// <param name="Label">The saved display text or label key.</param>
public readonly record struct MaterialCatalogPropertyDefinition(int Offset, int Id, string Name, string Label);

/// <summary>A saved display label for a material catalog property.</summary>
/// <param name="Offset">The unpacked offset of the row marker.</param>
/// <param name="Id">The stored label identifier.</param>
/// <param name="Key">The stored key referenced by a property definition's label field.</param>
/// <param name="Text">The stored display text.</param>
public readonly record struct MaterialCatalogLabel(int Offset, int Id, string Key, string Text);
