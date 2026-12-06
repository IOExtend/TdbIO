using TdbIO.Internal;

namespace TdbIO;

public sealed partial class TrimBimDocument
{
    /// <summary>Reads property-unit declarations from an unambiguous IFC project context.
    /// A measurement kind with no usable declaration is omitted.</summary>
    /// <exception cref="InvalidDataException">A metadata vector, index or value is invalid.</exception>
    public IEnumerable<TrimBimPropertyUnit> ReadPropertyUnits()
    {
        var projects = ReadObjectLabels().Where(label => label.TypeName == "IFCPROJECT").Take(2).ToArray();
        if (projects.Length != 1) return [];
        int projectIndex = projects[0].ObjectIndex;
        var contexts = ReadPropertySets("UnitsInContext")
            .Where(set => set.ObjectIndices is [int index] && index == projectIndex).Take(2).ToArray();
        if (contexts.Length != 1) return [];

        return TrimBimPropertyUnitReader.Read(contexts[0].Properties);
    }
}
