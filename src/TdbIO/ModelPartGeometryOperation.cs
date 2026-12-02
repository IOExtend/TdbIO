namespace TdbIO;

/// <summary>A stored solid operation linking a target part to the part that supplies the operand geometry.</summary>
/// <param name="Relation">The active relationship row from table 16.</param>
/// <param name="Operand">The linked part record with its profile, axes and any stored contour.</param>
public sealed record ModelPartGeometryOperation(RelationRow Relation, ModelPart Operand)
{
    /// <summary>Whether the relationship represents a part cut.</summary>
    public bool IsCut => Relation.Type == 11;
}
