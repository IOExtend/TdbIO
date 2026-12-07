namespace TdbIO;

/// <summary>A saved profile catalog property definition.</summary>
/// <param name="Offset">The offset of the row marker in the unpacked catalog.</param>
/// <param name="Id">The identifier stored in the definition row.</param>
/// <param name="ProfileType">The saved profile type, or -1 for a general property.</param>
/// <param name="Name">The saved property name.</param>
/// <param name="Symbol">The saved property symbol.</param>
/// <param name="Label">The saved display label.</param>
/// <param name="QuantityType">The saved quantity type code.</param>
/// <param name="OrderNumber">The saved display order number.</param>
public readonly record struct ProfileCatalogPropertyDefinition(int Offset, int Id, int ProfileType, string Name,
    string Symbol, string Label, int QuantityType, int OrderNumber);

/// <summary>A text property row from the profile catalog.</summary>
/// <param name="Offset">The offset of the row marker in the unpacked catalog.</param>
/// <param name="ProfileId">The saved ID of the profile to which this property applies.</param>
/// <param name="Field4">The stored word at body offset 4.</param>
/// <param name="Code">The stored numeric property code.</param>
/// <param name="ValueId">The referenced name index ID.</param>
/// <param name="Value">The referenced string when the value ID matches a unique index row.</param>
public readonly record struct ProfileCatalogTextProperty(int Offset, int ProfileId, int Field4, int Code, int ValueId,
    string? Value);
