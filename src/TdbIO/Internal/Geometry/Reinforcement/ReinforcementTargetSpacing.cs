namespace TdbIO.Internal;

internal static class ReinforcementTargetSpacing
{
    internal static int? GetBarCount(double span, double target)
    {
        if (!(span > 0 && double.IsFinite(span) && target > 0 && double.IsFinite(target)))
            return null;

        // An extra interval is needed once the remainder reaches a tenth of the target.
        double ratio = span / target;
        double whole = Math.Floor(ratio);
        double count = whole + (ratio >= whole + 0.1 ? 2 : 1);
        return count <= int.MaxValue ? (int)count : null;
    }
}
