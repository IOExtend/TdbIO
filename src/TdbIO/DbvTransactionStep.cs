namespace TdbIO;

/// <summary>A step of the TimeId counter in a DBV@ file.</summary>
/// <param name="GuidRecordIndex">The 1-based index of the associated record in <see cref="DbvDocument.GuidRecords"/>.</param>
/// <param name="StartTimeId">The counter value before the step.</param>
/// <param name="NextTimeId">The counter value after the step.</param>
public readonly record struct DbvTransactionStep(uint GuidRecordIndex, long StartTimeId, long NextTimeId);
