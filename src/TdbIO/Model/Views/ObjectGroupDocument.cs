using System.Text;
using TdbIO.Internal;

namespace TdbIO;

/// <summary>A Tekla object group file containing the saved rules of a filter or representation group.</summary>
public sealed class ObjectGroupDocument : TdbDocument
{
    private ObjectGroupDocument(string encodingName, string version, IReadOnlyList<ObjectGroupRule> rules)
        : base(TdbFileKind.ObjectGroup, [])
    {
        EncodingName = encodingName;
        Version = version;
        Rules = rules;
    }

    /// <summary>The encoding used to decode the file.</summary>
    public string EncodingName { get; }

    /// <summary>The version token stored in the file.</summary>
    public string Version { get; }

    /// <summary>The saved rules in file order, including disabled rules.</summary>
    public IReadOnlyList<ObjectGroupRule> Rules { get; }

    /// <summary>Whether an enabled material type rule uses a material catalog.</summary>
    public bool RequiresMaterialCatalog =>
        Rules.Any(rule => rule is { Enabled: true, Category: "TemplateCategory", Property: "MATERIAL_TYPE" });

    /// <summary>Creates a predicate for supported model filter rules, or returns null if the rules cannot be evaluated.</summary>
    /// <remarks>An unresolved template property only excludes an object when the expression is otherwise false.</remarks>
    public Predicate<ModelObject>? CreateModelFilter() => CreateModelFilter(includeUnresolved: true);

    /// <summary>Creates a predicate and controls whether an unresolved match is included.</summary>
    /// <param name="includeUnresolved">True to include unresolved objects, or false to require a confirmed match.</param>
    public Predicate<ModelObject>? CreateModelFilter(bool includeUnresolved) =>
        CreateModelFilter(materialCatalog: null, includeUnresolved);

    /// <summary>Creates a filter that can resolve template material types from a model's catalog.</summary>
    /// <param name="materialCatalog">The material catalog for the model, or null for rules without catalog lookups.</param>
    /// <param name="includeUnresolved">True to include unresolved objects, or false to require a confirmed match.</param>
    public Predicate<ModelObject>? CreateModelFilter(MaterialCatalogDocument? materialCatalog, bool includeUnresolved) =>
        ObjectGroupFilter.Compile(Rules, includeUnresolved, materialCatalog);

    internal static ObjectGroupDocument Create(byte[] data, Encoding? encoding)
    {
        string text = TextDecoding.Decode(data, encoding, out string encodingName);
        var (version, rules) = new ObjectGroupReader(text).Read();
        return new(encodingName, version, rules);
    }
}

/// <summary>A stored object group rule. The text fields retain the stored Tekla tokens.</summary>
/// <param name="OpeningParentheses">The stored opening parenthesis count before the rule.</param>
/// <param name="Enabled">Whether the row's checkbox is selected.</param>
/// <param name="Category">The stored category token.</param>
/// <param name="Property">The stored property token.</param>
/// <param name="PropertyLabel">The stored property display label or label token.</param>
/// <param name="Comparison">The comparison operator token.</param>
/// <param name="ComparisonLabel">The stored comparison display label or label token.</param>
/// <param name="Value">The original value token, including quotes and control characters.</param>
/// <param name="ClosingParentheses">The stored closing parenthesis count after the rule.</param>
/// <param name="Connector">The stored connector to the next rule.</param>
public sealed record ObjectGroupRule(int OpeningParentheses, bool Enabled, string Category, string Property,
    string PropertyLabel, string Comparison, string ComparisonLabel, string Value, int ClosingParentheses, string Connector);
