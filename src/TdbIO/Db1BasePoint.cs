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
}
