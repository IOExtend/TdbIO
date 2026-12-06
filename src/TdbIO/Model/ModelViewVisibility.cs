using TdbIO.Internal;

namespace TdbIO;

/// <summary>Object types with decoded visibility settings in a saved model view.</summary>
[Flags]
public enum ModelViewObjectTypes : ulong
{
    /// <summary>No object types are visible.</summary>
    None = 0,
    /// <summary>Points.</summary>
    Points = 1UL << 0,
    /// <summary>Parts.</summary>
    Parts = 1UL << 1,
    /// <summary>Components.</summary>
    Components = 1UL << 2,
    /// <summary>Bolts.</summary>
    Bolts = 1UL << 3,
    /// <summary>Cuts.</summary>
    Cuts = 1UL << 4,
    /// <summary>Welds.</summary>
    Welds = 1UL << 5,
    /// <summary>Fittings.</summary>
    Fittings = 1UL << 6,
    /// <summary>Grids.</summary>
    Grids = 1UL << 14,
    /// <summary>Bolt holes.</summary>
    BoltHoles = 1UL << 17,
    /// <summary>Reference objects.</summary>
    ReferenceObjects = 1UL << 19,
    /// <summary>Construction lines.</summary>
    ConstructionLines = 1UL << 21,
    /// <summary>Construction planes.</summary>
    ConstructionPlanes = 1UL << 22,
    /// <summary>Reinforcement.</summary>
    Reinforcement = 1UL << 23,
    /// <summary>Loads.</summary>
    Loads = 1UL << 24,
    /// <summary>Surface treatments.</summary>
    SurfaceTreatments = 1UL << 30,
    /// <summary>Pour breaks.</summary>
    PourBreaks = 1UL << 31,
    /// <summary>Building objects.</summary>
    Building = 1UL << 32,
}

/// <summary>The visible object types stored for a model view.</summary>
/// <param name="ModelObjects">The general visibility settings for object types.</param>
/// <param name="InsideComponents">The visibility settings for object types with separately decoded component flags.</param>
public readonly record struct ModelViewVisibility(ModelViewObjectTypes ModelObjects, ModelViewObjectTypes InsideComponents)
{
    private const ModelViewObjectTypes ModelMask = ModelViewObjectTypes.Points | ModelViewObjectTypes.Parts |
        ModelViewObjectTypes.Components | ModelViewObjectTypes.Bolts | ModelViewObjectTypes.Cuts |
        ModelViewObjectTypes.Welds | ModelViewObjectTypes.Fittings | ModelViewObjectTypes.Grids |
        ModelViewObjectTypes.BoltHoles | ModelViewObjectTypes.ReferenceObjects | ModelViewObjectTypes.ConstructionLines |
        ModelViewObjectTypes.ConstructionPlanes | ModelViewObjectTypes.Reinforcement | ModelViewObjectTypes.Loads |
        ModelViewObjectTypes.SurfaceTreatments | ModelViewObjectTypes.PourBreaks;
    private static readonly ModelViewObjectTypes ComponentMask = DecodeComponents(uint.MaxValue);

    /// <summary>Checks whether the saved type switches show all requested display types for an object.</summary>
    /// <param name="objectTypes">The display types to check, such as bolts or their holes.</param>
    /// <param name="model">The model that resolves saved component ownership.</param>
    /// <param name="objectId">The native object identifier.</param>
    /// <remarks>This check does not apply a view filter, work area or object representation.</remarks>
    public bool IsVisible(ModelViewObjectTypes objectTypes, TeklaModel model, int objectId)
    {
        ArgumentNullException.ThrowIfNull(model);
        var generalTypes = objectTypes & ~ComponentMask;
        if ((ModelObjects & generalTypes) != generalTypes) return false;

        var componentTypes = objectTypes & ComponentMask;
        if ((InsideComponents & componentTypes) == componentTypes) return true;
        return ((ModelObjects | InsideComponents) & componentTypes) == componentTypes &&
            model.FindOwningComponent(objectId) is null;
    }

    internal static ModelViewVisibility Decode(ReadOnlySpan<byte> body)
    {
        var model = (ModelViewObjectTypes)Bytes.U32(body, 600) & ModelMask;
        if ((body[604] & 0x03) == 0x03)
            model |= ModelViewObjectTypes.Building;

        return new ModelViewVisibility(model, DecodeComponents(Bytes.U32(body, 608)));
    }

    private static ModelViewObjectTypes DecodeComponents(uint componentBits) =>
        ComponentFlag(componentBits, 1U << 7, ModelViewObjectTypes.Points) |
        ComponentFlag(componentBits, 1U << 8, ModelViewObjectTypes.Parts) |
        ComponentFlag(componentBits, 1U << 9, ModelViewObjectTypes.Components) |
        ComponentFlag(componentBits, 1U << 10, ModelViewObjectTypes.Bolts) |
        ComponentFlag(componentBits, 1U << 11, ModelViewObjectTypes.Cuts) |
        ComponentFlag(componentBits, 1U << 12, ModelViewObjectTypes.Welds) |
        ComponentFlag(componentBits, 1U << 13, ModelViewObjectTypes.Fittings) |
        ComponentFlag(componentBits, 1U << 18, ModelViewObjectTypes.BoltHoles) |
        ComponentFlag(componentBits, 1U << 25, ModelViewObjectTypes.ConstructionPlanes) |
        ComponentFlag(componentBits, 1U << 26, ModelViewObjectTypes.Reinforcement);

    private static ModelViewObjectTypes ComponentFlag(uint flags, uint mask, ModelViewObjectTypes type) =>
        (flags & mask) == 0 ? ModelViewObjectTypes.None : type;
}
