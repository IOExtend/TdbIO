namespace TdbIO;

/// <summary>The stored user-defined attribute definitions and their object type assignments in an environment database.</summary>
public sealed class DbvAttributeSchema
{
    internal DbvAttributeSchema(List<DbvAttributeObjectType> objectTypes, List<DbvAttributeDefinition> definitions,
        List<DbvAttributeAssignment> assignments, List<DbvAttributeChoice> choices)
    {
        ObjectTypes = objectTypes.AsReadOnly();
        Definitions = definitions.AsReadOnly();
        Assignments = assignments.AsReadOnly();
        Choices = choices.AsReadOnly();
    }

    /// <summary>The object type names and IDs, in stored order.</summary>
    public IReadOnlyList<DbvAttributeObjectType> ObjectTypes { get; }

    /// <summary>The recognized attribute definitions, in stored order.</summary>
    public IReadOnlyList<DbvAttributeDefinition> Definitions { get; }

    /// <summary>The links from object types to attribute definitions, in stored order.</summary>
    public IReadOnlyList<DbvAttributeAssignment> Assignments { get; }

    /// <summary>The stored option list entries of the attribute definitions, in stored order.</summary>
    public IReadOnlyList<DbvAttributeChoice> Choices { get; }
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
/// <param name="Field88">The signed 32-bit field at body offset 88 when the body is 104 bytes, otherwise null.</param>
public readonly record struct DbvAttributeDefinition(TableRow Row, uint Id, string Name, string Label, int? Field88);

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
