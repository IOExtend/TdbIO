namespace TdbIO;

/// <summary>The default Tekla Structures colors for saved model object classes.</summary>
public static class TeklaClassPalette
{
    private static readonly ObjectRepresentationRgb[] Colors =
    [
        new(0, 0, 0),
        new(157, 157, 169),
        new(231, 83, 92),
        new(91, 151, 35),
        new(30, 67, 131),
        new(32, 202, 157),
        new(255, 229, 0),
        new(146, 56, 177),
        new(181, 103, 51),
        new(192, 41, 141),
        new(174, 199, 102),
        new(12, 138, 207),
        new(175, 129, 192),
        new(244, 177, 0),
        new(61, 0, 163),
    ];

    /// <summary>Returns the default RGB color for the saved class, or null for a negative class.</summary>
    /// <param name="classNumber">The number saved on the part or reinforcement object.</param>
    /// <remarks>Classes above 14 repeat the colors of classes 1 through 14.</remarks>
    public static ObjectRepresentationRgb? GetColor(int classNumber)
    {
        if (classNumber < 0) return null;
        int last = Colors.Length - 1;
        return Colors[classNumber > last ? (classNumber - 1) % last + 1 : classNumber];
    }
}
