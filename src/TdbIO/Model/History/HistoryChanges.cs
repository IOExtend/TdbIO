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
public readonly record struct HistoryRevision(long Id, long? StoredTime, bool? IsCommitted)
{
    private static readonly long MinUnixSeconds = DateTimeOffset.MinValue.ToUnixTimeSeconds();
    private static readonly long MaxUnixSeconds = DateTimeOffset.MaxValue.ToUnixTimeSeconds();

    /// <summary>The revision time interpreted as Unix seconds in UTC, or null if absent or out of range.</summary>
    public DateTimeOffset? TimeUtc => StoredTime is long seconds && seconds >= MinUnixSeconds && seconds <= MaxUnixSeconds
        ? DateTimeOffset.FromUnixTimeSeconds(seconds)
        : null;

    /// <summary>The author ID within the history database, when present.</summary>
    public long? UserId { get; init; }
}

/// <summary>An action linked to an object and a revision.</summary>
/// <param name="RevisionId">The ID of the revision in this database.</param>
/// <param name="ItemId">The ID of the history item in this database.</param>
/// <param name="ObjectGuid">The model object's GUID, stored in network byte order.</param>
/// <param name="ObjectType">The stored object type code when present, in the same domain as <see cref="ObjectRow.Type"/>.</param>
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

    /// <summary>The history item's owner ID within the history database, when present.</summary>
    public long? OwnerId { get; init; }

    /// <summary>The stored action-time GUID, when present.</summary>
    public Guid? ActionTimeGuid { get; init; }
}
