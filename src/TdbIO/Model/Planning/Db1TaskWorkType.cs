namespace TdbIO;

/// <summary>A work type object saved in the model database.</summary>
/// <param name="Row">The original table 90 row, including its transaction bounds.</param>
/// <param name="Id">The saved work type object identifier.</param>
/// <param name="ObjectGuid">The GUID of its matching object row when available.</param>
/// <param name="Name">The saved name of the work type object.</param>
public readonly record struct Db1TaskWorkType(TableRow Row, int Id, Guid? ObjectGuid, string Name);
