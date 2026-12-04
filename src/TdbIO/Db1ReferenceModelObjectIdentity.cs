namespace TdbIO;

/// <summary>The saved identity of an object imported through a reference model.</summary>
/// <param name="Row">The original active table 75 row.</param>
/// <param name="Id">The saved identifier shared by tables 1 and 75.</param>
/// <param name="ObjectGuid">The GUID of the imported object in the Tekla model.</param>
/// <param name="IfcGlobalId">The source IFC GlobalId, when the supported IFC identity layout is present.</param>
public readonly record struct Db1ReferenceModelObjectIdentity(TableRow Row, int Id, Guid ObjectGuid, string? IfcGlobalId);
