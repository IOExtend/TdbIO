using TdbIO.Internal;

namespace TdbIO;

/// <summary>A point in the custom profile frame, in millimetres.</summary>
public readonly record struct LegacyReferenceProfilePoint(double X, double Y);

/// <summary>The matching end profile of a custom extrusion in an older reference cache.</summary>
/// <param name="ObjectId">The saved foreign object key.</param>
/// <param name="Outer">The outer contour in the nominal start face's saved order.</param>
/// <param name="Holes">The hole contours in that face's saved order.</param>
public sealed record LegacyReferenceCustomProfile(uint ObjectId, IReadOnlyList<LegacyReferenceProfilePoint> Outer,
    IReadOnlyList<IReadOnlyList<LegacyReferenceProfilePoint>> Holes);

public sealed partial class LegacyReferenceAttributesDocument
{
    /// <summary>Resolves custom extrusion profiles from matching saved mesh end faces.</summary>
    /// <param name="instances">The instance table from the same cache.</param>
    /// <param name="definitions">The saved geometry definitions from the same cache.</param>
    /// <remarks>Requires one mesh instance and one face at each nominal end. Corresponding contour coordinates
    /// must agree to within 0.1 mm in each axis. Results follow instance order and use the saved profile frame.</remarks>
    public IEnumerable<LegacyReferenceCustomProfile> ResolveCustomProfiles(LegacyReferenceInstancesDocument instances,
        LegacyReferenceDefinitionsDocument definitions)
    {
        ArgumentNullException.ThrowIfNull(instances);
        ArgumentNullException.ThrowIfNull(definitions);
        if (CustomExtrusions.Count == 0) yield break;

        var meshes = definitions.Meshes.ToDictionary(mesh => mesh.Id);
        var groups = instances.Instances.Where(instance => CustomExtrusions.ContainsKey(instance.ObjectId))
            .ToLookup(instance => instance.ObjectId);
        foreach (var group in groups)
        {
            if (group.Skip(1).Any()) continue;
            var instance = group.First();
            if (meshes.TryGetValue(instance.DefinitionId, out var mesh) &&
                LegacyReferenceProfileResolver.Resolve(CustomExtrusions[group.Key], instance, mesh) is { } profile)
                yield return profile;
        }
    }
}
