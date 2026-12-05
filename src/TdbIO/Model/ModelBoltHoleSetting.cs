namespace TdbIO;

/// <summary>A special hole setting referenced by the bolt group in table 108.</summary>
/// <param name="IsSelected">Whether its corresponding selection bit is set.</param>
/// <param name="DefinitionId">The stored table 152 reference.</param>
/// <param name="Definition">The unique active definition, or null when it cannot be resolved.</param>
public readonly record struct ModelBoltHoleSetting(bool IsSelected, int DefinitionId, BoltHoleSettingsRow? Definition);
