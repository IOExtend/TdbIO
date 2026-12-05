namespace TdbIO;

/// <summary>A saved base point in a model database.</summary>
/// <param name="Row">The original table 130 row, with its marker and transaction bounds.</param>
/// <param name="Id">The base point record identifier.</param>
/// <param name="Guid">The saved GUID of the base point.</param>
/// <param name="InitialGuid">The original identifier text carried by the base point.</param>
/// <param name="Name">The base point name.</param>
/// <param name="Description">The saved description.</param>
/// <param name="CoordinateSystem">The coordinate system name or label.</param>
/// <param name="NorthSouth">The saved north-south coordinate.</param>
/// <param name="EastWest">The saved east-west coordinate.</param>
/// <param name="Elevation">The saved elevation.</param>
/// <param name="Latitude">The saved latitude.</param>
/// <param name="Longitude">The saved longitude.</param>
/// <param name="ModelLocation">The location of the base point in the model coordinate system.</param>
/// <param name="AngleToNorthRadians">The saved angle to north in radians.</param>
public sealed record Db1BasePoint(TableRow Row, int Id, Guid Guid, string InitialGuid, string Name, string Description,
    string CoordinateSystem, double NorthSouth, double EastWest, double Elevation, double Latitude, double Longitude,
    ModelVector3D ModelLocation, double AngleToNorthRadians)
{
    /// <summary>True if the saved project base point GUID resolves uniquely to this point.</summary>
    public bool IsProjectBasePoint { get; internal init; }

    /// <summary>Converts a point in global model millimetres to easting, northing and elevation in millimetres.</summary>
    /// <param name="modelPoint">The point in the model's global XYZ system.</param>
    /// <returns>The base point coordinates in easting, northing, elevation order.</returns>
    public ModelVector3D ToBasePointCoordinates(ModelVector3D modelPoint)
    {
        var (sin, cos) = Math.SinCos(AngleToNorthRadians);
        double x = modelPoint.X - ModelLocation.X;
        double y = modelPoint.Y - ModelLocation.Y;
        return new(EastWest + (x * cos + y * sin), NorthSouth + (y * cos - x * sin),
            Elevation + (modelPoint.Z - ModelLocation.Z));
    }

    /// <summary>Converts easting, northing and elevation in millimetres to a point in global model millimetres.</summary>
    /// <param name="basePointCoordinates">The base point coordinates in easting, northing, elevation order.</param>
    /// <returns>The point in the model's global XYZ system.</returns>
    public ModelVector3D ToModelCoordinates(ModelVector3D basePointCoordinates)
    {
        var (sin, cos) = Math.SinCos(AngleToNorthRadians);
        double east = basePointCoordinates.X - EastWest;
        double north = basePointCoordinates.Y - NorthSouth;
        return new(ModelLocation.X + (east * cos - north * sin), ModelLocation.Y + (east * sin + north * cos),
            ModelLocation.Z + (basePointCoordinates.Z - Elevation));
    }
}
