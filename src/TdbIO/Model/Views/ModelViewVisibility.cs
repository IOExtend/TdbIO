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
    /// <summary>Checks whether the saved type switches show all requested display types for an object.</summary>
    /// <param name="objectTypes">The display types to check, such as bolts or their holes.</param>
    /// <param name="model">The model that resolves saved component ownership.</param>
    /// <param name="objectId">The native object identifier.</param>
    /// <remarks>This check does not apply a view filter, work area or object representation.</remarks>
    public bool IsVisible(ModelViewObjectTypes objectTypes, TeklaModel model, int objectId)
    {
        ArgumentNullException.ThrowIfNull(model);
        var generalTypes = objectTypes & ~ModelViewReader.ComponentMask;
        if ((ModelObjects & generalTypes) != generalTypes) return false;

        var componentTypes = objectTypes & ModelViewReader.ComponentMask;
        if ((InsideComponents & componentTypes) == componentTypes) return true;
        return ((ModelObjects | InsideComponents) & componentTypes) == componentTypes &&
            model.FindOwningComponent(objectId) is null;
    }
}
