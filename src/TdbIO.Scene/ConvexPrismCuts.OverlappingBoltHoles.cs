using Clipper2Lib;
using IOScene;

namespace TdbIO.Scene;

internal static partial class ConvexPrismCuts
{
    private static SceneGeometry? TryJoinBores(SceneGeometry mesh, IReadOnlyList<BoltSweep> sweeps,
        int index, HashSet<int> consumed)
    {
        var first = sweeps[index];
        if (!first.IsNormal) return null;

        var group = new List<int> { index };
        for (int member = 0; member < group.Count; member++)
        {
            var bore = sweeps[group[member]];
            for (int i = index + 1; i < sweeps.Count; i++)
            {
                if (consumed.Contains(i) || group.Contains(i) || sweeps[i].RequiresBentPlateCutter) continue;
                if (first.SharesFaces(sweeps[i]) && bore.Overlaps(sweeps[i])) group.Add(i);
            }
        }
        if (group.Count == 1) return null;

        // Work in a common face plane so the same union boundary can be used at both ends.
        const double unitsPerMetre = 100_000_000;
        const double maxCoordinate = 1e13;
        var u = first.X.Normalized();
        var v = Vector3d.Cross(first.Axis, u);
        var paths = new Paths64();
        var components = new List<Vector3d[][]>(group.Count);
        foreach (int i in group)
        {
            var bore = sweeps[i];
            bool reverse = Vector3d.Dot(bore.Axis, first.Axis) < 0;
            var entry = bore.ReadRing(reverse ? bore.End : bore.Start);
            var exit = bore.ReadRing(reverse ? bore.Start : bore.End);
            var path = new Path64(entry.Length);
            foreach (var point in entry)
            {
                var offset = point - first.Start;
                double x = Vector3d.Dot(offset, u) * unitsPerMetre, y = Vector3d.Dot(offset, v) * unitsPerMetre;
                if (!(Math.Abs(x) <= maxCoordinate && Math.Abs(y) <= maxCoordinate)) return null;
                path.Add(new((long)Math.Round(x), (long)Math.Round(y)));
            }
            if (reverse) path.Reverse();
            paths.Add(path);
            components.Add([entry, exit]);
        }
        var clipper = new Clipper64 { PreserveCollinear = false };
        clipper.AddSubject(paths);
        var result = new Paths64();
        if (!clipper.Execute(ClipType.Union, FillRule.NonZero, result) ||
            result is not [var outline] || outline.Count < 3 || PolygonCapTriangulation.TwiceArea(outline) <= 0)
            return null;

        var start = outline.Select(p => first.Start + u * (p.X / unitsPerMetre) + v * (p.Y / unitsPerMetre)).ToArray();
        var end = start.Select(point => point + (first.End - first.Start)).ToArray();
        var cut = SubtractRoundSweep(mesh, [start, end], -first.Axis, first.Axis,
            requireThrough: true, limitToFootprint: true, roundComponents: components);
        if (cut is not null) consumed.UnionWith(group);
        return cut;
    }

    private readonly record struct BoltSweep(Vector3d Start, Vector3d End, Vector3d Axis, Vector3d X, Vector3d Y,
        Vector3d Extension = default, Vector3d? ExtendedEnd = null, bool AtBentPlateCrease = false)
    {
        private const double Tolerance = BoltHoleOutline.FaceToleranceMetres;

        internal bool RequiresBentPlateCutter => AtBentPlateCrease || ExtendedEnd.HasValue;

        internal bool IsNormal => Math.Abs(Vector3d.Dot(X, Axis)) <= Tolerance &&
            Math.Abs(Vector3d.Dot(Y, Axis)) <= Tolerance;

        internal Vector3d[] ReadRing(Vector3d center) =>
            Extension == default ? Ring(center, X, Y) : SlotRing(center, X, Y, Extension);

        internal bool SharesFaces(BoltSweep other)
        {
            if (!other.IsNormal || Math.Abs(Vector3d.Dot(Axis, other.Axis)) < 1 - 1e-10) return false;
            double start = Vector3d.Dot(other.Start - Start, Axis), end = Vector3d.Dot(other.End - Start, Axis);
            return Math.Abs(Math.Min(start, end)) <= Tolerance &&
                Math.Abs(Math.Max(start, end) - Vector3d.Dot(End - Start, Axis)) <= Tolerance;
        }

        internal bool Overlaps(BoltSweep other)
        {
            var offset = ((other.Start - Start) + (other.End - End)) * 0.5;
            double radius = Math.Sqrt(X.LengthSquared), otherRadius = Math.Sqrt(other.X.LengthSquared);
            double reach = radius + otherRadius + Extension.Length + other.Extension.Length - Tolerance;
            if (offset.LengthSquared >= reach * reach) return false;
            if (Extension == default && other.Extension == default)
                return offset.LengthSquared > Tolerance * Tolerance || Math.Abs(radius - otherRadius) > Tolerance;

            var first = ReadRing(default);
            var second = other.ReadRing(offset);
            return !Separates(first, second, Axis) && !Separates(second, first, Axis);
        }

        private static bool Separates(Vector3d[] first, Vector3d[] second, Vector3d axis)
        {
            for (int i = 0; i < first.Length; i++)
            {
                var normal = Vector3d.Cross(first[(i + 1) % first.Length] - first[i], axis).Normalized();
                double min = double.PositiveInfinity, max = double.NegativeInfinity;
                foreach (var point in first)
                {
                    double coordinate = Vector3d.Dot(point, normal);
                    min = Math.Min(min, coordinate);
                    max = Math.Max(max, coordinate);
                }
                if (second.All(point => Vector3d.Dot(point, normal) >= max - Tolerance) ||
                    second.All(point => Vector3d.Dot(point, normal) <= min + Tolerance))
                    return true;
            }
            return false;
        }
    }
}
