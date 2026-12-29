using System.Buffers.Binary;

namespace TdbIO.Tests;

internal static partial class Synthetic
{
    internal static readonly Guid FirstReferenceGuid = new("f4459dee-0dd7-46db-8c95-da1fba64e050");
    internal static readonly Guid SecondReferenceGuid = new("5ba5dc8e-75f3-4342-8429-456a65b4cf65");
    internal static readonly string ReferenceSceneHash = new('b', 40);

    internal static byte[] ReferenceScenePayload(bool tiltSecond = false, double firstZ = 0, double secondZ = 0,
        (int OwnerId, Guid ObjectGuid, string IfcGlobalId)[]? identities = null, byte[][]? additionalSections = null,
        double secondScale = 0.5, double firstScale = 2, double axisLength = 1)
    {
        string otherHash = new('c', 40);
        identities ??= [];
        byte[][] identitySections = identities.Length == 0 ? [] :
        [
            Db1Section(75, 140, [1], identities.Select((identity, index) =>
                ((byte)4, ReferenceObjectIdentity(101 + index, identity.IfcGlobalId), 5, 8)).ToArray()),
            Db1Section(16, 60, [1], identities.Select((identity, index) =>
                ((byte)4, ReferenceObjectOwnership(201 + index, identity.OwnerId, 101 + index), 5, 8)).ToArray()),
        ];
        return Gzip(Db1TablesPayload([
            Db1Section(null, 4, [1]),
            Db1Section(55, 361, [1], (4, Reference(11, 51, firstScale), 5, 8),
                (4, Reference(12, 52, secondScale), 5, 8)),
            Db1Section(1, 72, [1], [(4, Object(11, FirstReferenceGuid), 5, 8),
                (4, Object(12, SecondReferenceGuid), 5, 8),
                .. identities.Select((identity, index) => ((byte)4, Object(101 + index, identity.ObjectGuid), 5, 8))]),
            Db1Section(3, 40, [1], (4, Coordinates(11, 21, 1000, 2000, firstZ), 5, 8),
                (4, Coordinates(12, 22, -4000, 5000, secondZ), 5, 8)),
            Db1Section(47, 52, [1], (4, Axes(21, rotate: true, length: axisLength), 5, 8),
                (4, Axes(22, rotate: false, tilt: tiltSecond, length: axisLength), 5, 8)),
            Db1Section(102, 60, [1], (4, Revisions(51, 31, 32), 5, 8),
                (4, Revisions(52, 33), 5, 8)),
            Db1Section(123, 142, [1], (4, Revision(31, ReferenceSceneHash), 5, 8),
                (4, Revision(32, otherHash), 5, 8), (4, Revision(33, ReferenceSceneHash), 5, 8)),
            .. identitySections,
            .. additionalSections ?? [],
        ]));
    }

    private static byte[] Reference(int id, int list, double scale)
    {
        var body = new byte[361];
        Le32(id).CopyTo(body, 0);
        BinaryPrimitives.WriteDoubleLittleEndian(body.AsSpan(8), scale);
        Ascii("missing-source/reference.ifc").CopyTo(body, 20);
        Le32(list).CopyTo(body, 276);
        Ascii(ReferenceSceneHash).CopyTo(body, 280);
        return body;
    }

    private static byte[] Object(int id, Guid guid)
    {
        var body = new byte[72];
        Le32(id).CopyTo(body, 0);
        guid.ToByteArray(bigEndian: true).CopyTo(body, 12);
        Le32(48).CopyTo(body, 28);
        return body;
    }

    private static byte[] ReferenceObjectIdentity(int childId, string ifcGlobalId)
    {
        var body = new byte[140];
        Le32(childId).CopyTo(body, 0);
        Le32(2).CopyTo(body, 12);
        Ascii(ifcGlobalId).CopyTo(body, 20);
        return body;
    }

    private static byte[] ReferenceObjectOwnership(int id, int ownerId, int childId) =>
        [.. Le32(id), .. Le32(48), .. Le32(ownerId), .. Le32(childId), .. new byte[44]];

    private static byte[] Coordinates(int id, int axes, double x, double y, double z)
    {
        var body = new byte[40];
        Le32(id).CopyTo(body, 0);
        Le32(axes).CopyTo(body, 4);
        BinaryPrimitives.WriteDoubleLittleEndian(body.AsSpan(8), x);
        BinaryPrimitives.WriteDoubleLittleEndian(body.AsSpan(16), y);
        BinaryPrimitives.WriteDoubleLittleEndian(body.AsSpan(24), z);
        return body;
    }

    private static byte[] Axes(int id, bool rotate, bool tilt = false, double length = 1)
    {
        var body = new byte[52];
        BinaryPrimitives.WriteDoubleLittleEndian(body.AsSpan(rotate ? 8 : 0), length);
        int yAxisComponent = rotate ? 24 : tilt ? 40 : 32;
        BinaryPrimitives.WriteDoubleLittleEndian(body.AsSpan(yAxisComponent), rotate ? -length : length);
        Le32(id).CopyTo(body, 48);
        return body;
    }

    private static byte[] Revisions(int id, params int[] revisions)
    {
        var body = new byte[60];
        Le32(id).CopyTo(body, 0);
        Le32(revisions.Length).CopyTo(body, 8);
        for (int i = 0; i < revisions.Length; i++)
            Le32(revisions[i]).CopyTo(body, 20 + i * sizeof(int));
        return body;
    }

    private static byte[] Revision(int id, string hash)
    {
        var body = new byte[142];
        Le32(id).CopyTo(body, 0);
        Ascii(hash).CopyTo(body, 4);
        Ascii("reference.ifc").CopyTo(body, 60);
        return body;
    }
}
