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
                var filter = group.CreateModelFilter();
                hiddenByFilter.Add(name, filter is null ? null : Array.AsReadOnly(viewObjects
                    .Where(entry => !filter(entry.Value)).Select(entry => entry.Key).ToArray()));
            }
        }
        bool hasFilters = hiddenByFilter.Values.Any(hidden => hidden is not null);
        foreach (var view in views)
        {
            if (string.IsNullOrWhiteSpace(view.Name)) continue;

            BoundingBox3d bounds = ViewBounds(view);
            double radius = bounds.Size.Length / 2;
            bool useViewPlane = view.DisplayOrientation == ModelViewDisplayOrientation.ViewPlane;
            var axisX = useViewPlane ? view.ViewAxisX : view.DisplayAxisX;
            var axisY = useViewPlane ? view.ViewAxisY : view.DisplayAxisY;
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
                const ModelViewObjectTypes supported = ModelViewObjectTypes.Parts | ModelViewObjectTypes.BoltHoles |
                    ModelViewObjectTypes.Welds | ModelViewObjectTypes.Reinforcement;
                var flags = new ModelViewVisibility(visibility.ModelObjects & supported, visibility.InsideComponents & supported);
                if (!hiddenByType.TryGetValue(flags, out var elementIds))
                {
                    elementIds = (flags.ModelObjects & flags.InsideComponents) == supported ? [] : Array.AsReadOnly(viewObjects
                        .Where(entry => (GetVisibilityType(entry.Value) & ~VisibleTypes(entry.Value, model, flags)) != 0)
                        .Select(entry => entry.Key).ToArray());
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

    private static ModelViewObjectTypes VisibleTypes(ModelObject item, TeklaModel model, ModelViewVisibility visibility)
    {
        if (item.ParentId is int parent && parent != item.Id && model.FindConnection(parent) is not null)
            return visibility.InsideComponents;

        return visibility.ModelObjects | visibility.InsideComponents;
    }

    private static ModelViewObjectTypes GetVisibilityType(ModelObject item) => item switch
    {
        ModelPart => ModelViewObjectTypes.Parts,
        ModelBolt => ModelViewObjectTypes.BoltHoles, // Bolt groups are displayed as passages through parts.
        ModelWeld => ModelViewObjectTypes.Welds,
        ModelReinforcement or ModelGeneratedReinforcementGroup => ModelViewObjectTypes.Reinforcement,
        _ => ModelViewObjectTypes.None,
    };

    private static BoundingBox3d ViewBounds(ModelViewRow view)
    {
        var bounds = new BoundingBox3d(ToMetres(view.WorkAreaMin), ToMetres(view.WorkAreaMax));
        if (view.ViewOrigin is not { } origin || view.DepthUp < 0 || view.DepthDown < 0)
            return bounds;

        var x = new Vector3d(view.ViewAxisX.X, view.ViewAxisX.Y, view.ViewAxisX.Z);
        var y = new Vector3d(view.ViewAxisY.X, view.ViewAxisY.Y, view.ViewAxisY.Z);
        var normal = Vector3d.Cross(x, y).Normalized();
        double up = view.DepthUp * SectionExtrusionFrame.MetresPerMillimetre;
        double down = view.DepthDown * SectionExtrusionFrame.MetresPerMillimetre;
        var centre = ToMetres(origin);
        // IOViewer's box is axis-aligned. Only an axis-aligned depth slab can be intersected with it exactly.
        if (normal == Vector3d.UnitX || normal == -Vector3d.UnitX)
            return new(bounds.Min with { X = Math.Max(bounds.Min.X, centre.X - (normal.X > 0 ? down : up)) },
                bounds.Max with { X = Math.Min(bounds.Max.X, centre.X + (normal.X > 0 ? up : down)) });
        if (normal == Vector3d.UnitY || normal == -Vector3d.UnitY)
            return new(bounds.Min with { Y = Math.Max(bounds.Min.Y, centre.Y - (normal.Y > 0 ? down : up)) },
                bounds.Max with { Y = Math.Min(bounds.Max.Y, centre.Y + (normal.Y > 0 ? up : down)) });
        if (normal == Vector3d.UnitZ || normal == -Vector3d.UnitZ)
            return new(bounds.Min with { Z = Math.Max(bounds.Min.Z, centre.Z - (normal.Z > 0 ? down : up)) },
                bounds.Max with { Z = Math.Min(bounds.Max.Z, centre.Z + (normal.Z > 0 ? up : down)) });
        return bounds;
    }
}
