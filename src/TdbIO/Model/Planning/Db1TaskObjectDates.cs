namespace TdbIO;

/// <summary>The saved work-type dates of a directly assigned object.</summary>
/// <param name="ObjectId">The object identifier from the task's saved members.</param>
/// <param name="PlannedStart">The saved planned start, if present.</param>
/// <param name="PlannedEnd">The saved planned finish, if present.</param>
/// <param name="ActualStart">The saved actual start, if present.</param>
/// <param name="ActualEnd">The saved actual finish, if present.</param>
public readonly record struct Db1TaskObjectDates(int ObjectId, DateTimeOffset? PlannedStart,
    DateTimeOffset? PlannedEnd, DateTimeOffset? ActualStart, DateTimeOffset? ActualEnd);
