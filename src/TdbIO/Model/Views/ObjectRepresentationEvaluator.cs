namespace TdbIO;

/// <summary>The outcome of preparing the saved object representation rules.</summary>
public enum ObjectRepresentationIssue
{
    /// <summary>All applicable saved settings are supported.</summary>
    None,

    /// <summary>Some colors use the object defaults while their opacity settings still apply.</summary>
    UnsupportedColor,

    /// <summary>The saved visibility includes an unsupported setting.</summary>
    UnsupportedVisibility,

    /// <summary>A required object group is unavailable or contains unsupported rules.</summary>
    UnresolvedGroup,
}

/// <summary>The appearance selected for a model object by the saved rules.</summary>
/// <param name="Color">The explicit RGB override, or null to use the object's default color.</param>
/// <param name="Opacity">The selected 8-bit opacity.</param>
public readonly record struct ObjectRepresentationAppearance(ObjectRepresentationRgb? Color, byte Opacity);

/// <summary>Evaluates saved Tekla appearance rules and object groups against native model objects.</summary>
public sealed class ObjectRepresentationEvaluator
{
    private readonly record struct Rule(Predicate<ModelObject>? Group, ObjectRepresentationRgb? Color, byte Opacity, bool KeepColor);

    private readonly IReadOnlyList<Rule> _rules;

    private ObjectRepresentationEvaluator(IReadOnlyList<Rule> rules, ObjectRepresentationIssue issue)
    {
        _rules = rules;
        Issue = issue;
    }

    /// <summary>Reports unsupported settings found while preparing the rules.</summary>
    public ObjectRepresentationIssue Issue { get; }

    /// <summary>Evaluates the saved rule order for the given object.</summary>
    /// <returns>The selected appearance, or null when no usable rule applies.</returns>
    public ObjectRepresentationAppearance? Evaluate(ModelObject item)
    {
        ArgumentNullException.ThrowIfNull(item);
        byte? opacity = null;
        foreach (var rule in _rules)
        {
            if (rule.Group is not null && !rule.Group(item)) continue;
            opacity ??= rule.Opacity;
            if (!rule.KeepColor) return new ObjectRepresentationAppearance(rule.Color, opacity.Value);
        }
        return opacity is byte value ? new ObjectRepresentationAppearance(null, value) : null;
    }

    internal static ObjectRepresentationEvaluator Create(IReadOnlyList<ObjectRepresentationRule> savedRules,
        IReadOnlyDictionary<string, ObjectGroupDocument>? groups, MaterialCatalogDocument? materialCatalog = null)
    {
        var rules = new List<Rule>();
        var issue = ObjectRepresentationIssue.None;
        foreach (var rule in savedRules)
        {
            // Tekla skips the whole row when its visibility is As is.
            if (rule.VisibilityCode == -1) continue;
            if (rule.Opacity is not byte opacity)
                return new ObjectRepresentationEvaluator([], ObjectRepresentationIssue.UnsupportedVisibility);

            Predicate<ModelObject>? group = null;
            if (rule.GroupName != "All")
            {
                group = groups?.GetValueOrDefault(rule.GroupName)?.CreateModelFilter(materialCatalog, includeUnresolved: false);
                if (group is null)
                    return new ObjectRepresentationEvaluator([], ObjectRepresentationIssue.UnresolvedGroup);
            }

            bool usesAttribute = rule.AttributeName is not null;
            var color = usesAttribute ? null : rule.Rgb;
            if (usesAttribute || (color is null && rule.ColorCode is not (-2 or -1)))
                issue = ObjectRepresentationIssue.UnsupportedColor;
            rules.Add(new Rule(group, color, opacity, !usesAttribute && color is null && rule.ColorCode == -1));
        }
        return new ObjectRepresentationEvaluator(rules, issue);
    }
}
