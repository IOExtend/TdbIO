namespace TdbIO;

/// <summary>Metadata of a save stamp in the model's string pool.</summary>
/// <param name="HeadId">The ID of the first string chunk.</param>
/// <param name="HeadOffset">The offset of its row marker in the unpacked database.</param>
/// <param name="SavedAt">The stored local date and time, or null if they do not parse.</param>
public readonly record struct PoolSaveStamp(int HeadId, long HeadOffset, DateTime? SavedAt);
