using System.Text;
using TdbIO.Internal;

namespace TdbIO;

/// <summary>A saved Tekla model view property preset (.mvi).</summary>
public sealed class ModelViewPresetDocument : TdbDocument
{
    private const string LegacyPrefix = "dia_model_view_attr.";

    private ModelViewPresetDocument(AttributePresetFields fields) : base(TdbFileKind.ModelViewPreset, [])
    {
        EncodingName = fields.EncodingName;
        Settings = fields.Settings;
        ViewName = fields.ReadText("v1_name");
        FilterName = fields.ReadText("aViewFilter");
        RepresentationName = fields.ReadText("Representation");
        RepresentationEnabled = fields.ReadSwitch("ViewUpdateRepresentationEnable");
        Projection = fields.ReadSwitch("v1_perspective") switch
        {
            true => ModelViewProjection.Perspective,
            false => ModelViewProjection.Orthographic,
            null => ModelViewProjection.Unknown,
        };
        ProjectionEnabled = fields.ReadSwitch("v1_perspective_enable");
        DepthUp = fields.ReadNumber("v1_depth_up");
        DepthDown = fields.ReadNumber("v1_depth_down");
        DepthUpEnabled = fields.ReadSwitch("v1_depth_up_enable");
        DepthDownEnabled = fields.ReadSwitch("v1_depth_down_enable");
        PlanePointsEnabled = fields.ReadSwitch("v1_xyz_enable");
        var first = fields.ReadPoint("v1_x1", "v1_y1", "v1_z1");
        var second = fields.ReadPoint("v1_x2", "v1_y2", "v1_z2");
        var third = fields.ReadPoint("v1_x3", "v1_y3", "v1_z3");
        if (first is { } p1 && second is { } p2 && third is { } p3)
            PlanePoints = (p1, p2, p3);

        GridVisible = fields.ReadSwitch("GridVisibility");
        GridPlanesVisible = fields.ReadSwitch("GridPlaneVisibility");
        PourBreaksVisible = fields.ReadSwitch("PourBreakVisibility");
        ReinforcementVisible = fields.ReadSwitch("RebarVisibility");
        ReinforcementInsideComponentsVisible = fields.ReadSwitch("RebarInJointVisibility");
    }

    /// <summary>The encoding used to read the file.</summary>
    public string EncodingName { get; }

    /// <summary>The saved property tokens keyed by name, without the common prefix in prefixed files.</summary>
    public IReadOnlyDictionary<string, string> Settings { get; }

    /// <summary>The saved model view name.</summary>
    public string? ViewName { get; }
    /// <summary>The saved object filter name.</summary>
    public string? FilterName { get; }
    /// <summary>The saved object representation name.</summary>
    public string? RepresentationName { get; }
    /// <summary>The preset switch for applying the representation.</summary>
    public bool? RepresentationEnabled { get; }

    /// <summary>The saved parallel or perspective projection.</summary>
    public ModelViewProjection Projection { get; }
    /// <summary>The preset switch for applying the projection.</summary>
    public bool? ProjectionEnabled { get; }

    /// <summary>Depth above the plane, in millimetres.</summary>
    public double? DepthUp { get; }
    /// <summary>Depth below the plane, in millimetres.</summary>
    public double? DepthDown { get; }
    /// <summary>The preset switch for applying the depth above the plane.</summary>
    public bool? DepthUpEnabled { get; }
    /// <summary>The preset switch for applying the depth below the plane.</summary>
    public bool? DepthDownEnabled { get; }

    /// <summary>The three saved plane points in millimetres, in point index order, when all coordinates are provided.</summary>
    public (ModelVector3D First, ModelVector3D Second, ModelVector3D Third)? PlanePoints { get; }
    /// <summary>The preset switch for applying the plane points.</summary>
    public bool? PlanePointsEnabled { get; }

    /// <summary>The saved grid visibility switch.</summary>
    public bool? GridVisible { get; }
    /// <summary>The saved grid plane visibility switch.</summary>
    public bool? GridPlanesVisible { get; }
    /// <summary>The saved pour-break visibility switch.</summary>
    public bool? PourBreaksVisible { get; }
    /// <summary>The saved reinforcement visibility switch.</summary>
    public bool? ReinforcementVisible { get; }
    /// <summary>The saved reinforcement visibility switch inside components.</summary>
    public bool? ReinforcementInsideComponentsVisible { get; }

    internal static bool HasHeader(ReadOnlySpan<byte> data)
    {
        var head = AttributePresetFields.ContentStart(data);
        if (head.StartsWith("encoding "u8)) head = AttributePresetFields.AfterLine(head);
        return head.StartsWith("dia_model_view_attr."u8) ||
            head.StartsWith("v1_floor "u8) || head.StartsWith("v1_floor\t"u8);
    }

    internal static ModelViewPresetDocument Create(byte[] data, Encoding? encoding) =>
        new(AttributePresetFields.Read(data, encoding, LegacyPrefix, "Model view preset"));
}
