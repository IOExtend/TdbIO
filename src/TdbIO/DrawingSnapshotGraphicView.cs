namespace TdbIO;

/// <summary>A view and its graphic objects in a drawing snapshot.</summary>
/// <param name="Header">The stored view header.</param>
/// <param name="Objects">The physical graphic records in file order, including repeated object IDs.</param>
public readonly record struct DrawingSnapshotGraphicView(DrawingSnapshotViewHeader Header,
    IReadOnlyList<DrawingSnapshotGraphicObject> Objects);
