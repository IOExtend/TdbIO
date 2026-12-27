using System.Buffers.Binary;
using System.Text;

namespace TdbIO.Tests;

/// <summary>Builders for table sections and DBV@ files. All values are made up.</summary>
internal static partial class Synthetic
{
    public static readonly byte[] SectionSeparator = [0x66, 0xC0, 0xCE, 0xDB];
    public static readonly byte[] SectionCloser = [0x4F, 0x61, 0xBC, 0x00];

    /// <summary>The 40 bytes that stand right before the first section of a model database.</summary>
    public static byte[] FirstSectionLead()
    {
        byte[] one = Concat(Le32(0xDBCEC0C9u), Le32(0), Le32(1), Le32(0), Le32(-1));
        return Concat(one, one);
    }

    /// <summary>A <c>.db1</c> section; a key adds the key before and the closer after it.</summary>
    public static byte[] Db1Section(int? key, int rowSize, uint[] descriptors, params (byte Marker, byte[] Body, int A, int B)[] rows)
    {
        var parts = new List<byte[]>();
        if (key is int k) parts.Add(Le32(k));
        parts.Add(SectionSeparator);
        parts.Add(Le32(rowSize));
        parts.Add(Le32(descriptors.Length));
        parts.AddRange(descriptors.Select(Le32));
        foreach (var row in rows) parts.Add(Concat([row.Marker], row.Body, Le32(row.A), Le32(row.B)));
        parts.Add([0]);
        if (key is not null) parts.Add(SectionCloser);
        return Concat([.. parts]);
    }

    /// <summary>A DBV@ section.</summary>
    public static byte[] DbvSection(uint rowSize, uint[] descriptors, params (byte Type, byte[] Body, uint C, uint M)[] rows)
    {
        var parts = new List<byte[]> { SectionSeparator, Le32(rowSize), Le32((uint)descriptors.Length) };
        parts.AddRange(descriptors.Select(Le32));
        foreach (var row in rows) parts.Add(Concat([row.Type], row.Body, Le32(row.C), Le32(row.M)));
        parts.Add([0]);
        return Concat([.. parts]);
    }

    /// <summary>Bytes 0, 1, 2… of the given length, so that each row body differs.</summary>
    public static byte[] Counting(int length, byte start = 0) => Enumerable.Range(0, length).Select(i => (byte)(start + i)).ToArray();

    /// <summary>A <c>.db1</c> payload: header, an id map with no entries, a made-up pre-area, the lead and the sections.</summary>
    public static byte[] Db1TablesPayload(params byte[][] sections) =>
        Concat(Ascii("Xsteel"), [0x85], Ascii(" 1.23 01234567-89ab-cdef-0123-456789abcdef"),
            Le32(1), Le32(0xDBCEC0BCu), Le32(0), Le32(1), Le32(0x0D), Le32(1), Le32(1), Le32(5), Le32(0),
            FirstSectionLead(), Concat(sections));

    /// <summary>A gzip <c>.db1</c> with one straight part. Unless a reference frame is supplied, the part runs along
    /// model X at <paramref name="referenceY"/>, and the K10 origin is at (0, frameY, frameZ).</summary>
    public static byte[] ParametricProfilePartDb1(string prefix, string parameters, int plane = 0, int depth = 0,
        float heightShift = 0, float depthShift = 0, double frameY = 0, double frameZ = 0, double length = 1000,
        float startOffset = 0, int type = 2, int subtype = 0, double referenceY = 0,
        (ModelVector3D Start, ModelVector3D End, ModelVector3D Height)? reference = null)
    {
        var identity = new byte[72];
        Le32(15).CopyTo(identity, 0);
        Le32(type).CopyTo(identity, 28);
        Le32(subtype).CopyTo(identity, 32);
        var part = new byte[64];
        Le32(15).CopyTo(part, 0);
        Le32(33).CopyTo(part, 4);
        Le32(52).CopyTo(part, 8);
        Le32(71).CopyTo(part, 12);
        Le32(72).CopyTo(part, 16);
        Le32(61).CopyTo(part, 24);
        Le64(BitConverter.DoubleToUInt64Bits(frameY)).CopyTo(part, 40);
        Le64(BitConverter.DoubleToUInt64Bits(frameZ)).CopyTo(part, 48);
        Le64(BitConverter.DoubleToUInt64Bits(length)).CopyTo(part, 56);
        var attributes = new byte[372];
        Le32(33).CopyTo(attributes, 0);
        Le32(type).CopyTo(attributes, 4);
        Ascii(prefix).CopyTo(attributes, 116);
        Le32(51).CopyTo(attributes, 180);
        var pool = ChainRows(51, 0, Ascii(parameters))
            .Select((row, index) => ((byte)4, row[1..46], index + 1, index + 2)).ToArray();
        var position = new byte[52];
        Le32(52).CopyTo(position, 0);
        Le32(BitConverter.SingleToInt32Bits(startOffset)).CopyTo(position, 4);
        Le32(plane).CopyTo(position, 28);
        Le32(BitConverter.SingleToInt32Bits(heightShift)).CopyTo(position, 32);
        Le32(depth).CopyTo(position, 44);
        Le32(BitConverter.SingleToInt32Bits(depthShift)).CopyTo(position, 48);
        byte[] axes = Concat(Le64(BitConverter.DoubleToUInt64Bits(1)), new byte[24],
            Le64(BitConverter.DoubleToUInt64Bits(1)), new byte[8], Le32(61));
        byte[] referenceYBytes = Le64(BitConverter.DoubleToUInt64Bits(referenceY));
        byte[] start = Concat(Le32(71), Le32(0), new byte[8], referenceYBytes, new byte[8]);
        byte[] end = Concat(Le32(72), Le32(0), Le64(BitConverter.DoubleToUInt64Bits(length)),
            referenceYBytes, new byte[8]);
        if (reference is { } frame)
        {
            var delta = new ModelVector3D(frame.End.X - frame.Start.X, frame.End.Y - frame.Start.Y,
                frame.End.Z - frame.Start.Z);
            var along = delta.Unit()!.Value;
            PutVector(part, 32, frame.Start);
            BinaryPrimitives.WriteDoubleLittleEndian(part.AsSpan(56), delta.Dot(along));
            PutVector(axes, 0, along);
            PutVector(axes, 24, frame.Height);
            PutVector(start, 8, frame.Start);
            PutVector(end, 8, frame.End);
        }
        return Gzip(Db1TablesPayload(
            Db1Section(null, 4, [1]),
            Db1Section(1, 72, [1], (4, identity, 1, 2)),
            Db1Section(10, 64, [1], (4, part, 1, 2)),
            Db1Section(13, 32, [1], (4, start, 1, 2), (4, end, 2, 3)),
            Db1Section(44, 372, [1], (4, attributes, 1, 2)),
            Db1Section(47, 52, [1], (4, axes, 1, 2)),
            Db1Section(50, 45, [1], pool),
            Db1Section(119, 52, [1], (4, position, 1, 2))));

        static void PutVector(byte[] row, int offset, ModelVector3D vector)
        {
            BinaryPrimitives.WriteDoubleLittleEndian(row.AsSpan(offset), vector.X);
            BinaryPrimitives.WriteDoubleLittleEndian(row.AsSpan(offset + 8), vector.Y);
            BinaryPrimitives.WriteDoubleLittleEndian(row.AsSpan(offset + 16), vector.Z);
        }
    }

    public static byte[] RolledRectangularStockDb1(bool distant, bool reverse)
    {
        double shift = distant ? 1e16 : 0;
        var start = new ModelVector3D(shift + 1050, shift + 1000, 0);
        var end = new ModelVector3D(shift + 1100, shift + 1001000, 0);
        var along = new ModelVector3D(50, 1000000, 0).Unit()!.Value;
        // Keep the same section direction when reversing the member.
        var height = new ModelVector3D(-along.Y, along.X, 1).Unit()!.Value;
        return ParametricProfilePartDb1("", "120*12", reference: reverse ? (end, start, height) : (start, end, height));
    }

    public static byte[] StraightReinforcementDb1(bool withHook = false, double bendRadius = 12,
        double hookAngle = -90, int hookComponents = 6, bool inAssembly = false) =>
        ReinforcementDb1(withHook ? [hookAngle, 15, 28, 0, 0, 0] : null, bendRadius, hookComponents, web: null,
            inAssembly: inAssembly);

    public static byte[] BentReinforcementDb1(double web = 100, double endHookAngle = -180) =>
        ReinforcementDb1([-180, 20, 45, endHookAngle, 20, 45], 15, 6, web);

    public static byte[] StraightReinforcementGroupDb1(int mode, double[] spacing, double extraPlacement = 0,
        double? lastPlacement = null, double uniformSpan = 600, double axialShift = 0, bool omitFirst = false,
        (double First, double Last)? localZStations = null) =>
        ReinforcementDb1(null, 12, 6, null, (mode, spacing, extraPlacement, lastPlacement, null),
            uniformSpan: uniformSpan, axialShift: axialShift, omitFirst: omitFirst, localZStations: localZStations);

    public static byte[] ElbowReinforcementDb1(bool isGroup = false, double armLength = 170, bool withHook = false,
        int groupMode = 1) =>
        ReinforcementDb1(withHook ? [-90, 18, 30, 0, 0, 0] : null, 15, 6, null,
            isGroup ? (groupMode, groupMode == 2 ? [2d] : [100d, 250, 150], groupMode == 1 ? 75d : 0d, null, null) : null,
            armLength);

    public static byte[] CountedUReinforcementGroupDb1(int count, bool inline, double web = 100, double lastLegShift = 0) =>
        ReinforcementDb1(null, 15, 6, web, (2, inline ? [] : [count], 0, null, inline ? count : null),
            lastLegShift: lastLegShift);

    public static byte[] CoveredElbowReinforcementGroupDb1(double sideCover, double[]? exactIntervals = null) =>
        ReinforcementDb1(null, 15, 6, null, (exactIntervals is null ? 3 : 1, exactIntervals ?? [125], 0, null, null),
            elbow: 170, elbowSideCover: sideCover);

    public static byte[] CoveredSingleElbowReinforcementDb1() =>
        ReinforcementDb1(null, 15, 6, null, elbow: 170, elbowSideCover: 20);

    public static byte[] BentMeshReinforcementDb1(bool crossBarsBelow) =>
        ReinforcementDb1(null, 15, 6, null, elbow: 170, meshCrossBarsBelow: crossBarsBelow);

    private static byte[] ReinforcementDb1(double[]? hooks, double bendRadius, int hookComponents, double? web,
        (int Mode, double[] Spacing, double ExtraPlacement, double? LastPlacement, int? DefinitionCount)? group = null,
        double? elbow = null, double uniformSpan = 600, double axialShift = 0, double? elbowSideCover = null,
        bool omitFirst = false, double lastLegShift = 0, bool? meshCrossBarsBelow = null,
        (double First, double Last)? localZStations = null, bool inAssembly = false)
    {
        byte[] axes = Body(52, (48, 60));
        byte[] place = Body(120, (0, 52), (8, 12));
        byte[] spacing = Body(120, (0, 55), (8, group?.Spacing.Length ?? 0));
        if (group is { } layout)
        {
            BinaryPrimitives.WriteDoubleLittleEndian(axes.AsSpan(8), 1);
            BinaryPrimitives.WriteDoubleLittleEndian(axes.AsSpan(24), -1);
            if (localZStations is { } stations)
                WriteDoubles(place, 0, 0, stations.First, 0, 0, stations.Last, 0, 0, 0, 0, 0, 0);
            else if (layout.Mode == 1 || elbow.HasValue || web.HasValue)
                WriteDoubles(place, -5, 30, 5, -5, layout.Mode == 1 ? 30 + 1e-8 : 30, -595, 0, 0, layout.ExtraPlacement,
                    0, 0, layout.LastPlacement ?? layout.ExtraPlacement);
            else
                WriteDoubles(place, -5, 30, 0, -5 + axialShift, 30 + uniformSpan, 0, 0, 0, layout.ExtraPlacement, 0, 0, 0);
            WriteDoubles(spacing, layout.Spacing);
        }
        else
        {
            BinaryPrimitives.WriteDoubleLittleEndian(axes, 1);
            BinaryPrimitives.WriteDoubleLittleEndian(axes.AsSpan(32), 1);
        }
        int components = web.HasValue ? 12 : elbow.HasValue ? 9 : 6;
        byte[] points = Body(120, (0, 50), (8, components));
        byte[] definition = Body(56, (0, 20), (4, 70), (16, 50), (20, 54),
            (24, group is null || group.Value.DefinitionCount is not null ? 0 : 55), (28, 52),
            (32, group?.DefinitionCount ?? 0));
        if (web is double width)
        {
            WriteDoubles(points, 0, 0, 0, 0, 240, 0, width, 240, 0, width + lastLegShift, 0, 0);
            if (hooks is not null)
            {
                BinaryPrimitives.WriteInt32LittleEndian(definition.AsSpan(32), 1);
                BinaryPrimitives.WriteDoubleLittleEndian(definition.AsSpan(40), 2);
                BinaryPrimitives.WriteInt32LittleEndian(definition.AsSpan(52), 3);
            }
        }
        else if (elbow is double arm)
        {
            WriteDoubles(points, 0, 0, 0, 240, 0, 0, 240, arm, 0);
        }
        else
        {
            WriteDoubles(points, 0, 0, 0, 2000, 0, 0);
        }
        byte[] hook = Body(120, (0, 53), (8, hookComponents));
        if (hooks is not null) WriteDoubles(hook, hooks);
        byte[] bend = Body(120, (0, 54), (8, 1));
        BinaryPrimitives.WriteDoubleLittleEndian(bend.AsSpan(24), bendRadius);
        byte[] grade = Body(45, (0, 90));
        Ascii("GRADE").CopyTo(grade, 16);
        byte[] size = Body(45, (0, 91));
        Ascii("SIZE").CopyTo(size, 16);
        (byte Marker, byte[] Body, int A, int B)[] values =
            [(4, points, 1, 2), (4, place, 1, 2), (4, hook, 1, 2), (4, bend, 1, 2), (4, spacing, 1, 2)];
        if (elbowSideCover is { } side)
        {
            BinaryPrimitives.WriteInt32LittleEndian(place.AsSpan(4), 56);
            if (group is null)
                WriteDoubles(place, 0, 0, 0, 0, 0, 0, 25, 25, side, 35, 35, side);
            else
                WriteDoubles(place, -5, 30, 5, -5, 30, -595, 25, 25, side, 35, 35, side);
            var endCover = Body(120, (0, 56), (8, 3));
            WriteDoubles(endCover, 10, 15, group is null ? 0 : side);
            values = [.. values, (4, endCover, 1, 2)];
        }

        (byte Marker, byte[] Body, int A, int B)[] strings = [(4, grade, 1, 2), (4, size, 1, 2)];
        byte[][] meshSections = [];
        if (meshCrossBarsBelow is bool below)
        {
            BinaryPrimitives.WriteInt32LittleEndian(definition.AsSpan(8), 92);
            WriteDoubles(place, 1, 2, 0, 1, 2, 600);
            byte[] sizes = Body(45, (0, 93));
            Ascii("SECOND\tSIZE").CopyTo(sizes, 16);
            byte[] pitches = Body(45, (0, 94));
            Ascii("150\t100").CopyTo(pitches, 16);
            strings = [.. strings, (4, sizes, 1, 2), (4, pitches, 1, 2)];
            var mesh = Body(108, (0, 92), (40, 93), (44, 94), (64, 2), (104, below ? 1 : 0));
            BinaryPrimitives.WriteDoubleLittleEndian(mesh.AsSpan(48), 410 - (2 - Math.PI / 2) * 25);
            BinaryPrimitives.WriteDoubleLittleEndian(mesh.AsSpan(56), 600);
            BinaryPrimitives.WriteDoubleLittleEndian(mesh.AsSpan(72), 100);
            BinaryPrimitives.WriteDoubleLittleEndian(mesh.AsSpan(88), 40);
            meshSections = [Db1Section(81, 108, [1], (4, mesh, 1, 2))];
        }

        (byte Marker, byte[] Body, int A, int B)[] objects =
        [
            (4, Body(72, (0, 10), (28, 2)), 1, 2),
            (4, Body(72, (0, 20), (8, inAssembly ? 40 : 0), (28, 47),
                (32, meshCrossBarsBelow.HasValue ? 8 : group is null ? 0 : 1)), 1, 2),
        ];
        byte[][] assemblies = [];
        byte[][] hostRelations = [];
        if (inAssembly)
        {
            objects = [.. objects, (4, Body(72, (0, 40), (8, 40), (28, 15)), 1, 2)];
            assemblies = [Db1Section(2, 92, [1], (4, Body(92, (0, 40), (4, 15), (12, 20), (84, 2)), 1, 2))];
        }
        else
        {
            hostRelations = [Db1Section(16, 60, [1], (4, Body(60, (0, 30), (4, 47), (8, 10), (12, 20)), 1, 2))];
        }

        return Gzip(Db1TablesPayload([
            Db1Section(null, 4, [1]),
            Db1Section(1, 72, [1], objects),
            .. assemblies,
            Db1Section(3, 40, [1], (4, Body(40, (0, 20), (4, 60)), 1, 2)),
            Db1Section(10, 64, [1], (4, Body(64, (0, 10)), 1, 2)),
            .. hostRelations,
            Db1Section(47, 52, [1], (4, axes, 1, 2)),
            Db1Section(50, 45, [1], strings),
            Db1Section(51, 60, [1],
                (4, Body(60, (0, 80), (8, 7), (20, group?.Mode ?? 0), (24, group?.Mode ?? 0),
                    (28, omitFirst ? 2 : 1), (44, 1)), 1, 2)),
            Db1Section(52, 120, [1], values),
            Db1Section(53, 56, [1], (4, definition, 1, 2)),
            Db1Section(54, 32, [1], (4, Body(32, (0, 70), (4, 80), (8, 16), (16, 90), (20, 91), (24, 53)), 1, 2)),
            .. meshSections]));

        static void WriteDoubles(byte[] body, params double[] values)
        {
            for (int i = 0; i < values.Length; i++)
                BinaryPrimitives.WriteDoubleLittleEndian(body.AsSpan(24 + i * sizeof(double)), values[i]);
        }

        static byte[] Body(int size, params (int Offset, int Value)[] words)
        {
            var body = new byte[size];
            foreach (var (offset, value) in words)
                BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(offset), value);
            return body;
        }
    }

    /// <summary>The parts of a DBV@ file. Defaults give a valid file with no warnings; tests change one part.</summary>
    public sealed class DbvParts
    {
        public string Name { get; set; } = "Abc";
        public uint[] Prologue { get; set; } = [1, 7, 0, 0, 0, 1];
        public uint Marker { get; set; } = 0xDBCEC0BC;
        public uint[]? ListHeader { get; set; }
        public List<(uint Value, uint Index, byte[] Guid)> Records { get; set; } =
            [(100, 1, Counting(16)), (1, 2, Counting(16, 0x40))];
        public uint B { get; set; } = 0x400;
        public uint C { get; set; } = 5;
        public uint[] L1 { get; set; } = [1, 2];
        public int[] L2 { get; set; } = [32, -32];
        public uint[]? T { get; set; }
        public List<(uint Marker, int[] R)> C9 { get; set; } = [(0xDBCEC0C9, [0, 1, 0, -1]), (0xDBCEC0C9, [0, 1, 0, -1])];
        public List<byte[]> Sections { get; set; } = [];

        public uint[] DefaultListHeader => [0, 1, 13, (uint)Records.Count + 1];

        public uint[] DefaultT
        {
            get
            {
                uint t1 = B + 32 * (uint)L1.Length;
                return [(uint)Records.Count + 1, t1, 0, 0, t1 - 32, (uint)C9.Count];
            }
        }

        /// <summary>The offset of the list marker.</summary>
        public int MarkerOffset => 8 + Encoding.ASCII.GetByteCount(Name) + 24;

        /// <summary>The offset of B, right after the GUID records.</summary>
        public int BOffset => MarkerOffset + 20 + 24 * Records.Count;

        /// <summary>The offset of T[0].</summary>
        public int TOffset => BOffset + 12 + 8 * L1.Length;

        /// <summary>The offset of the first section.</summary>
        public int SectionsOffset => TOffset + 24 + 20 * C9.Count;

        public byte[] Build()
        {
            byte[] name = Encoding.Latin1.GetBytes(Name);
            var parts = new List<byte[]> { Ascii("DBV@"), Le32((uint)name.Length), name };
            parts.AddRange(Prologue.Select(Le32));
            parts.Add(Le32(Marker));
            parts.AddRange((ListHeader ?? DefaultListHeader).Select(Le32));
            foreach (var r in Records) parts.Add(Concat(Le32(r.Value), Le32(r.Index), r.Guid));
            parts.Add(Le32(B));
            parts.Add(Le32(C));
            parts.Add(Le32((uint)L1.Length));
            parts.AddRange(L1.Select(Le32));
            parts.AddRange(L2.Select(Le32));
            parts.AddRange((T ?? DefaultT).Select(Le32));
            foreach (var c9 in C9) parts.Add(Concat([Le32(c9.Marker), .. c9.R.Select(Le32)]));
            parts.AddRange(Sections);
            return Concat([.. parts]);
        }
    }
}
