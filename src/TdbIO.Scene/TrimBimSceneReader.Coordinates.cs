using System.Globalization;
using IOScene;

namespace TdbIO.Scene;

public static partial class TrimBimSceneReader
{
    internal static void AddCoordinateReferences(SceneDocument scene, IEnumerable<TrimBimCoordinateReference> references)
    {
        const string key = "trimbim:coordinate-reference";
        foreach (var reference in references)
        {
            var properties = new ScenePropertySet { Id = scene.PropertySets.Count + 1, Name = "Coordinate reference", Key = key };
            AddNumber("World origin X", "world-x", reference.WorldOrigin.X, SceneUnits.Metre);
            AddNumber("World origin Y", "world-y", reference.WorldOrigin.Y, SceneUnits.Metre);
            AddNumber("World origin Z", "world-z", reference.WorldOrigin.Z, SceneUnits.Metre);
            if (reference.CrsName != null)
            {
                AddText("CRS", "crs", reference.CrsName);
                AddText("Description", "description", reference.Description);
                AddText("Geodetic datum", "geodetic-datum", reference.GeodeticDatum);
                AddText("Vertical datum", "vertical-datum", reference.VerticalDatum);
                AddText("Map projection", "projection", reference.MapProjection);
                AddText("Map zone", "zone", reference.MapZone);
                AddText("Map unit", "map-unit", reference.MapUnit);
                AddMapCoordinate("Eastings", "eastings", reference.MapOrigin.X);
                AddMapCoordinate("Northings", "northings", reference.MapOrigin.Y);
                AddMapCoordinate("Orthogonal height", "height", reference.MapOrigin.Z);
                double abscissa = reference.XAxisAbscissa == 0 && reference.XAxisOrdinate == 0
                    ? 1 : reference.XAxisAbscissa;
                AddNumber("X axis abscissa", "x-axis-abscissa", abscissa);
                AddNumber("X axis ordinate", "x-axis-ordinate", reference.XAxisOrdinate);
                AddNumber("Map scale", "map-scale", reference.Scale);
            }

            scene.PropertySets.Add(properties);
            scene.Elements[0].PropertySetIds.Add(properties.Id);

            void AddMapCoordinate(string name, string suffix, double number)
            {
                double metres = number * reference.MetresPerMapUnit;
                if (reference.MapUnit == null || reference.MetresPerMapUnit <= 0 || !double.IsFinite(metres))
                {
                    AddText(name, suffix, number.ToString("G", CultureInfo.InvariantCulture));
                    return;
                }
                string text = string.Create(CultureInfo.InvariantCulture, $"{number:G} {reference.MapUnit}");
                Add(name, suffix, SceneValue.FromNumber(metres, SceneUnits.Metre, text));
            }

            void AddNumber(string name, string suffix, double number, string? unit = null)
            {
                string text = unit == null ? number.ToString("G", CultureInfo.InvariantCulture)
                    : string.Create(CultureInfo.InvariantCulture, $"{number:G} {unit}");
                Add(name, suffix, SceneValue.FromNumber(number, unit, text));
            }

            void AddText(string name, string suffix, string? text)
            {
                if (text != null) Add(name, suffix, SceneValue.FromText(text));
            }

            void Add(string name, string suffix, SceneValue value) =>
                properties.Properties.Add(new SceneProperty { Name = name, Key = $"{key}:{suffix}", Value = value });
        }
    }
}
