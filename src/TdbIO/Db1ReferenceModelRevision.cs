namespace TdbIO;

/// <summary>A saved revision of a reference model.</summary>
/// <param name="Row">The original table 123 row, including its marker and transaction bounds.</param>
/// <param name="Id">The saved revision identifier.</param>
/// <param name="ReferenceModelId">The reference model whose saved revision list contains this record.</param>
/// <param name="Hash">The revision hash text as stored.</param>
/// <param name="IsCurrentRevision">True if this entry uniquely matches the reference model's current revision hash.</param>
public readonly record struct Db1ReferenceModelRevision(TableRow Row, int Id, int ReferenceModelId, string Hash,
    bool IsCurrentRevision)
{
    /// <summary>The saved file name extracted from the revision's stored path field.</summary>
    public string FileName { get; internal init; } = "";

    /// <summary>The recorded time of import, in UTC.</summary>
    public DateTimeOffset ImportedAtUtc { get; internal init; }

    /// <summary>The stored owner identifier. Owners are in <see cref="Db1Document.ReadOwnerRecords"/>.</summary>
    public int OwnerId { get; internal init; }

    /// <summary>The recorded last modification time of the source file, in UTC.</summary>
    public DateTimeOffset SourceModifiedAtUtc { get; internal init; }

    /// <summary>The cache file path relative to the model folder for supported file types, when available.</summary>
    public string? CachedRelativePath { get; internal init; }

    /// <summary>The expected converted TrimBIM cache path relative to the model folder for a supported source format.</summary>
    public string? CachedTrimBimRelativePath => Path.ChangeExtension(CachedRelativePath, ".trb");
}
