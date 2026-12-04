namespace TdbIO;

/// <summary>A coordinate reference saved by the TrimBIM importer.</summary>
/// <param name="WorldOrigin">The saved world coordinate system offset in metres.</param>
/// <param name="MapOrigin">Eastings, northings and height in the saved map unit.</param>
/// <param name="XAxisAbscissa">The east component of the source X direction in map coordinates.</param>
/// <param name="XAxisOrdinate">The north component of the source X direction in map coordinates.</param>
/// <param name="Scale">The saved source-to-map conversion scale.</param>
/// <param name="CrsName">The target coordinate reference system name, when available.</param>
/// <param name="Description">The stored CRS description.</param>
/// <param name="GeodeticDatum">The stored geodetic datum.</param>
/// <param name="VerticalDatum">The stored vertical datum.</param>
/// <param name="MapProjection">The stored projection name.</param>
/// <param name="MapZone">The stored zone.</param>
/// <param name="MapUnit">The stored map unit name.</param>
/// <param name="MetresPerMapUnit">The stored map-unit scale to metres.</param>
public sealed record TrimBimCoordinateReference(ModelVector3D WorldOrigin, ModelVector3D MapOrigin,
    double XAxisAbscissa, double XAxisOrdinate, double Scale, string? CrsName, string? Description,
    string? GeodeticDatum, string? VerticalDatum, string? MapProjection, string? MapZone, string? MapUnit,
    double MetresPerMapUnit);
