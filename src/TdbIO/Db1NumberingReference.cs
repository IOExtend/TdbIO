namespace TdbIO;

/// <summary>A saved numbering association, its source identity and its referenced active numbering row.</summary>
/// <param name="Row">The original table 105 row, including its marker and transaction bounds.</param>
/// <param name="Association">The three decoded values from the association body.</param>
/// <param name="ActiveEntryTableKey">The table key of the resolved active row: 94, 95 or 96.</param>
/// <param name="ActiveEntryRow">The unique active row with the referenced identifier, or null.</param>
/// <remarks>The resolved entry comes from the current snapshot even when the association is superseded.</remarks>
public readonly record struct Db1NumberingReference(TableRow Row, ObjectNumberingRow Association,
    int? ActiveEntryTableKey, TableRow? ActiveEntryRow)
{
    /// <summary>The source identity table key, 1 or 131, when the source resolves uniquely.</summary>
    public int? SourceTableKey { get; init; }

    /// <summary>The unique identity row with the association's stored identifier and marker, or null.</summary>
    public TableRow? SourceRow { get; init; }

    /// <summary>The source's stored model object or member GUID, or null for an unresolved source.</summary>
    public Guid? SourceGuid => SourceTableKey switch
    {
        ObjectRow.TableKey => SourceRow?.AsObject().Guid,
        GeneratedReinforcementMemberIdentityRow.TableKey => SourceRow?.AsGeneratedReinforcementMemberIdentity().Guid,
        _ => null,
    };
}
