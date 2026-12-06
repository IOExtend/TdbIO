namespace TdbIO;

/// <summary>A saved reference to an external model.</summary>
/// <param name="Row">The original table 55 row, including its marker and transaction bounds.</param>
/// <param name="Id">The saved reference model identifier.</param>
/// <param name="ObjectGuid">The corresponding table 1 GUID, when the reference model object resolves uniquely.</param>
/// <param name="SourcePath">The saved path to the original source file.</param>
/// <param name="Scale">The stored scale factor.</param>
/// <param name="BasePointGuid">The GUID of the saved base point, when present.</param>
/// <param name="ModelLocation">The stored location in global model millimetres, when it resolves uniquely.</param>
/// <param name="Axes">The two saved model-space directions, when they resolve uniquely.</param>
public sealed record Db1ReferenceModel(TableRow Row, int Id, Guid? ObjectGuid, string SourcePath, double Scale,
    Guid? BasePointGuid, ModelVector3D? ModelLocation, CoordsysAxesRow? Axes)
{
    /// <summary>The saved hash of the current reference model revision, when present.</summary>
    public string? CurrentRevisionHash { get; internal init; }

    /// <summary>The assigned phase number when the object and its active phase assignment resolve uniquely.</summary>
    public int? PhaseNumber { get; internal init; }

    /// <summary>Resolves the saved placement and scale in model coordinates.</summary>
    /// <param name="placement">The placement on success, or the default value otherwise.</param>
    /// <returns>True when the stored origin, directions and scale yield a finite placement.</returns>
    public bool TryGetPlacement(out Db1ReferencePlacement placement)
    {
        placement = default;
        double scale = Scale;
        if (ModelLocation is not ModelVector3D origin || Axes is not CoordsysAxesRow axes ||
            !double.IsFinite(scale) || scale <= 0 || !IsFinite(origin))
            return false;

        var cross = axes.FirstDirection.Cross(axes.SecondDirection);
        if (cross == default) return false;
        var x = ScaleAxis(axes.FirstDirection);
        var y = ScaleAxis(axes.SecondDirection);
        var z = ScaleAxis(cross);
        if (!IsFinite(x) || !IsFinite(y) || !IsFinite(z)) return false;

        placement = new Db1ReferencePlacement(origin, x, y, z);
        return true;

        ModelVector3D ScaleAxis(ModelVector3D direction) =>
            new(direction.X * scale, direction.Y * scale, direction.Z * scale);

        static bool IsFinite(ModelVector3D value) =>
            double.IsFinite(value.X) && double.IsFinite(value.Y) && double.IsFinite(value.Z);
    }
}

/// <summary>The placement of a DB1 reference model, including its saved scale.</summary>
/// <param name="Origin">The resolved origin in global model millimetres.</param>
/// <param name="AxisX">The first stored direction multiplied by the saved scale.</param>
/// <param name="AxisY">The second stored direction multiplied by the saved scale.</param>
/// <param name="AxisZ">The cross product of the stored directions multiplied by the saved scale.</param>
public readonly record struct Db1ReferencePlacement(ModelVector3D Origin, ModelVector3D AxisX,
    ModelVector3D AxisY, ModelVector3D AxisZ);
