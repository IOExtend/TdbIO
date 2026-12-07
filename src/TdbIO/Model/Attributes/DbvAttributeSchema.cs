using TdbIO.Internal;

namespace TdbIO;

/// <summary>The stored user-defined attribute definitions and their object type assignments in an environment database.</summary>
public sealed class DbvAttributeSchema
{
    private readonly Dictionary<uint, DbvAttributeChoice?> _defaultChoices;

    internal DbvAttributeSchema(List<DbvAttributeObjectType> objectTypes, List<DbvAttributeDefinition> definitions,
        List<DbvAttributeAssignment> assignments, List<DbvAttributeChoice> choices, List<DbvAttributeSettings> settings,
        Dictionary<uint, DbvAttributeChoice?> defaultChoices)
    {
        ObjectTypes = objectTypes.AsReadOnly();
        Definitions = definitions.AsReadOnly();
        Assignments = assignments.AsReadOnly();
        Choices = choices.AsReadOnly();
        Settings = settings.AsReadOnly();
        _defaultChoices = defaultChoices;
    }

    /// <summary>The object type names and IDs, in stored order.</summary>
    public IReadOnlyList<DbvAttributeObjectType> ObjectTypes { get; }

    /// <summary>The recognized attribute definitions, in stored order.</summary>
    public IReadOnlyList<DbvAttributeDefinition> Definitions { get; }

    /// <summary>The links from object types to attribute definitions, in stored order.</summary>
    public IReadOnlyList<DbvAttributeAssignment> Assignments { get; }

    /// <summary>The stored option list entries of the attribute definitions, in stored order.</summary>
    public IReadOnlyList<DbvAttributeChoice> Choices { get; }

    /// <summary>The stored attribute settings rows, in stored order. Definitions refer to these rows by ID.</summary>
    public IReadOnlyList<DbvAttributeSettings> Settings { get; }

    /// <summary>
    /// Finds the unique choice whose value code matches the definition's stored default code.
    /// Returns null if the definition or a unique matching choice is absent.
    /// </summary>
    public DbvAttributeChoice? FindDefaultChoice(uint attributeId) => _defaultChoices.GetValueOrDefault(attributeId);
}

/// <summary>A named object type in the DBV@ environment domain.</summary>
/// <param name="Row">The original section row.</param>
/// <param name="Id">The stored object type identifier.</param>
/// <param name="Name">The stored ASCII object type name.</param>
public readonly record struct DbvAttributeObjectType(TableRow Row, uint Id, string Name);

/// <summary>A stored user-defined attribute definition.</summary>
/// <param name="Row">The original section row.</param>
/// <param name="Id">The stored attribute definition identifier.</param>
/// <param name="Name">The stored ASCII attribute name.</param>
/// <param name="Label">The stored label, including any translation key.</param>
/// <param name="Field88">The signed 32-bit field at body offset 88 when the body is 104 bytes, otherwise null.
/// For a definition with choices, this is the stored default choice value code.</param>
public readonly record struct DbvAttributeDefinition(TableRow Row, uint Id, string Name, string Label, int? Field88)
{
    /// <summary>The ID of the settings row in the definition's last 32-bit word, or null when absent.</summary>
    public uint? SettingsId
    {
        get
        {
            if (Row.Body.Length is not (104 or 116 or 172)) return null;
            uint id = Bytes.U32(Row.Body.Span, Row.Body.Length - sizeof(uint));
            return id == 0 ? null : id;
        }
    }
}

/// <summary>A shared user-defined attribute settings row in the DBV@ environment domain.</summary>
/// <param name="Row">The original section row.</param>
/// <param name="Id">The stored settings identifier.</param>
/// <param name="ValueTypeCode">The raw value type code. Different value types can share a code.</param>
/// <param name="SpecialFlag">The stored objects.inp special_flag. Null denotes an unrecognized value.</param>
public readonly record struct DbvAttributeSettings(TableRow Row, uint Id, uint ValueTypeCode, bool? SpecialFlag);

/// <summary>A stored link assigning an attribute definition to an object type.</summary>
/// <param name="Row">The original section row.</param>
/// <param name="Id">The stored assignment identifier.</param>
/// <param name="ObjectTypeId">The ID of the referenced object type.</param>
/// <param name="AttributeId">The ID of the referenced attribute definition.</param>
public readonly record struct DbvAttributeAssignment(TableRow Row, uint Id, uint ObjectTypeId, uint AttributeId);

/// <summary>A stored option list entry of a user-defined attribute.</summary>
/// <param name="Row">The original section row.</param>
/// <param name="Id">The stored choice identifier.</param>
/// <param name="AttributeId">The ID of the referenced attribute definition.</param>
/// <param name="Index">The stored zero-based choice index within the definition.</param>
/// <param name="ValueCode">The stored signed code of this choice.</param>
/// <param name="Label">The stored label, including any translation key.</param>
public readonly record struct DbvAttributeChoice(TableRow Row, uint Id, uint AttributeId, uint Index, int ValueCode, string Label);
