namespace TdbIO;

/// <summary>One parsed contour or hole line of a DSTV NC file.</summary>
public sealed class Nc1Line
{
    internal Nc1Line(char? label, IReadOnlyList<Nc1Token> values)
    {
        Label = label;
        Values = values;
    }

    /// <summary>The stored face code. A later contour line may omit it and use the first line's face.</summary>
    public char? Label { get; }

    /// <summary>The numbers of the line in order. A contour entry holds three numbers and up to two preparation pairs.
    /// A hole row holds XY and diameter, followed by any stored depth and dimension group.</summary>
    public IReadOnlyList<Nc1Token> Values { get; }
}
