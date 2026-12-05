namespace TdbIO;

/// <summary>Revisions and object actions stored in a model's history database.</summary>
public sealed class HistoryChanges
{
    internal HistoryChanges(List<HistoryRevision> revisions, List<HistoryObjectAction> objectActions)
    {
        Revisions = revisions.AsReadOnly();
        ObjectActions = objectActions.AsReadOnly();
    }

    /// <summary>The revisions in revision ID order.</summary>
    public IReadOnlyList<HistoryRevision> Revisions { get; }

    /// <summary>The actions in the order of their SQLite table rows.</summary>
    public IReadOnlyList<HistoryObjectAction> ObjectActions { get; }
}

/// <summary>A revision with its stored time and commit flag.</summary>
/// <param name="Id">The revision ID within this database.</param>
/// <param name="StoredTime">The raw time value when present.</param>
/// <param name="IsCommitted">The commit flag when present.</param>
public readonly record struct HistoryRevision(long Id, long? StoredTime, bool? IsCommitted);

/// <summary>An action linked to an object and a revision.</summary>
/// <param name="RevisionId">The ID of the revision in this database.</param>
/// <param name="ItemId">The ID of the history item in this database.</param>
/// <param name="ObjectGuid">The model object's identifier.</param>
/// <param name="ObjectType">The raw object type when present.</param>
/// <param name="ActionCode">The raw action code when present.</param>
public readonly record struct HistoryObjectAction(long RevisionId, long ItemId, Guid ObjectGuid, long? ObjectType,
    long? ActionCode)
{
    /// <summary>The kind of action recorded by <see cref="ActionCode"/>.</summary>
    public HistoryObjectActionKind Kind => ActionCode switch
    {
        1 => HistoryObjectActionKind.Added,
        2 => HistoryObjectActionKind.Modified,
        3 => HistoryObjectActionKind.Removed,
        _ => HistoryObjectActionKind.Unknown,
    };

    /// <summary>The stored creation-time GUID of the history item, when present.</summary>
    public Guid? CreationTimeGuid { get; init; }

    /// <summary>The stored action-time GUID, when present.</summary>
    public Guid? ActionTimeGuid { get; init; }
}
