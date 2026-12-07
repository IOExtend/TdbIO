using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace TdbIO.Internal;

internal static class ObjectGroupFilter
{
    internal static Predicate<ModelObject>? Compile(IReadOnlyList<ObjectGroupRule> rules, bool includeUnresolved = true,
        MaterialCatalogDocument? materialCatalog = null)
    {
        var groups = new Stack<Group>();
        groups.Push(new());
        string connector = "&&";
        foreach (var rule in rules)
        {
            if (!rule.Enabled) continue;
            if (rule.OpeningParentheses > 3 || rule.ClosingParentheses > 3 || Rule(rule, materialCatalog) is not { } predicate)
                return null;
            for (int i = 0; i < rule.OpeningParentheses; i++)
            {
                if (groups.Count == 4) return null;
                groups.Push(new(connector));
                connector = "&&";
            }
            if (!groups.Peek().Add(predicate, connector)) return null;
            for (int i = 0; i < rule.ClosingParentheses; i++)
            {
                if (groups.Count == 1) return null;
                var group = groups.Pop();
                if (!groups.Peek().Add(group.Evaluate, group.ConnectorFromParent)) return null;
            }
            connector = rule.Connector is "" or "Empty" ? "&&" : rule.Connector;
        }

        if (groups.Count != 1) return null;
        var root = groups.Pop();
        return obj => root.Evaluate(obj) ?? includeUnresolved;
    }

    private static Func<ModelObject, bool?>? Rule(ObjectGroupRule rule, MaterialCatalogDocument? materialCatalog)
    {
        if (ReadValues(rule.Value) is not { } values) return null;
        if (rule is { Category: "co_object", Property: "proOBJECT_TYPE" })
            return ObjectTypeRule(rule.Comparison, values);
        if (rule is { Category: "co_part", Property: "proPrimaryPart" })
            return PrimaryPartRule(rule.Comparison, values);

        Func<ModelObject, double?>? number = (rule.Category, rule.Property) switch
        {
            ("co_part", "proCLASS") => obj => (obj as ModelPart)?.Class,
            ("co_part", "proPHASE") => obj => (obj as ModelPart)?.Phase,
            ("co_part", "proSTARTNUMBER") => obj => (obj as ModelPart)?.StartNumber,
            ("co_assembly", "proSTARTNUMBER") => obj => (obj as ModelAssembly)?.StartNumber,
            _ => null,
        };
        if (number is not null)
            return NumericRule(number, rule.Comparison, values);

        Func<ModelObject, string?>? property = (rule.Category, rule.Property) switch
        {
            ("co_part", "proNAME") => obj => (obj as ModelPart)?.Name,
            ("co_part", "proPROFILE") => obj => (obj as ModelPart)?.Profile,
            ("co_part", "proMATERIAL") => obj => (obj as ModelPart)?.Material,
            ("co_part", "proSERIE") => obj => (obj as ModelPart)?.Prefix,
            ("co_part", "TSD_STATUS" or "TEDDS_DOCUMENT") => obj => obj is ModelPart part
                ? part.GetStringAttribute(rule.Property) ?? string.Empty : null,
            ("co_assembly", "proNUMBERING_SERIE") => obj => (obj as ModelAssembly)?.Prefix,
            ("co_assembly", "proNAME") => obj => (obj as ModelAssembly)?.Name,
            ("co_pour_object", "proPOUR_TYPE") => obj => (obj as ModelPourObject)?.PourType,
            ("TemplateCategory", "MAINPART.NAME") => obj => (obj as ModelAssembly)?.MainPart?.Name,
            ("TemplateCategory", "MATERIAL_TYPE") when materialCatalog is not null =>
                obj => MaterialTypeName(obj, materialCatalog),
            ("TemplateCategory", "NAME") => obj => obj switch { ModelPart p => p.Name, ModelAssembly a => a.Name, _ => null },
            _ => null,
        };
        if (property is null || rule.Comparison is not ("==" or "!=" or "*CONTAINS*" or "*ENDS*")) return null;
        var patterns = new List<Regex>();
        foreach (string value in values)
        {
            if (Pattern(value, rule.Comparison) is not { } pattern) return null;
            patterns.Add(pattern);
        }
        bool exclude = rule.Comparison == "!=";
        return obj => property(obj) is { } value
            ? patterns.Any(pattern => pattern.IsMatch(value)) != exclude
            : rule.Category == "TemplateCategory" ? null : false;
    }

    private static string? MaterialTypeName(ModelObject obj, MaterialCatalogDocument catalog)
    {
        string? name = obj switch
        {
            ModelPart part => part.Material,
            ModelAssembly assembly => assembly.MainPart?.Material,
            _ => null,
        };
        if (name is null) return null;

        return catalog.FindGrade(name)?.MaterialType switch
        {
            MaterialCatalogType.Steel => "STEEL",
            MaterialCatalogType.Concrete => "CONCRETE",
            MaterialCatalogType.Timber => "TIMBER",
            MaterialCatalogType.Miscellaneous => "MISCELLANEOUS",
            _ => null,
        };
    }

    private static Func<ModelObject, bool?>? ObjectTypeRule(string comparison, string[] values)
    {
        if (comparison is not ("==" or "!=")) return null;

        var matches = new List<Predicate<ModelObject>>(values.Length);
        foreach (string value in values)
        {
            Predicate<ModelObject>? match = value switch
            {
                "albl_Part" => obj => obj is ModelPart { IsCuttingOperand: false },
                "albl_Assembly" => obj => obj is ModelAssembly,
                "albl_BoltGroup" => obj => obj is ModelBolt,
                "albl_Weld" => obj => obj is ModelWeld,
                "albl_Reinforcement_bar" => obj => obj is ModelReinforcement or ModelGeneratedReinforcementGroup,
                "albl_Pour_object" => obj => obj is ModelPourObject,
                _ => null,
            };
            if (match is null) return null;
            matches.Add(match);
        }

        bool include = comparison == "==";
        return obj => matches.Exists(match => match(obj)) == include;
    }

    private static Func<ModelObject, bool?>? PrimaryPartRule(string comparison, string[] values)
    {
        if (comparison is not ("==" or "!=") || values.Any(value => value is not ("0" or "1")))
            return null;

        bool equals = comparison == "==";
        return obj => obj switch
        {
            ModelPart { Assembly.MainPart: not null } part => values.Contains(part.IsMainPart ? "1" : "0") == equals,
            ModelPart => null,
            _ => false,
        };
    }

    private static Func<ModelObject, bool?>? NumericRule(Func<ModelObject, double?> property, string operation, string[] values)
    {
        double[] numbers = new double[values.Length];
        for (int i = 0; i < values.Length; i++)
            if (!double.TryParse(values[i], NumberStyles.Float, CultureInfo.InvariantCulture, out numbers[i]) ||
                !double.IsFinite(numbers[i]))
                return null;
        if (operation is "==" or "!=")
            return obj => property(obj) is double value && numbers.Contains(value) == (operation == "==");
        if (numbers.Length != 1) return null;
        double limit = numbers[0];
        return operation switch
        {
            ">" => obj => property(obj) > limit,
            ">=" => obj => property(obj) >= limit,
            "<" => obj => property(obj) < limit,
            "<=" => obj => property(obj) <= limit,
            _ => null,
        };
    }

    private static string[]? ReadValues(string value)
    {
        if (value is "" or "Empty") return [""];
        var values = new List<string>();
        int position = 0;
        while (position < value.Length)
        {
            if (Separator(value[position]))
            {
                position++;
                continue;
            }
            int start = position;
            if (value[position] == '"')
            {
                int close = value.IndexOf('"', position + 1);
                if (close < 0 || (close + 1 < value.Length && !Separator(value[close + 1]))) return null;
                values.Add(value[(start + 1)..close].Replace('\u0002', ' '));
                position = close + 1;
                continue;
            }
            while (position < value.Length && !Separator(value[position]))
            {
                if (value[position] == '"') return null;
                position++;
            }
            values.Add(value[start..position]);
        }
        return values.Count > 0 ? values.ToArray() : [""];

        static bool Separator(char character) => char.IsWhiteSpace(character) || character == '\u0002';
    }

    private static Regex? Pattern(string value, string comparison)
    {
        var pattern = new StringBuilder(comparison is "==" or "!=" ? @"\A" : "");
        for (int i = 0; i < value.Length; i++)
        {
            switch (value[i])
            {
                case '*':
                    pattern.Append(".*");
                    break;
                case '?':
                    pattern.Append('.');
                    break;
                case '[':
                    int end = value.IndexOf(']', i + 1);
                    if (end <= i + 1) return null;
                    pattern.Append("(?:");
                    for (int j = i + 1; j < end; j++)
                    {
                        if (j > i + 1) pattern.Append('|');
                        pattern.Append(Regex.Escape(value[j].ToString()));
                    }
                    pattern.Append(')');
                    i = end;
                    break;
                default:
                    pattern.Append(Regex.Escape(value[i].ToString()));
                    break;
            }
        }
        if (comparison != "*CONTAINS*") pattern.Append(@"\z");
        try
        {
            return new(pattern.ToString(), RegexOptions.NonBacktracking | RegexOptions.CultureInvariant | RegexOptions.Singleline);
        }
        catch (NotSupportedException)
        {
            return null;
        }
    }

    private sealed class Group(string connectorFromParent = "&&")
    {
        private readonly List<Func<ModelObject, bool?>> predicates = [];
        private string? connector;
        internal string ConnectorFromParent { get; } = connectorFromParent;

        internal bool Add(Func<ModelObject, bool?> predicate, string previousConnector)
        {
            if (predicates.Count != 0)
            {
                // Require explicit brackets for mixed operators at the same level.
                if (previousConnector is not ("&&" or "||") || (connector is not null && connector != previousConnector))
                    return false;
                connector = previousConnector;
            }
            predicates.Add(predicate);
            return true;
        }

        internal bool? Evaluate(ModelObject item)
        {
            bool decisiveValue = connector == "||";
            bool unknown = false;
            foreach (var predicate in predicates)
            {
                bool? result = predicate(item);
                if (result == decisiveValue) return decisiveValue;
                unknown |= result is null;
            }
            return unknown ? null : !decisiveValue;
        }
    }
}
