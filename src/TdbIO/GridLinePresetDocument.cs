using System.Text;
using TdbIO.Internal;

namespace TdbIO;

/// <summary>A saved property file for an individual model grid line (.grdp).</summary>
public sealed class GridLinePresetDocument : TdbDocument
{
    private GridLinePresetDocument(AttributePresetFields fields) : base(TdbFileKind.GridLinePreset, [])
    {
        EncodingName = fields.EncodingName;
        Settings = fields.Settings;
        Label = fields.ReadText("Label");
        DepthInViewPlane = fields.ReadNumber("DepthInViewPlane");
        LeftBelow = fields.ReadPair("LineExtLeftBelow");
        RightAbove = fields.ReadPair("LineExtRightAbove");
        IsMagnetic = fields.ReadSwitch("MagneticGridPlane");
        MagneticEnabled = fields.ReadSwitch("MagneticGridPlaneEnable");
        DrawingVisibility = fields.ReadSwitch("DrwVisibility");
        DrawingVisibilityEnabled = fields.ReadSwitch("DrwVisibilityEnabled");
    }

    /// <summary>The encoding used to read the file.</summary>
    public string EncodingName { get; }
    /// <summary>The saved label, when supplied.</summary>
    public string? Label { get; }
    /// <summary>The saved depth perpendicular to the view plane, when supplied.</summary>
    public double? DepthInViewPlane { get; }
    /// <summary>The two saved extension values in the left/below field, in file order.</summary>
    public (double First, double Second)? LeftBelow { get; }
    /// <summary>The two saved extension values in the right/above field, in file order.</summary>
    public (double First, double Second)? RightAbove { get; }
    /// <summary>The saved magnetism setting, when supplied.</summary>
    public bool? IsMagnetic { get; }
    /// <summary>The saved switch for applying the magnetism setting, when supplied.</summary>
    public bool? MagneticEnabled { get; }
    /// <summary>The saved drawing visibility setting, when supplied.</summary>
    public bool? DrawingVisibility { get; }
    /// <summary>The saved switch for applying the drawing visibility setting, when supplied.</summary>
    public bool? DrawingVisibilityEnabled { get; }
    /// <summary>All saved field values, keyed by name without the legacy prefix.</summary>
    public IReadOnlyDictionary<string, string> Settings { get; }

    internal static bool HasHeader(ReadOnlySpan<byte> data) =>
        AttributePresetFields.ContentStart(data).StartsWith("dia_grid_plane_dialog."u8);

    internal static GridLinePresetDocument Create(byte[] data, Encoding? encoding) =>
        new(AttributePresetFields.Read(data, encoding, "dia_grid_plane_dialog.", "Grid preset"));
}
