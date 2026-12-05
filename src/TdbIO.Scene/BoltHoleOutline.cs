using IOScene;

namespace TdbIO.Scene;

internal static class BoltHoleOutline
{
    internal const int Segments = 24;
    internal const double FaceToleranceMetres = 1e-8;

    internal static IEnumerable<ModelBoltRoundHoleRim> ReadPairedRims(ModelBoltHoleGeometry geometry)
    {
        if (geometry.RoundHoleRims.Count == 0 || geometry.RoundHoleExitRims.Count == 0) yield break;

        var exits = geometry.RoundHoleExitRims.ToLookup(rim => rim.Passage);
        foreach (var rim in geometry.RoundHoleRims)
        {
            foreach (var exit in exits[rim.Passage])
            {
                if (!Agree(rim.RadiusX, exit.RadiusX) || !Agree(rim.RadiusY, exit.RadiusY)) continue;
                yield return rim;
                break;
            }
        }
    }

    internal static Vector3d At(Vector3d center, Vector3d x, Vector3d y, int vertex)
    {
        var (sin, cos) = Math.SinCos(vertex * Math.Tau / Segments);
        return center + cos * x + sin * y;
    }

    internal static IEnumerable<ModelBoltSlotRim> ReadPairedSlots(ModelBoltHoleGeometry geometry)
    {
        if (geometry.SlotRims.Count == 0 || geometry.SlotExitRims.Count == 0) yield break;

        var exits = geometry.SlotExitRims.ToLookup(rim => rim.Passage);
        foreach (var rim in geometry.SlotRims)
            if (exits[rim.Passage].Any(exit => Agree(rim.RadiusAlong, exit.RadiusAlong) &&
                    Agree(rim.RadiusAcross, exit.RadiusAcross) && Agree(rim.HalfExtension, exit.HalfExtension) &&
                    rim.ExtendedCutEnd == exit.ExtendedCutEnd))

                yield return rim;
    }

    private static bool Agree(ModelVector3D a, ModelVector3D b)
    {
        const double tolerance = FaceToleranceMetres / SectionExtrusionFrame.MetresPerMillimetre;
        double x = a.X - b.X, y = a.Y - b.Y, z = a.Z - b.Z;
        return x * x + y * y + z * z <= tolerance * tolerance;
    }
}
