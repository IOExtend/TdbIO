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
                if (consumed.Contains(i) || group.Contains(i)) continue;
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
            var entry = Ring(reverse ? bore.End : bore.Start, bore.X, bore.Y);
            var exit = Ring(reverse ? bore.Start : bore.End, bore.X, bore.Y);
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

    private readonly record struct BoltSweep(Vector3d Start, Vector3d End, Vector3d Axis, Vector3d X, Vector3d Y)
    {
        private const double Tolerance = BoltHoleOutline.FaceToleranceMetres;

        internal bool IsNormal => Math.Abs(Vector3d.Dot(X, Axis)) <= Tolerance &&
            Math.Abs(Vector3d.Dot(Y, Axis)) <= Tolerance;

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
            if (offset.LengthSquared <= Tolerance * Tolerance && Math.Abs(radius - otherRadius) <= Tolerance)
                return false;
            double reach = radius + otherRadius - Tolerance;
            return offset.LengthSquared < reach * reach;
        }
    }
}
