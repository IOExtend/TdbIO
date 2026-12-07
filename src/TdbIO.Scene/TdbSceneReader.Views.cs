using System.Collections.ObjectModel;
using System.Globalization;
using IOScene;

namespace TdbIO.Scene;

public static partial class TdbSceneReader
{
    private static (IReadOnlyDictionary<string, BoundingBox3d> Bounds,
        IReadOnlyDictionary<string, IReadOnlyList<long>> HiddenElements) AddModelViews(SceneDocument scene, TeklaModel model,
        TdbSceneOptions options, IReadOnlyDictionary<long, ModelObject>? viewObjects, List<SceneDiagnostic> diagnostics)
    {
        if (options.ModelViews is not { Count: > 0 } views)
            return (ReadOnlyDictionary<string, BoundingBox3d>.Empty,
                ReadOnlyDictionary<string, IReadOnlyList<long>>.Empty);

        var workAreas = new Dictionary<string, BoundingBox3d>(StringComparer.Ordinal);
        var hiddenElements = new Dictionary<string, IReadOnlyList<long>>(StringComparer.Ordinal);
        var hiddenByType = new Dictionary<ModelViewVisibility, IReadOnlyList<long>>();
        var hiddenByFilter = new Dictionary<string, IReadOnlyList<long>?>(StringComparer.Ordinal);
        if (viewObjects is not null && options.ModelViewFilters is { } filters)
        {
            foreach (string name in views.Select(view => view.FilterName).Distinct(StringComparer.Ordinal))
            {
                if (!filters.TryGetValue(name, out var group)) continue;
                var filter = group.CreateModelFilter(options.MaterialCatalog, includeUnresolved: true);
                hiddenByFilter.Add(name, filter is null ? null : Array.AsReadOnly(viewObjects
                    .Where(entry => !filter(entry.Value)).Select(entry => entry.Key).ToArray()));
            }
        }
        bool hasFilters = hiddenByFilter.Values.Any(hidden => hidden is not null);
        const ModelViewObjectTypes nativeTypes = ModelViewObjectTypes.Parts | ModelViewObjectTypes.BoltHoles |
            ModelViewObjectTypes.Welds | ModelViewObjectTypes.Reinforcement;
        const ModelViewObjectTypes referenceType = ModelViewObjectTypes.ReferenceObjects;
        var modelTypes = scene.Models.Count > 1 ? nativeTypes | referenceType : nativeTypes;
        long[]? referenceElementIds = null;
        foreach (var view in views)
        {
            if (string.IsNullOrWhiteSpace(view.Name)) continue;

            var (min, max) = view.GetAxisAlignedWorkArea();
            var bounds = new BoundingBox3d(ToMetres(min), ToMetres(max));
            double radius = bounds.Size.Length / 2;
            var (axisX, axisY) = view.GetActiveDisplayAxes();
            var right = new Vector3d(axisX.X, axisX.Y, axisX.Z).Normalized();
            var up = new Vector3d(axisY.X, axisY.Y, axisY.Z).Normalized();
            var normal = Vector3d.Cross(right, up).Normalized();
            if (bounds.IsEmpty || radius <= 0 || !double.IsFinite(radius) || normal == Vector3d.Zero ||
                !double.IsFinite(normal.LengthSquared))
                continue;

            const double fieldOfView = Math.PI / 4;
            bool perspective = view.Projection == ModelViewProjection.Perspective;
            double distance = radius / (perspective ? Math.Sin(fieldOfView / 2) : Math.Tan(fieldOfView / 2));
            string id = view.Id.ToString(CultureInfo.InvariantCulture);
            if (!workAreas.TryAdd(id, bounds)) continue;
            IReadOnlyList<long>? typeHidden = null;
            if (view.Visibility is { } visibility && viewObjects is not null)
            {
                var flags = new ModelViewVisibility(visibility.ModelObjects & modelTypes, visibility.InsideComponents & nativeTypes);
                if (!hiddenByType.TryGetValue(flags, out var elementIds))
                {
                    IEnumerable<long> ids = (flags.ModelObjects & flags.InsideComponents & nativeTypes) == nativeTypes ? [] : viewObjects
                        .Where(entry => !flags.IsVisible(GetVisibilityType(entry.Value), model, entry.Value.Id))
                        .Select(entry => entry.Key);
                    if ((modelTypes & referenceType) != 0 && (flags.ModelObjects & referenceType) == 0)
                    {
                        referenceElementIds ??= scene.Elements.Where(element => element.ModelId != ModelId)
                            .Select(element => element.Id).ToArray();
                        ids = ids.Concat(referenceElementIds);
                    }
                    elementIds = Array.AsReadOnly(ids.ToArray());
                    hiddenByType.Add(flags, elementIds);
                }
                typeHidden = elementIds;
            }

            IReadOnlyList<long>? groupHidden = null;
            if (hiddenByFilter.TryGetValue(view.FilterName, out groupHidden) && groupHidden is null)
                diagnostics.Add(new(SceneSeverity.Warning, "view-filter-unsupported",
                    $"The saved object group filter on model view {id} contains unsupported rules."));
            if (typeHidden is not null && groupHidden is { Count: > 0 })
                hiddenElements.Add(id, Array.AsReadOnly(typeHidden.Union(groupHidden).Order().ToArray()));
            else if (typeHidden is not null || hasFilters)
                hiddenElements.Add(id, typeHidden ?? groupHidden ?? []);

            scene.Viewpoints.Add(new SceneViewpoint
            {
                Id = id,
                Name = view.Name,
                Camera = new SceneCamera
                {
                    Position = bounds.Center + distance * normal,
                    Target = bounds.Center,
                    Up = up,
                    Projection = perspective ? SceneProjection.Perspective : SceneProjection.Orthographic,
                    FieldOfView = fieldOfView,
                    NearDistance = distance - radius,
                    FarDistance = distance + radius,
                },
            });
        }
        return (new ReadOnlyDictionary<string, BoundingBox3d>(workAreas),
            new ReadOnlyDictionary<string, IReadOnlyList<long>>(hiddenElements));
    }

    private static ModelViewObjectTypes GetVisibilityType(ModelObject item) => item switch
    {
        ModelPart => ModelViewObjectTypes.Parts,
        ModelBolt => ModelViewObjectTypes.BoltHoles, // Bolt groups are displayed as passages through parts.
        ModelWeld => ModelViewObjectTypes.Welds,
        ModelReinforcement or ModelGeneratedReinforcementGroup => ModelViewObjectTypes.Reinforcement,
        _ => ModelViewObjectTypes.None,
    };
}
