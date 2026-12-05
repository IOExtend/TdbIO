using IOScene;

namespace TdbIO.Scene;

internal static partial class ConvexPrismCuts
{
    private static SceneGeometry ApplySlotsAtBentPlateCrease(SceneGeometry mesh, IReadOnlyList<BoltSweep> sweeps,
        ModelBentPlateGeometry plate, HashSet<int> applied)
    {
        var cuts = new List<CutPlane[]>();
        var indices = new List<int>();
        for (int i = 0; i < sweeps.Count; i++)
        {
            if (ReadBentPlateSlot(sweeps[i], plate) is not { } cut) continue;
            cuts.Add(cut);
            indices.Add(i);
        }

        // Build the walls against the same stock so a cut does not retriangulate another slot's section.
        if (cuts.Count == 0 || !TrySubtract(mesh, cuts, bounded: true, out var result, repairRoundBoundary: true) ||
            result is null || ReferenceEquals(mesh, result))
            return mesh;
        applied.UnionWith(indices);
        return result;
    }

    private static CutPlane[]? ReadBentPlateSlot(BoltSweep sweep, ModelBentPlateGeometry plate)
    {
        const double tolerance = BoltHoleOutline.FaceToleranceMetres;
        var widthAxis = new Vector3d(plate.WidthAxis.X, plate.WidthAxis.Y, plate.WidthAxis.Z);
        if (sweep.Extension == default || !sweep.IsNormal || Math.Abs(Vector3d.Dot(sweep.Axis, widthAxis)) > tolerance)
            return null;

        var side = plate.NegativeSide;
        var outerCrease = ToMetres(side[1]);
        var innerCrease = ToMetres(side[4]);
        var startRing = sweep.ReadRing(sweep.Start);
        double width = plate.Width * Metres;
        foreach (var point in startRing)
        {
            double station = Vector3d.Dot(point - outerCrease, widthAxis);
            if (!(station > tolerance && station < width - tolerance))
                return null;
        }

        // The side outline runs along the outer legs, then returns along the inner legs.
        if (!CrossesInnerCrease(0, 5) && !CrossesInnerCrease(2, 3))
            return null;

        var planes = new CutPlane[startRing.Length + 2];
        for (int i = 0; i < startRing.Length; i++)
        {
            var edge = startRing[(i + 1) % startRing.Length] - startRing[i];
            planes[i] = new(startRing[i], Vector3d.Cross(edge, sweep.Axis).Normalized());
        }

        // Keep the nominal leg planes for matching and use the stored cutter depth when it extends past the leg.
        planes[^2] = new(sweep.Start, -sweep.Axis);
        planes[^1] = new(sweep.ExtendedEnd ?? sweep.End, sweep.Axis);
        return planes;

        bool CrossesInnerCrease(int outerEndIndex, int innerEndIndex)
        {
            var outerEnd = ToMetres(side[outerEndIndex]);
            var innerEnd = ToMetres(side[innerEndIndex]);
            var along = (outerCrease - outerEnd).Normalized();
            var normal = Vector3d.Cross(along, widthAxis);
            if (!(Math.Abs(Math.Abs(Vector3d.Dot(normal, sweep.Axis)) - 1) <= tolerance))
                return false;

            bool startIsOuter = OnPlane(sweep.Start, outerEnd);
            var outer = startIsOuter ? sweep.Start : sweep.End;
            var inner = startIsOuter ? sweep.End : sweep.Start;
            if (!OnPlane(outer, outerEnd) || !OnPlane(inner, innerEnd) ||
                (sweep.ExtendedEnd.HasValue && !startIsOuter))
                return false;

            double innerLength = Vector3d.Dot(innerCrease - innerEnd, along);
            double outerLength = Vector3d.Dot(outerCrease - outerEnd, along);
            double minimum = double.PositiveInfinity;
            double maximum = double.NegativeInfinity;
            foreach (var point in startRing)
            {
                double station = Vector3d.Dot(point - outerEnd, along);
                minimum = Math.Min(minimum, station);
                maximum = Math.Max(maximum, station);
            }

            return minimum > tolerance && minimum < innerLength - tolerance &&
                maximum > innerLength + tolerance && (maximum < outerLength - tolerance || sweep.RequiresBentPlateCutter);

            bool OnPlane(Vector3d point, Vector3d origin) =>
                Math.Abs(Vector3d.Dot(point - origin, normal)) <= tolerance;
        }
    }
}
