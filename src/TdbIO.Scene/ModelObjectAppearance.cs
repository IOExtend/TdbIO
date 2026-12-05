using IOScene;

namespace TdbIO.Scene;

internal readonly record struct ModelObjectAppearance(RgbaColor? Color, byte Opacity)
{
    internal RgbaColor? Apply(RgbaColor? fallback)
    {
        var color = Color ?? fallback;
        return Opacity == 255 ? color : (color ?? new RgbaColor(200, 200, 200)) with { A = Opacity };
    }

    internal static Func<ModelObject, ModelObjectAppearance?>? Read(TdbSceneOptions options, List<SceneDiagnostic> diagnostics)
    {
        if (options.ObjectRepresentation is not { } document) return null;

        var rules = new List<(Predicate<ModelObject>? Group, RgbaColor? Color, byte Opacity, bool KeepColor)>();
        bool hasUnsupportedColor = false;
        foreach (var rule in document.Rules)
        {
            // Tekla ignores the whole row when its visibility is As is.
            if (rule.VisibilityCode == -1) continue;
            if (rule.Opacity is not byte opacity)
                return Unsupported("The saved object representation contains unsupported visibility settings.");

            Predicate<ModelObject>? group = null;
            if (rule.GroupName != "All")
            {
                group = options.RepresentationGroups?.GetValueOrDefault(rule.GroupName)?.CreateModelFilter(includeUnresolved: false);
                if (group is null)
                    return Unsupported("The saved object representation refers to an unavailable or unsupported object group.");
            }

            bool usesAttribute = rule.AttributeName is not null;
            RgbaColor? color = !usesAttribute && rule.Rgb is { } rgb ? new RgbaColor(rgb.Red, rgb.Green, rgb.Blue) : null;
            hasUnsupportedColor |= usesAttribute || (color is null && rule.ColorCode is not (-2 or -1));
            rules.Add((group, color, opacity, !usesAttribute && color is null && rule.ColorCode == -1));
        }
        if (hasUnsupportedColor)
            diagnostics.Add(new(SceneSeverity.Warning, "representation-unsupported",
                "The saved object representation contains unsupported color settings. Affected objects use their default color."));

        return item =>
        {
            byte? opacity = null;
            foreach (var rule in rules)
            {
                if (rule.Group is not null && !rule.Group(item)) continue;
                opacity ??= rule.Opacity;
                if (!rule.KeepColor) return new ModelObjectAppearance(rule.Color, opacity.Value);
            }
            return opacity is byte value ? new ModelObjectAppearance(null, value) : null;
        };

        Func<ModelObject, ModelObjectAppearance?>? Unsupported(string message)
        {
            diagnostics.Add(new(SceneSeverity.Warning, "representation-unsupported", message));
            return null;
        }
    }
}
