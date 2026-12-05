namespace TdbIO;

/// <summary>A fitting or plane cut linked to its target by a stored relationship.</summary>
public sealed class ModelPlaneOperation
{
    internal ModelPlaneOperation(RelationRow relation, ModelObject target, ModelObject operand,
        CoordsysRow coordinateSystem, CoordsysAxesRow axes, ModelVector3D normal)
    {
        Relation = relation;
        Target = target;
        Operand = operand;
        CoordinateSystem = coordinateSystem;
        Axes = axes;
        Normal = normal;
    }

    internal long? RelationCreationTimeId { get; init; }

    /// <summary>The active relationship row from table 16.</summary>
    public RelationRow Relation { get; }

    /// <summary>The object operated on, which can itself be a cutting operand.</summary>
    public ModelObject Target { get; }

    /// <summary>The fitting or plane cut object from table 1.</summary>
    public ModelObject Operand { get; }

    /// <summary>Whether the operation is a fitting (type 9). Type 12 represents a plane cut.</summary>
    public bool IsFitting => Relation.Type == 9;

    /// <summary>The stored coordinate system record from table 3.</summary>
    public CoordsysRow CoordinateSystem { get; }

    /// <summary>The two stored plane directions from table 47.</summary>
    public CoordsysAxesRow Axes { get; }

    /// <summary>The origin of the plane in model coordinates, in millimetres.</summary>
    public ModelVector3D Origin => new(CoordinateSystem.X, CoordinateSystem.Y, CoordinateSystem.Z);

    /// <summary>The unit normal computed as the first direction crossed with the second direction.</summary>
    public ModelVector3D Normal { get; }
}
