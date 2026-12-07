using System.Text;
using TdbIO.Internal;

namespace TdbIO;

/// <summary>A saved rectangular grid property file (.grd).</summary>
public sealed class RectangularGridPresetDocument : TdbDocument
{
    private const string LegacyPrefix = "dia_grid_dialog.";

    private RectangularGridPresetDocument(AttributePresetFields fields)
        : base(TdbFileKind.RectangularGridPreset, [])
    {
        EncodingName = fields.EncodingName;
        Settings = fields.Settings;
        if (fields.Settings.TryGetValue("Type", out string? type) && type != "0")
            throw new NotSupportedException("Only rectangular grid presets (Type 0) are supported.");

        Name = fields.ReadText("Name");
        IsMagnetic = fields.ReadSwitch("Magnetic");
        MagneticEnabled = fields.ReadSwitch("MagneticEnabled");
        Origin = fields.ReadPoint("x0", "y0", "z0");

        double? leftX = fields.ReadNumber("xleft"), rightX = fields.ReadNumber("xright");
        double? leftY = fields.ReadNumber("yleft"), rightY = fields.ReadNumber("yright");
        double? leftZ = fields.ReadNumber("zleft"), rightZ = fields.ReadNumber("zright");
        if (leftX is double lx && rightX is double rx && leftY is double ly && rightY is double ry &&
            leftZ is double lz && rightZ is double rz)
            Extensions = new(lx, rx, ly, ry, lz, rz);

        CoordinateX = fields.RequireText("xcoord");
        CoordinateY = fields.RequireText("ycoord");
        CoordinateZ = fields.RequireText("zcoord");
        LabelX = fields.ReadText("xtext") ?? "";
        LabelY = fields.ReadText("ytext") ?? "";
        LabelZ = fields.ReadText("ztext") ?? "";
    }

    /// <summary>The encoding used to read the file.</summary>
    public string EncodingName { get; }
    /// <summary>The saved name of the grid, when supplied by the preset.</summary>
    public string? Name { get; }
    /// <summary>The preset's magnetism value, when supplied.</summary>
    public bool? IsMagnetic { get; }
    /// <summary>The saved switch for applying the magnetism setting, when supplied.</summary>
    public bool? MagneticEnabled { get; }
    /// <summary>The complete saved origin in millimetres, when supplied.</summary>
    public ModelVector3D? Origin { get; }
    /// <summary>The six saved extensions in millimetres, when all are supplied.</summary>
    public RectangularGridExtensions? Extensions { get; }
    /// <summary>The stored X coordinate expression.</summary>
    public string CoordinateX { get; }
    /// <summary>The stored Y coordinate expression.</summary>
    public string CoordinateY { get; }
    /// <summary>The stored Z coordinate expression.</summary>
    public string CoordinateZ { get; }
    /// <summary>The stored X labels.</summary>
    public string LabelX { get; }
    /// <summary>The stored Y labels.</summary>
    public string LabelY { get; }
    /// <summary>The saved Z labels.</summary>
    public string LabelZ { get; }
    /// <summary>All saved value tokens, keyed by field name without the common legacy prefix.</summary>
    public IReadOnlyDictionary<string, string> Settings { get; }

    /// <summary>Expands the saved positions and their labels on one axis in definition order.</summary>
    /// <remarks>X and Y use cumulative distances. Z uses the stored elevations from the origin.</remarks>
    public IEnumerable<GridAxisPosition> GetAxisPositions(GridAxis axis) => axis switch
    {
        GridAxis.X => GridDefinitionRow.ExpandAxis(CoordinateX, LabelX, absolute: false),
        GridAxis.Y => GridDefinitionRow.ExpandAxis(CoordinateY, LabelY, absolute: false),
        GridAxis.Z => GridDefinitionRow.ExpandAxis(CoordinateZ, LabelZ, absolute: true),
        _ => throw new ArgumentOutOfRangeException(nameof(axis)),
    };

    internal static bool HasHeader(ReadOnlySpan<byte> data)
    {
        var head = AttributePresetFields.ContentStart(data);
        return head.StartsWith("dia_grid_dialog.xcoord "u8) || head.StartsWith("dia_grid_dialog.xcoord\t"u8) ||
            HasLayoutHeader(data);
    }

    internal static bool HasLayoutHeader(ReadOnlySpan<byte> data)
    {
        var head = AttributePresetFields.ContentStart(data);
        if (!head.StartsWith("encoding "u8)) return false;
        var layout = AttributePresetFields.AfterLine(head);
        var coordinates = AttributePresetFields.AfterLine(layout);
        return layout.StartsWith("Type "u8) && (coordinates.StartsWith("xcoord "u8) || coordinates.StartsWith("xcoord\t"u8));
    }

    internal static RectangularGridPresetDocument Create(byte[] data, Encoding? encoding) =>
        new(AttributePresetFields.Read(data, encoding, LegacyPrefix, "Grid preset"));
}
