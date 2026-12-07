namespace TdbIO;

/// <summary>A saved set of properties shared by one or more placements.</summary>
/// <param name="Name">The stored set name. Distinct sets can have the same name.</param>
/// <param name="ObjectIndices">The placement indices to which the set applies.</param>
/// <param name="Properties">The stored properties in definition order.</param>
public sealed record TrimBimPropertySet(string Name, IReadOnlyList<int> ObjectIndices, IReadOnlyList<TrimBimProperty> Properties);

/// <summary>One property value in a saved TrimBIM set.</summary>
/// <param name="Name">The stored property name.</param>
/// <param name="Kind">The stored value kind. Future kinds can have unnamed codes.</param>
/// <param name="Value">The stored string, <see cref="int"/>, <see cref="bool"/> or <see cref="double"/>.
/// For an unrecognized kind, the encoded word is returned as a <see cref="uint"/>.</param>
public readonly record struct TrimBimProperty(string Name, TrimBimPropertyKind Kind, object Value)
{
    /// <summary>The saved description, when the cache records one.</summary>
    public string? Description { get; init; }
}

/// <summary>Identifies the storage and measurement kind of a TrimBIM property.</summary>
public enum TrimBimPropertyKind : uint
{
    /// <summary>A length in the cache's property units.</summary>
    Length = 0,
    /// <summary>An area in the cache's property units.</summary>
    Area = 1,
    /// <summary>A volume in the cache's property units.</summary>
    Volume = 2,
    /// <summary>A mass in the cache's property units.</summary>
    Mass = 3,
    /// <summary>An angle in the cache's property units.</summary>
    Angle = 4,
    /// <summary>Text.</summary>
    Text = 5,
    /// <summary>A signed integer.</summary>
    Integer = 6,
    /// <summary>A real number without a specific measurement kind.</summary>
    Number = 7,
    /// <summary>A true or false value.</summary>
    Boolean = 10,
}
