using IOScene;

namespace TdbIO.Scene;

internal static partial class ConvexPrismCuts
{
    internal static SceneGeometry ApplyBoltHoles(SceneGeometry mesh,
        IEnumerable<(int BoltId, ModelBoltRoundHoleRim Rim)> rims, ModelISectionMemberGeometry? section,
        IEnumerable<ModelBoltSlotRim>? slots = null, ModelBentPlateGeometry? bentPlate = null)
    {
        var original = mesh;
        var filletCutters = new List<CutPlane[]>();
        var webFilletCutters = new List<CutPlane[]>();
        var widthSlotCutters = new List<CutPlane[]>();
        var planarRims = new List<ModelBoltRoundHoleRim>();
        var unresolved = new List<(Vector3d[] Entry, Vector3d[] Exit, Vector3d Axis)>();
        foreach (var group in rims.GroupBy(entry => (entry.BoltId, entry.Rim.Passage.PatternPointIndex)))
        {
            var groupRims = group.Select(entry => entry.Rim).ToArray();
            if (section is { } member && ReadFlangeFilletCutter(member, groupRims) is { } cutter)
                filletCutters.Add(cutter);
            else
                planarRims.AddRange(groupRims);
        }

        var sweeps = new List<BoltSweep>();
        foreach (var rim in planarRims)
        {
            var start = ToMetres(rim.Passage.First);
            var end = ToMetres(rim.Passage.Second);
            var axis = (end - start).Normalized();
            var x = ToMetres(rim.RadiusX);
            var y = ToMetres(rim.RadiusY);
            double alignment = Vector3d.Dot(Vector3d.Cross(x, y), axis);
            if (!double.IsFinite(alignment) || alignment == 0) continue;
            if (alignment < 0) y = -y;
            AddSweep(new(start, end, axis, x, y, AtBentPlateCrease: rim.Passage.Source == ModelBoltPassageSource.BentPlateCrease),
                rim.Passage.Source);
        }
        if (slots is not null)
        {
            foreach (var slot in slots)
            {
                var start = ToMetres(slot.Passage.First);
                var end = ToMetres(slot.Passage.Second);
                var axis = (end - start).Normalized();
                var along = ToMetres(slot.RadiusAlong);
                var across = ToMetres(slot.RadiusAcross);
                double orientation = Vector3d.Dot(Vector3d.Cross(along, across), axis);
                if (!double.IsFinite(orientation) || orientation == 0) continue;
                if (orientation < 0) across = -across;
                Vector3d? extendedEnd = slot.ExtendedCutEnd is { } point ? ToMetres(point) : null;
                AddSweep(new(start, end, axis, along, across, ToMetres(slot.HalfExtension), extendedEnd,
                    slot.Passage.Source == ModelBoltPassageSource.BentPlateCrease), slot.Passage.Source);
            }
        }

        if (widthSlotCutters.Count > 0)
        {
            // At a tangent fillet, the two sloping slot chords can separate near-plane points
            // by up to one clipping tolerance on each side, projected along the tangent.
            int tangentWeld = (int)Math.Ceiling(2 * PlaneTolerance * AssemblyGridUnitsPerMetre /
                Math.Tan(Math.PI / BoltHoleOutline.Segments));
            var crosswise = widthSlotCutters.Select(planes => OpposingSlotPlanes(planes, alternateQuadrants: true)).ToArray();
            if (!TrySubtract(mesh, crosswise, bounded: true, out var cut, repairRoundBoundary: true))
            {
                // Reordering the same planes can keep a tangent sliver from being split by both chords.
                var consecutive = widthSlotCutters.Select(planes => OpposingSlotPlanes(planes, alternateQuadrants: false)).ToArray();
                if (!TrySubtract(mesh, consecutive, bounded: true, out cut, repairRoundBoundary: true,
                        weldTolerance: tangentWeld))
                    cut = Apply(mesh, crosswise, bounded: true, repairRoundBoundary: true);
            }
            mesh = cut ?? mesh;
        }
        if (webFilletCutters.Count > 0)
            mesh = Apply(mesh, webFilletCutters, bounded: true, repairRoundBoundary: true) ?? mesh;

        var joined = new HashSet<int>();
        if (bentPlate is not null)
            mesh = ApplyBoresAtBentPlateCrease(mesh, sweeps, bentPlate, joined);
        for (int i = 0; i < sweeps.Count; i++)
        {
            var sweep = sweeps[i];
            if (joined.Contains(i) || sweep.RequiresBentPlateCutter) continue;
            if (TryJoinBores(mesh, sweeps, i, joined) is { } union)
            {
                mesh = union;
                continue;
            }
            var entryRing = sweep.ReadRing(sweep.Start);
            var exitRing = sweep.ReadRing(sweep.End);
            if (SubtractRoundSweep(mesh, [entryRing, exitRing], -sweep.Axis, sweep.Axis, requireThrough: true) is { } cut)
                mesh = cut;
            else
                unresolved.Add((entryRing, exitRing, sweep.Axis));
        }

        if (filletCutters.Count > 0)
            mesh = Apply(mesh, filletCutters, bounded: true, repairRoundBoundary: true) ?? mesh;

        // Preserve the original successful cuts before retrying with a smaller face patch.
        var shortenedRetries = new List<(Vector3d[] Entry, Vector3d[] Exit, Vector3d Axis)>();
        foreach (var (entry, exit, axis) in unresolved)
        {
            var cut = SubtractRoundSweep(mesh, [entry, exit], -axis, axis, requireThrough: true, limitToFootprint: true) ??
                SubtractRoundSweep(mesh, [entry, exit], -axis, axis, requireThrough: true, limitToFootprint: true,
                    useReferencePlane: true);
            if (cut is not null)
                mesh = cut;
            else
                shortenedRetries.Add((entry, exit, axis));
        }

        foreach (var (entry, exit, axis) in shortenedRetries)
            if (SubtractRoundSweep(mesh, [entry, exit], -axis, axis, requireThrough: true,
                    limitToFootprint: true, useReferencePlane: true, allowShortenedPassage: true) is { } cut)
                mesh = cut;

        if (ReferenceEquals(mesh, original)) return mesh;
        // Face patches emit separate triangle vertices. Share vertices when their normals also match.
        var used = new Dictionary<(Vector3d Position, Vector3d Normal), int>();
        var positions = new List<Vector3d>();
        var normals = new List<Vector3d>();
        var indices = new int[mesh.Indices.Count];
        for (int i = 0; i < indices.Length; i++)
        {
            int oldIndex = mesh.Indices[i];
            var key = (Position: mesh.Vertices[oldIndex], Normal: mesh.Normals![oldIndex]);
            if (!used.TryGetValue(key, out int newIndex))
            {
                newIndex = positions.Count;
                used.Add(key, newIndex);
                positions.Add(key.Position);
                normals.Add(key.Normal);
            }
            indices[i] = newIndex;
        }
        mesh.Vertices = positions;
        mesh.Normals = normals;
        mesh.Indices = indices;
        return mesh;

        void AddSweep(BoltSweep sweep, ModelBoltPassageSource source)
        {
            if (source is not (ModelBoltPassageSource.ISectionWebFillet or ModelBoltPassageSource.ISectionFlangeWidth))
            {
                sweeps.Add(sweep);
                return;
            }

            if (section is not { } member) return;
            var widthAxis = new Vector3d(member.WidthAxis.X, member.WidthAxis.Y, member.WidthAxis.Z);
            if (Vector3d.Dot(sweep.Axis, widthAxis) < 0) widthAxis = -widthAxis;
            if (source == ModelBoltPassageSource.ISectionFlangeWidth)
                widthSlotCutters.Add(CreateBoltCutter(sweep, sweep.ReadRing(sweep.Start), capNormal: null));
            else
                webFilletCutters.Add(CreateBoltCutter(sweep, sweep.ReadRing(sweep.Start), widthAxis));
        }
    }

    private static CutPlane[] CreateBoltCutter(BoltSweep sweep, Vector3d[] entryRing, Vector3d? capNormal)
    {
        var planes = new CutPlane[entryRing.Length + (capNormal.HasValue ? 2 : 0)];
        for (int i = 0; i < entryRing.Length; i++)
        {
            var edge = entryRing[(i + 1) % entryRing.Length] - entryRing[i];
            planes[i] = new(entryRing[i], Vector3d.Cross(edge, sweep.Axis).Normalized());
        }

        if (capNormal is { } normal)
        {
            planes[^2] = new(sweep.Start, -normal);
            planes[^1] = new(sweep.ExtendedEnd ?? sweep.End, normal);
        }
        return planes;
    }

    private static CutPlane[] OpposingSlotPlanes(CutPlane[] planes, bool alternateQuadrants)
    {
        // Clip opposing pairs before working around the slot outline.
        int half = planes.Length / 2;
        var sides = Enumerable.Range(0, half);
        if (alternateQuadrants)
            sides = sides.OrderBy(i => i % (half / 2));
        return sides.SelectMany(i => new[] { planes[i], planes[i + half] }).ToArray();
    }

    private static CutPlane[]? ReadFlangeFilletCutter(ModelISectionMemberGeometry member,
        ModelBoltRoundHoleRim[] rims)
    {
        if (rims is not [var first, var second] || !(member.Section.RootRadius > 0)) return null;

        const double tolerance = BoltHoleOutline.FaceToleranceMetres;
        var heightAxis = new Vector3d(member.HeightAxis.X, member.HeightAxis.Y, member.HeightAxis.Z);
        var width = new Vector3d(member.WidthAxis.X, member.WidthAxis.Y, member.WidthAxis.Z);
        var origin = ToMetres(member.StartCenter);
        Vector3d[] endpoints = [ToMetres(first.Passage.First), ToMetres(first.Passage.Second),
            ToMetres(second.Passage.First), ToMetres(second.Passage.Second)];
        var center = endpoints[0];
        var x = ToMetres(first.RadiusX);
        var y = ToMetres(first.RadiusY);
        if ((x - ToMetres(second.RadiusX)).LengthSquared > tolerance * tolerance ||
            (y - ToMetres(second.RadiusY)).LengthSquared > tolerance * tolerance)
            return null;
        double height = member.Section.Height * Metres / 2;
        double innerHeight = height - member.Section.FlangeThickness * Metres;
        double halfWeb = member.Section.WebThickness * Metres / 2;
        double station = Math.Abs(Vector3d.Dot(center - origin, width));
        double radius = double.Hypot(Vector3d.Dot(x, width), Vector3d.Dot(y, width));
        double innerEdge = station - radius;
        if (!(innerEdge > halfWeb + tolerance &&
              innerEdge < halfWeb + member.Section.RootRadius * Metres - tolerance &&
              station + radius < member.Section.Width * Metres / 2 - tolerance))
            return null;

        // A single drill spans the two confirmed flange passages. Its footprint
        // reaches the root fillets while clearing the web and the flange edges.
        if (endpoints.Any(point => ((point - center) - heightAxis * Vector3d.Dot(point - center, heightAxis)).LengthSquared
                > tolerance * tolerance))
            return null;
        double[] depths = endpoints.Select(point => Vector3d.Dot(point - origin, heightAxis)).ToArray();
        if (!OnFlange(depths[0], depths[1]) || !OnFlange(depths[2], depths[3]) || depths[0] * depths[2] >= 0)
            return null;
        if (Vector3d.Dot(Vector3d.Cross(x, y), heightAxis) < 0) y = -y;

        var ring = Ring(center, x, y);
        var planes = new CutPlane[ring.Length + 2];
        for (int i = 0; i < ring.Length; i++)
            planes[i] = new(ring[i], Vector3d.Cross(ring[(i + 1) % ring.Length] - ring[i], heightAxis).Normalized());
        planes[^2] = new(origin - heightAxis * (height + tolerance), -heightAxis);
        planes[^1] = new(origin + heightAxis * (height + tolerance), heightAxis);
        return planes;

        bool OnFlange(double a, double b) => a * b > 0 &&
            Math.Abs(Math.Min(Math.Abs(a), Math.Abs(b)) - innerHeight) <= tolerance &&
            Math.Abs(Math.Max(Math.Abs(a), Math.Abs(b)) - height) <= tolerance;
    }

    private static Vector3d[] Ring(Vector3d center, Vector3d x, Vector3d y)
    {
        var points = new Vector3d[BoltHoleOutline.Segments];
        for (int i = 0; i < points.Length; i++)
            points[i] = BoltHoleOutline.At(center, x, y, i);
        return points;
    }

    private static Vector3d[] SlotRing(Vector3d center, Vector3d along, Vector3d across, Vector3d extension)
    {
        const int steps = BoltHoleOutline.Segments / 2;
        var points = new Vector3d[2 * (steps + 1)];
        for (int i = 0; i <= steps; i++)
        {
            var (sin, cos) = Math.SinCos(-Math.PI / 2 + i * Math.PI / steps);
            var point = extension + cos * along + sin * across;
            points[i] = center + point;
            points[i + steps + 1] = center - point;
        }
        return points;
    }
}
