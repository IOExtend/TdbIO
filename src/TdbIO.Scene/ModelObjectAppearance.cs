using IOScene;

namespace TdbIO.Scene;

internal static class ModelObjectAppearance
{
    internal static Func<ModelObject, RgbaColor?>? Read(TdbSceneOptions options, List<SceneDiagnostic> diagnostics)
    {
        if (options.ObjectRepresentation is not { } document) return null;

        var rules = new List<(Predicate<ModelObject>? Group, RgbaColor? Color)>();
        foreach (var rule in document.Rules)
        {
            // Only the standard visible value and explicit RGB or color-by-class are confirmed for this decoder.
            if (rule.VisibilityCode != 10 || rule.AttributeName is not null || (rule.Rgb is null && rule.ColorCode != -2))
                return Unsupported("The saved object representation contains unsupported color or visibility settings.");

            Predicate<ModelObject>? group = null;
            if (rule.GroupName != "All")
            {
                group = options.RepresentationGroups?.GetValueOrDefault(rule.GroupName)?.CreateModelFilter(includeUnresolved: false);
                if (group is null)
                    return Unsupported("The saved object representation refers to an unavailable or unsupported object group.");
            }

            RgbaColor? color = rule.Rgb is { } rgb ? new RgbaColor(rgb.Red, rgb.Green, rgb.Blue) : null;
            rules.Add((group, color));
        }

        return item =>
        {
            foreach (var (group, color) in rules)
                if (group is null || group(item)) return color;
            return null;
        };

        Func<ModelObject, RgbaColor?>? Unsupported(string message)
        {
            diagnostics.Add(new(SceneSeverity.Warning, "representation-unsupported", message));
            return null;
        }
    }
}
