namespace TdbIO;

/// <summary>A saved reference to an external model.</summary>
/// <param name="Row">The original table 55 row, including its marker and transaction bounds.</param>
/// <param name="Id">The saved reference model identifier.</param>
/// <param name="ObjectGuid">The corresponding table 1 GUID, when the reference model object resolves uniquely.</param>
/// <param name="SourcePath">The saved path to the original source file.</param>
/// <param name="Scale">The stored scale factor.</param>
/// <param name="BasePointGuid">The GUID of the saved base point, when present.</param>
/// <param name="ModelLocation">The stored location in global model millimetres, when it resolves uniquely.</param>
/// <param name="Axes">The two saved model-space directions, when they resolve uniquely.</param>
public sealed record Db1ReferenceModel(TableRow Row, int Id, Guid? ObjectGuid, string SourcePath, double Scale,
    Guid? BasePointGuid, ModelVector3D? ModelLocation, CoordsysAxesRow? Axes)
{
    /// <summary>The saved hash of the current reference model revision, when present.</summary>
    public string? CurrentRevisionHash { get; internal init; }

    /// <summary>The assigned phase number when the object and its active phase assignment resolve uniquely.</summary>
    public int? PhaseNumber { get; internal init; }
}
