using System.Text;
using TdbIO.Internal;

namespace TdbIO;

/// <summary>A saved radial grid property file (.rgrd).</summary>
public sealed class RadialGridPresetDocument : TdbDocument
{
    private RadialGridPresetDocument(AttributePresetFields fields) : base(TdbFileKind.RadialGridPreset, [])
    {
        if (fields.Settings.TryGetValue("Type", out string? type) && type != "0")
            throw new NotSupportedException("Only radial grid presets with Type 0 are supported.");

        EncodingName = fields.EncodingName;
        Settings = fields.Settings;
        Name = fields.ReadText("Name");
        Origin = fields.ReadPoint("x0", "y0", "z0");
        IsMagnetic = fields.ReadSwitch("Magnetic");
        MagneticEnabled = fields.ReadSwitch("MagneticEnabled");
        RadialCoordinates = fields.RequireText("xcoord");
        AngularCoordinates = fields.RequireText("ycoord");
        ElevationCoordinates = fields.RequireText("zcoord");
        RadialLabels = fields.ReadText("xtext") ?? "";
        AngularLabels = fields.ReadText("ytext") ?? "";
        ElevationLabels = fields.ReadText("ztext") ?? "";
    }

    /// <summary>The encoding used to read the file.</summary>
    public string EncodingName { get; }
    /// <summary>The saved grid name, when supplied.</summary>
    public string? Name { get; }
    /// <summary>The complete saved origin in millimetres, when supplied.</summary>
    public ModelVector3D? Origin { get; }
    /// <summary>The saved magnetism value, when supplied.</summary>
    public bool? IsMagnetic { get; }
    /// <summary>The saved switch for applying the magnetism setting, when supplied.</summary>
    public bool? MagneticEnabled { get; }
    /// <summary>The radius expression with relative increments.</summary>
    public string RadialCoordinates { get; }
    /// <summary>The angle expression with relative increments.</summary>
    public string AngularCoordinates { get; }
    /// <summary>The absolute elevation expression relative to the grid origin.</summary>
    public string ElevationCoordinates { get; }
    /// <summary>The saved labels for the radii.</summary>
    public string RadialLabels { get; }
    /// <summary>The saved labels for the angles.</summary>
    public string AngularLabels { get; }
    /// <summary>The saved labels for the elevations.</summary>
    public string ElevationLabels { get; }
    /// <summary>All saved field values, including style and enable switches.</summary>
    public IReadOnlyDictionary<string, string> Settings { get; }

    /// <summary>Expands the saved radii in millimetres with their labels.</summary>
    public IEnumerable<GridAxisPosition> GetRadii() =>
        GridDefinitionRow.ExpandAxis(RadialCoordinates, RadialLabels, absolute: false);

    /// <summary>Expands the saved angles in degrees with their labels.</summary>
    public IEnumerable<(double Degrees, string? Label)> GetAngles() =>
        GridDefinitionRow.ExpandAxis(AngularCoordinates, AngularLabels, absolute: false)
            .Select(position => (position.Coordinate, position.Label));

    /// <summary>Expands the saved elevations in millimetres relative to the origin with their labels.</summary>
    public IEnumerable<GridAxisPosition> GetElevations() =>
        GridDefinitionRow.ExpandAxis(ElevationCoordinates, ElevationLabels, absolute: true);

    internal static RadialGridPresetDocument Create(byte[] data, Encoding? encoding) =>
        new(AttributePresetFields.Read(data, encoding, "dia_grid_dialog.", "Grid preset"));
}
