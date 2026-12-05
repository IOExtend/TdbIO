namespace TdbIO;

/// <summary>The recorded action on an object in a model history revision.</summary>
public enum HistoryObjectActionKind
{
    /// <summary>The action code is absent or unrecognised.</summary>
    Unknown,

    /// <summary>The revision records an addition.</summary>
    Added,

    /// <summary>The revision records a modification.</summary>
    Modified,

    /// <summary>The revision records a removal.</summary>
    Removed,
}
