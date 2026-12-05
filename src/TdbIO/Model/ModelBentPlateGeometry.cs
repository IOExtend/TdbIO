namespace TdbIO;

/// <summary>The stock of a sharp, single-fold bent plate.</summary>
public sealed class ModelBentPlateGeometry
{
    internal ModelBentPlateGeometry(ModelPlateGeometry crossSection, ModelPlateGeometry firstLeg, ModelPlateGeometry secondLeg)
    {
        CrossSection = crossSection;
        FirstLeg = firstLeg;
        SecondLeg = secondLeg;
    }

    /// <summary>The width along the fold, in millimetres.</summary>
    public double Width => CrossSection.Thickness;

    /// <summary>The plate thickness, in millimetres.</summary>
    public double Thickness => FirstLeg.Thickness;

    /// <summary>The unit direction from the negative side to the positive side.</summary>
    public ModelVector3D WidthAxis => CrossSection.Normal;

    /// <summary>The ordered folded outline on the negative side, in model millimetres.</summary>
    public IReadOnlyList<ModelVector3D> NegativeSide => CrossSection.NegativeFace;

    /// <summary>The ordered folded outline on the positive side, in model millimetres.</summary>
    public IReadOnlyList<ModelVector3D> PositiveSide => CrossSection.PositiveFace;

    private ModelPlateGeometry CrossSection { get; }

    internal ModelPlateGeometry FirstLeg { get; }

    internal ModelPlateGeometry SecondLeg { get; }
}
