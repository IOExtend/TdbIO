using System.Buffers.Binary;
using System.Text;

namespace TdbIO.Tests;

internal static partial class Synthetic
{
    internal static byte[] TrimBimImportPayload(bool malformedName = false, bool identityNames = false)
        => Concat(Le32(24), Ascii("TRB8"), [14, 0, 12, 0, 4, 0, 0, 0, 0, 0, 0, 0, 8, 0, 0, 0],
            Le32(16), Le32(8), Le32(24), Le32(3), Le32(12), Le32(8), Le32(4), Le32(0),
            TrimBimPointers(8, Attribute(identityNames ? "Plugin Name" : "PluginName", "Probe.dll", malformedName),
                Attribute(identityNames ? "Plugin Name:2" : "PluginVersion", "2.7 样\t"),
                Attribute(identityNames ? "Plugin%20Name" : "TrimBimConverter", "2026.9"),
                Attribute(identityNames ? "Plugin Name" : "PluginName", "")));

    private static byte[] Attribute(string name, string value, bool malformed = false)
    {
        byte[] nameString = TrimBimString(name);
        return Concat([8, 0, 12, 0, 4, 0, 8, 0], Le32(8), Le32(malformed ? 16384 : 8),
            Le32(4 + nameString.Length), nameString, TrimBimString(value));
    }

    internal static byte[] TrimBimStoreyPayload()
    {
        byte[] header = Concat(Le32(20), Ascii("TRB8"), [6, 0, 8, 0, 4, 0, 0, 0, 0, 0, 0, 0],
            Le32(12), Le32(4), Le32(7), new byte[7 * sizeof(uint)], Le32(0));
        const int empty = 60;
        for (int field = 32; field < empty; field += 4) Le32(empty - field).CopyTo(header, field);

        var blocks = new List<byte[]> { header };
        int offset = header.Length;
        Append(32, Concat(Le32(6), Placement(0, 0, 10), Placement(1, 0, 0), Placement(2, 1, 11),
            Placement(3, 2, 11), Placement(4, 2, 12), Placement(5, 0, 0, rotated: true)));
        Append(36, Concat(Le32(5),
            Le32(0), Le32(2), Le32(2),
            Le32(2), Le32(3), Le32(4),
            Le32(2), Le32(4), Le32(4),
            Le32(1), Le32(4), Le32(2),
            Le32(0), Le32(5), Le32(1)));
        var guids = new byte[6 * 16];
        for (int i = 1; i <= 6; i++) guids[i * 16 - 1] = (byte)i;
        Append(40, Concat(Le32(6), guids));
        Append(56, TrimBimStrings("IFCBUILDINGSTOREY", "IFCELEMENTASSEMBLY", "IFCWALL"));
        return Concat(blocks.ToArray());

        void Append(int field, byte[] value)
        {
            Le32(offset - field).CopyTo(header, field);
            blocks.Add(value);
            offset += value.Length;
        }

        static byte[] Placement(int index, int type, double elevation, bool rotated = false)
        {
            var origin = new byte[24];
            BinaryPrimitives.WriteDoubleLittleEndian(origin.AsSpan(16), elevation);
            return Concat(Le32(0), Le32(index), Le32(type), Le32(0), origin,
                rotated ? Floats(0, 1, 0, -1, 0, 0) : Floats(1, 0, 0, 0, 1, 0));
        }
    }

    internal static byte[] TrimBimCoordinatePayload(bool quarterTurn = true, bool badCrsOffset = false)
    {
        byte[] vtable = [34, 0, 72, 0, 24, 0, 0, 0, 32, 0, 0, 0, 40, 0, 0, 0, 4, 0,
            0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 8, 0, 16, 0, 48, 0];
        if (!quarterTurn) vtable[12] = 0;
        double[] values = [0.3048, 125.5, -2.25, -1, 17.375, -23.5, 3.625];
        var coordinates = new byte[values.Length * sizeof(double)];
        for (int i = 0; i < values.Length; i++)
            BinaryPrimitives.WriteDoubleLittleEndian(coordinates.AsSpan(i * sizeof(double)), values[i]);
        return Concat(
            Le32(24), Ascii("TRB8"), [12, 0, 12, 0, 4, 0, 0, 0, 0, 0, 8, 0, 0, 0, 0, 0],
            Le32(16), Le32(8), Le32(24), Le32(3), Le32(12), Le32(8), Le32(4), Le32(0),
            Le32(1), Le32(44), vtable, new byte[6],
            Le32(40), Le32(badCrsOffset ? 4096 : 68), Le32(76), Le32(0), coordinates,
            Le32(5), Ascii("LOCAL"), new byte[3], Le32(4), Ascii("foot"), new byte[4]);
    }

    internal static byte[] TrimBimLabelPayload(int nameIndex = 1, bool withProperties = false,
        int propertyObjectIndex = 1, int? competingUnitsOwner = null, bool identityNames = false)
    {
        byte[] header = Concat(
            Le32(20), Ascii("TRB8"), [8, 0, 12, 0, 4, 0, 8, 0, 0, 0, 0, 0],
            Le32(12), Le32(8), Le32(36), Le32(7), new byte[28], Le32(18), new byte[72], Le32(0));
        const int empty = 140;
        for (int field = 36; field <= 60; field += 4) Le32(empty - field).CopyTo(header, field);
        for (int field = 68; field < empty; field += 4) Le32(empty - field).CopyTo(header, field);

        var blocks = new List<byte[]> { header };
        int offset = header.Length;
        byte[] pose = Concat(new byte[24], Floats(1, 0, 0, 0, 1, 0));
        Append(36, Concat(Le32(2), new byte[16], pose, Le32(0), Le32(1), Le32(1), Le32(0), pose));
        Append(44, Concat(Le32(2),
            Guid.Parse("00000000-0000-0000-0000-000000000001").ToByteArray(),
            Guid.Parse("00000000-0000-0000-0000-000000000002").ToByteArray()));
        Append(60, TrimBimStrings("IFCWALL", competingUnitsOwner.HasValue ? "IFCPROJECT" : "IFCBEAM"));
        Append(68, Concat(Le32(2), Le32(1), Le32(0), Le32(0), Le32(1)));
        Append(72, Concat(Le32(2), new byte[20], new byte[8], Le32(nameIndex), Le32(1), Le32(0)));
        Append(84, TrimBimStrings("", "Узел 样板"));
        Append(88, TrimBimStrings("", "Exterior wall"));
        if (withProperties || competingUnitsOwner.HasValue)
        {
            var instances = new List<byte[]>
            {
                Set(0, [1, -17, 1, 0, 0, 171], [0, 1]),
                Set(1, [0], [propertyObjectIndex]),
            };
            var definitions = new List<byte[]>
            {
                Definition([0, 5, 1, 6, 2, 10, 3, 7, 4, 0, 5, 99]),
                Definition([0, 5]),
            };
            if (competingUnitsOwner is int owner)
            {
                definitions.Add(Definition([6, 5, 7, 7], name: 1));
                instances.Add(Set(2, [2, 1], [1]));
                instances.Add(Set(2, [2, 2], [owner]));
            }
            Append(96, TrimBimPointers(12, instances.ToArray()));
            Append(100, TrimBimStrings(identityNames ? "Room 样/01" : "Sample properties", "UnitsInContext"));
            Append(104, TrimBimStrings(identityNames ? "Zone:2" : "Label", identityNames ? "Zone" : "Count",
                identityNames ? "Zone" : "Active", identityNames ? "zone" : "Ratio",
                identityNames ? "Zone%3A2" : "Length", "Unknown",
                "LENGTHUNIT.Name", "LENGTHUNIT.ScaleFactor"));
            Append(108, TrimBimPointers(12, definitions.ToArray()));
            Append(112, Number(1234.5));
            Append(132, TrimBimStrings("", "Тест 样", "METRE"));
            Append(136, Number(-0.25, 0.001, 100));
        }
        return Concat(blocks.ToArray());

        void Append(int field, byte[] value)
        {
            Le32(offset - field).CopyTo(header, field);
            blocks.Add(value);
            offset += value.Length;
        }

        static byte[] Set(int definition, int[] values, int[] objects)
            => Concat([10, 0, 16, 0, 4, 0, 8, 0, 12, 0, 0, 0],
                Le32(12), Le32(definition), Le32(8), Le32((values.Length + 2) * sizeof(uint)),
                Le32(values.Length), Concat(values.Select(Le32).ToArray()),
                Le32(objects.Length), Concat(objects.Select(Le32).ToArray()));

        static byte[] Definition(int[] pairs, int name = 0)
            => Concat([8, 0, 12, 0, 4, 0, 8, 0, 0, 0, 0, 0],
                Le32(12), Le32(name), Le32(4), Le32(pairs.Length / 2), Concat(pairs.Select(Le32).ToArray()));

        static byte[] Number(params double[] values)
        {
            var bytes = new byte[values.Length * sizeof(double)];
            for (int index = 0; index < values.Length; index++)
                BinaryPrimitives.WriteDoubleLittleEndian(bytes.AsSpan(index * sizeof(double)), values[index]);
            return Concat(Le32(values.Length), bytes);
        }
    }

    private static byte[] TrimBimStrings(params string[] texts)
        => TrimBimPointers(0, texts.Select(TrimBimString).ToArray());

    private static byte[] TrimBimString(string text)
    {
        byte[] value = Encoding.UTF8.GetBytes(text);
        return Concat(Le32(value.Length), value, new byte[4 - value.Length % 4]);
    }

    private static byte[] TrimBimPointers(int targetOffset, params byte[][] values)
    {
        var pointers = new byte[values.Length * sizeof(uint)];
        var blocks = new List<byte[]> { Le32(values.Length), pointers };
        int writeAt = sizeof(uint) + pointers.Length;
        for (int index = 0; index < values.Length; index++)
        {
            int field = sizeof(uint) * (index + 1);
            Le32(writeAt + targetOffset - field).CopyTo(pointers, field - sizeof(uint));
            blocks.Add(values[index]);
            writeAt += values[index].Length;
        }
        return Concat(blocks.ToArray());
    }

    internal static byte[] TrimBimSurfacePayload(int textureIndex = 0)
    {
        byte[] header = Concat(
            Le32(20), Ascii("TRB8"), [10, 0, 12, 0, 4, 0, 0, 0, 8, 0, 0, 0],
            Le32(12), Le32(8), Le32(24), Le32(3), Le32(12), Le32(8), Le32(4), Le32(0),
            Le32(14), new byte[14 * sizeof(uint)], Le32(0));
        const int emptyVector = 112;
        for (int field = 56; field < emptyVector; field += 4)
            Le32(emptyVector - field).CopyTo(header, field);

        byte[] pose = Concat(new byte[24], Floats(1, 0, 0, 0, 1, 0));
        byte[] image = Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAIAAACQd1PeAAAADElEQVR4nGOoN/oPAALkAbHBlGKbAAAAAElFTkSuQmCC");
        int offset = header.Length;
        var vectors = new List<byte[]> { header };
        AppendVector(36, Concat(Le32(1), Le32(1), new byte[12], pose));
        AppendVector(56, Concat(Le32(1), pose));
        AppendVector(60, Concat(Le32(1), [255, 255, 255, 255], Le32(textureIndex), new byte[12]));
        AppendVector(68, Concat(Le32(3), Descriptor(1), Descriptor(6), Descriptor(7)));
        AppendVector(72, Concat(Le32(3), Instance(2), Instance(0), Instance(1)));
        AppendVector(76, Concat(Le32(1), Le32(12), [8, 0, 8, 0, 0, 0, 4, 0],
            Le32(8), Le32(4), Le32(image.Length), image));
        AppendVector(80, Mesh(Floats(0, 0, 0, 1, 0, 0, 0, 1, 0)));
        AppendVector(104, Mesh(Floats(0, 0, 0, 0.25f, 0.75f, 1, 0, 0, 1, 0, 0, 1, 0, 0, 1)));
        AppendVector(108, Mesh(Floats(0, 0, 0, 0, 0, -1, 1, 0, 0, 0, 0, -1, 0, 1, 0, 0, 0, -1)));
        return Concat(vectors.ToArray());

        void AppendVector(int field, byte[] value)
        {
            Le32(offset - field).CopyTo(header, field);
            vectors.Add(value);
            offset += value.Length;
        }

        static byte[] Descriptor(int kind) => Concat(Le32(kind), new byte[28]);
        static byte[] Instance(int descriptor) => Concat(new byte[8], Le32(descriptor), new byte[8]);

        static byte[] Mesh(byte[] vertices) => Concat(
            Le32(1), Le32(16), [10, 0, 16, 0, 4, 0, 0, 0, 12, 0, 0, 0],
            Le32(12), Le32(12), Le32(0), Le32(40),
            Le32(1), Le32(12), [6, 0, 8, 0, 4, 0, 0, 0],
            Le32(8), Le32(4), Le32(3), [0, 0, 1, 0, 2, 0, 0, 0],
            Le32(3), vertices);
    }

    internal static byte[] TrimBimArc(float radius, float sweep, float normalX = 0, float normalY = 0,
        float normalZ = 1, float startX = 1, float startY = 0, float startZ = 0, float centerX = 5,
        float centerY = 0, float centerZ = 0)
        => Floats(centerX, centerY, centerZ, normalX, normalY, normalZ, startX, startY, startZ, radius, sweep);

    internal static byte[] TrimBimCurvePayload(string[]? layers = null, float radius = 2, float sweep = MathF.PI / 2,
        float instanceShear = 0, float instanceScale = 1, int arcCount = 1, float? secondInstanceScale = null,
        params byte[][] extraArcs)
    {
        byte[] header = Concat(
            Le32(20), Ascii("TRB8"), [10, 0, 12, 0, 4, 0, 0, 0, 8, 0, 0, 0],
            Le32(12), Le32(8), Le32(24), Le32(3), Le32(12), Le32(8), Le32(4), Le32(0),
            Le32(15), new byte[15 * sizeof(uint)], Le32(0));
        const int emptyVector = 116;
        for (int field = 56; field < emptyVector; field += 4)
            Le32(emptyVector - field).CopyTo(header, field);

        byte[] axes = Floats(1, 0, 0, 0, 1, 0);
        byte[] origin = new byte[24];
        BinaryPrimitives.WriteDoubleLittleEndian(origin, 8);
        var vectors = new List<byte[]> { header };
        int offset = header.Length;
        byte[] placement = Concat(Le32(1), new byte[36], axes);
        AppendVector(36, secondInstanceScale.HasValue
            ? Concat(Le32(2), placement, placement)
            : Concat(Le32(1), placement));
        byte[] transform = Concat(origin, Floats(instanceScale, 0, 0, instanceShear, instanceScale, 0));
        byte[] transforms = secondInstanceScale is float second
            ? Concat(Le32(2), transform, Concat(origin, Floats(second, 0, 0, 0, second, 0)))
            : Concat(Le32(1), transform);
        AppendVector(56, transforms);
        AppendVector(60, Concat(Le32(1), [9, 50, 200, 180], new byte[16]));
        if (layers != null) AppendVector(64, TrimBimStrings(layers));
        AppendVector(68, Concat(Le32(1), Le32(5), Le32(0), new byte[24]));
        AppendVector(72, secondInstanceScale.HasValue
            ? Concat(Le32(2), new byte[20], Concat(Le32(1), Le32(1), new byte[12]))
            : Concat(Le32(1), new byte[20]));
        byte[] arc = TrimBimArc(radius, sweep);
        byte[] arcVector = arcCount == 1 && extraArcs.Length == 0 ? arc
            : Enumerable.Repeat(arc, arcCount).Concat(extraArcs).SelectMany(item => item).ToArray();
        AppendVector(112, Concat(Le32(1), Le32(12), [8, 0, 12, 0, 4, 0, 8, 0],
            Le32(8), Le32(8), Le32(56),
            Le32(2), Floats(0, 0, 0, 1, 2, 3, 4, 5, 6, 4, 5, 6),
            Le32(arcCount + extraArcs.Length), arcVector));
        return Concat(vectors.ToArray());

        void AppendVector(int field, byte[] value)
        {
            Le32(offset - field).CopyTo(header, field);
            vectors.Add(value);
            offset += value.Length;
        }
    }

    internal static byte[] TrimBimScenePayload(bool reverseRelation = false, bool extraBoundaryPoints = false,
        bool withGroups = false, bool duplicateIfcGuids = false, string[]? layers = null, int secondLayer = 0,
        bool repeatFirstOnSecondLayer = false, bool corruptFirstInstance = false)
    {
        byte[] mesh = Concat(
            Le32(20), Ascii("TRB8"), [10, 0, 12, 0, 4, 0, 0, 0, 8, 0, 0, 0],
            Le32(12), Le32(8), Le32(24), Le32(3), Le32(12), Le32(8), Le32(4), Le32(0),
            Le32(7), Le32(28), Le32(24), Le32(20), Le32(16), Le32(12), Le32(8), Le32(8),
            Le32(0), Le32(1), Le32(16),
            [10, 0, 16, 0, 4, 0, 8, 0, 12, 0, 0, 0], Le32(12), Le32(12), Le32(16), Le32(76),
            Le32(1), Le32(20), Le32(1), Le32(28),
            [6, 0, 8, 0, 4, 0, 0, 0], Le32(8), Le32(20),
            [8, 0, 8, 0, 0, 0, 4, 0], Le32(8), Le32(16),
            Le32(4), [0, 0, 1, 0, 2, 0, 3, 0], Le32(4), [4, 0, 5, 0, 6, 0, 7, 0],
            Le32(9), Floats(0, 0, 0, 10, 0, 0, 10, 8, 0, 0, 8, 0, 2, 1, 0, 2, 3, 0, 4, 3, 0, 4, 1, 0, 3, 3, 0));

        var vectors = new List<byte[]> { mesh };
        int offset = mesh.Length;
        if (extraBoundaryPoints)
        {
            AppendVector(152, Concat(Le32(5), [0, 0, 1, 0, 1, 0, 2, 0, 3, 0, 0, 0]));
            AppendVector(168, Concat(Le32(5), [4, 0, 5, 0, 8, 0, 6, 0, 7, 0, 0, 0]));
        }
        var groupPlacements = withGroups ? Concat(Placement(2, 0, 0, false), Placement(3, 0, 0, false),
            Placement(4, 0, 0, false)) : [];
        AppendVector(36, Concat(Le32(withGroups ? 5 : 2), Placement(0, 50, 0, false), Placement(1, 0, 20, true),
            groupPlacements));
        byte[] relation = Concat(Le32(0), Le32(1), Le32(2));
        if (withGroups)
        {
            AppendVector(40, Concat(Le32(6), Le32(0), Le32(1), Le32(4), Le32(2), Le32(1), Le32(5),
                Le32(3), Le32(1), Le32(6), Le32(2), Le32(3), Le32(5), Le32(2), Le32(1), Le32(5),
                Le32(4), Le32(1), Le32(2)));
        }
        else
        {
            AppendVector(40, reverseRelation
                ? Concat(Le32(2), relation, Le32(1), Le32(0), Le32(1))
                : Concat(Le32(1), relation));
        }
        int objectCount = withGroups ? 5 : 2;
        var guids = new byte[objectCount * 16];
        for (int i = 1; i <= objectCount; i++) guids[i * 16 - 1] = (byte)i;
        if (duplicateIfcGuids) guids[31] = guids[15];
        AppendVector(44, Concat(Le32(objectCount), guids));
        AppendVector(56, Concat(Le32(2), Pose(0, 0, false), Pose(3, 4, true)));
        AppendVector(60, Concat(Le32(2),
            [255, 0, 0, 255], new byte[16],
            [0, 0, 255, 64], new byte[16]));
        if (layers != null) AppendVector(64, TrimBimStrings(layers));
        AppendVector(68, Concat(Le32(1), Le32(1), Le32(0), new byte[24]));
        AppendVector(72, Concat(Le32(repeatFirstOnSecondLayer ? 4 : 2),
            Le32(corruptFirstInstance ? 2 : 0), Le32(0), Le32(0), Le32(0), Le32(0),
            Le32(1), Le32(1), Le32(0), Le32(1), Le32(secondLayer),
            repeatFirstOnSecondLayer ? Concat(Le32(0), Le32(0), Le32(0), Le32(0), Le32(secondLayer),
                Le32(0), Le32(0), Le32(0), Le32(0), Le32(secondLayer)) : []));
        return Concat(vectors.ToArray());

        void AppendVector(int field, byte[] value)
        {
            Le32(offset - field).CopyTo(mesh, field);
            vectors.Add(value);
            offset += value.Length;
        }

        static byte[] Placement(int guid, double x, double y, bool rotated)
            => Concat(Le32(0), Le32(guid), new byte[8], Pose(x, y, rotated));

        static byte[] Pose(double x, double y, bool rotated)
        {
            var origin = new byte[24];
            BinaryPrimitives.WriteDoubleLittleEndian(origin, x);
            BinaryPrimitives.WriteDoubleLittleEndian(origin.AsSpan(8), y);
            return Concat(origin, rotated ? Floats(0, 1, 0, -1, 0, 0) : Floats(1, 0, 0, 0, 1, 0));
        }

    }

    private static byte[] Floats(params float[] values)
    {
        var result = new byte[values.Length * sizeof(float)];
        for (int i = 0; i < values.Length; i++)
            BinaryPrimitives.WriteSingleLittleEndian(result.AsSpan(i * sizeof(float)), values[i]);
        return result;
    }
}
