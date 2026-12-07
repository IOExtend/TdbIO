using TdbIO.Internal;

namespace TdbIO;

public sealed partial class DrawingDocument
{
    /// <summary>Reads complete bolt center patterns confirmed by an associated snapshot and model.</summary>
    /// <returns>Patterns in snapshot order, with model-space centers on each drawing view plane.</returns>
    /// <remarks>The snapshot and model must belong to this drawing. Views without a complete matching pattern yield no result.</remarks>
    public IEnumerable<DrawingBoltPatternProjection> ReadBoltPatternProjections(DrawingSnapshotDocument snapshot, TeklaModel model)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(model);

        var viewIds = ReadViews().GroupBy(view => view.Number).Where(group => group.Count() == 1)
            .ToDictionary(group => group.Key, group => unchecked((int)group.First().Id));
        var references = ReadModelObjectReferences().Where(reference => viewIds.ContainsKey(reference.ViewNumber))
            .ToLookup(reference => (viewIds[reference.ViewNumber], unchecked((int)reference.Id)));

        foreach (var view in snapshot.ReadGraphicViews())
        {
            foreach (var graphics in view.Objects.GroupBy(graphic => graphic.Id))
            {
                using var found = references[(view.Header.Id, graphics.Key)].GetEnumerator();
                if (!found.MoveNext()) continue;
                DrawingModelObjectReference reference = found.Current;
                if (found.MoveNext() || model.FindObject(reference.ModelObjectGuid) is not ModelBolt bolt) continue;

                if (DrawingBoltPatternReader.Match(view.Header, graphics, bolt) is { } centers)
                    yield return new(view.Header.Id, reference.Id, bolt.Id, centers);
            }
        }
    }
}
