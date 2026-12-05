namespace TdbIO;

/// <summary>Utilities for buildingSMART IFC GlobalId generation and conversion.</summary>
public static class TeklaIfcGuid
{
    /// <summary>Converts a .NET Guid to a 22-character buildingSMART IFC GlobalId.</summary>
    public static string ToIfcGuid(Guid guid) => Internal.IfcGuid.ToIfcGuid(guid);

    /// <summary>Generates a deterministic 22-character buildingSMART IFC GlobalId from an element identifier.</summary>
    public static string FromElementId(int elemId, string ns = "Tekla") => Internal.IfcGuid.FromElementId(elemId, ns);
}
