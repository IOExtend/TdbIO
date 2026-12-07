using IOScene;

namespace TdbIO.Scene;

internal static class ModelObjectAppearance
{
    internal static RgbaColor? Apply(this ObjectRepresentationAppearance appearance, RgbaColor? fallback)
    {
        var color = appearance.Color is { } rgb ? new RgbaColor(rgb.Red, rgb.Green, rgb.Blue) : fallback;
        return appearance.Opacity == 255 ? color : (color ?? new RgbaColor(200, 200, 200)) with { A = appearance.Opacity };
    }

    internal static ObjectRepresentationEvaluator? Read(TdbSceneOptions options, List<SceneDiagnostic> diagnostics)
    {
        var evaluator = options.ObjectRepresentation?.CreateEvaluator(options.RepresentationGroups, options.MaterialCatalog);
        string? message = evaluator?.Issue switch
        {
            ObjectRepresentationIssue.UnsupportedVisibility =>
                "The saved object representation contains unsupported visibility settings.",
            ObjectRepresentationIssue.UnresolvedGroup =>
                "The saved object representation refers to an unavailable or unsupported object group.",
            ObjectRepresentationIssue.UnsupportedColor =>
                "The saved object representation contains unsupported color settings. Affected objects use their default color.",
            _ => null,
        };
        if (message != null)
            diagnostics.Add(new(SceneSeverity.Warning, "representation-unsupported", message));
        return evaluator;
    }
}
