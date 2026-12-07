using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using TdbIO.Internal;
using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public sealed class Db1ReferenceModelTests
{
    private static readonly Guid ObjectGuid = new("3b1eca4b-8920-4786-ba01-529775c4a96d");
    private static readonly Guid BasePointGuid = new("747bbf07-23e0-40b3-aa1d-00d06df7ebd0");
    private const string IfcGlobalId = "0aBcD0123456789_abcde$";

    [Fact]
    public void ReadsTheSourceAndResolvesIdentityAndPlacement()
    {
        const string source = @"C:\examples\référence.ifc";
        var doc = Open(
            Db1Section(55, 361, [1],
                (12, Reference(10, @"C:\old.ifc"), 1, 4),
                (4, Reference(11, source, BasePointGuid.ToString("D")), 5, 8)),
            Db1Section(55, 100, [1], (4, new byte[100], 5, 8)),
            Db1Section(1, 72, [1], (4, Object(11, 48), 5, 8)),
            Db1Section(3, 40, [1], (4, Coordinates(11, 21), 5, 8)),
            Db1Section(47, 52, [1], (4, Axes(21), 5, 8)),
            Db1Section(141, 8, [1], (12, Phase(11, 2), 1, 5), (4, Phase(11, 7), 5, 8)));

        var reference = Assert.Single(doc.ReadReferenceModels());
        Assert.Equal(11, reference.Id);
        Assert.Equal(ObjectGuid, reference.ObjectGuid);
        Assert.Equal(source, reference.SourcePath);
        Assert.Equal(1.25, reference.Scale);
        Assert.Equal(BasePointGuid, reference.BasePointGuid);
        Assert.Equal(7, reference.PhaseNumber);
        Assert.Equal(new ModelVector3D(1500, -2400, 325), reference.ModelLocation);
        Assert.Equal(new CoordsysAxesRow(21, new(0, 1, 0), new(-1, 0, 0)), reference.Axes);
        Assert.Equal(new ReferenceModelRow(reference.Row, 11, source, 1.25, 0, null, BasePointGuid),
            reference.Row.AsReferenceModel());
        Assert.True(reference.TryGetPlacement(out var placement));
        Assert.Equal(new Db1ReferencePlacement(new(1500, -2400, 325),
            new(0, 1.25, 0), new(-1.25, 0, 0), new(0, 0, 1.25)), placement);
        Assert.Equal(8L, reference.Row.DeletionTimeId);
        Assert.Equal(reference, Assert.Single(doc.ReadModel().ReferenceModels));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.MaxValue)]
    public void RejectsInvalidOrOverflowingReferenceScale(double scale)
    {
        var reference = new Db1ReferenceModel(default, 1, null, "site.ifc", scale, null,
            new(3, 4, 5), new(7, new(2, 0, 0), new(0, 1, 0)));

        Assert.False(reference.TryGetPlacement(out var placement));
        Assert.Equal(default, placement);
    }

    [Fact]
    public void RejectsDegenerateDirectionsAndNonFiniteOrigins()
    {
        var reference = new Db1ReferenceModel(default, 1, null, "site.ifc", 1, null,
            new(3, 4, 5), new(7, new(1, 0, 0), new(2, 0, 0)));
        Assert.False(reference.TryGetPlacement(out _));

        var invalidOrigin = reference with
        {
            Axes = new CoordsysAxesRow(7, new(1, 0, 0), new(0, 1, 0)),
            ModelLocation = new(double.NaN, 4, 5),
        };
        Assert.False(invalidOrigin.TryGetPlacement(out _));
    }

    [Fact]
    public void LeavesAmbiguousReferencePhaseUnresolved()
    {
        var doc = Open(Db1Section(55, 361, [1], (4, Reference(11, "site.ifc"), 5, 8)),
            Db1Section(1, 72, [1], (4, Object(11, 48), 5, 8)),
            Db1Section(141, 8, [1], (4, Phase(11, 7), 5, 8), (4, Phase(11, 9), 5, 8)));

        Assert.Null(Assert.Single(doc.ReadReferenceModels()).PhaseNumber);
    }

    [Fact]
    public void ReadsUniqueReferenceObjectIdentitiesAndDistinguishesIfcLayout()
    {
        var doc = Open(
            Db1Section(1, 72, [1], (4, Object(31, 48), 5, 8), (4, Object(32, 48), 5, 8),
                (4, Object(33, 48), 5, 8), (4, Object(34, 2), 5, 8)),
            Db1Section(75, 140, [1], (4, ObjectIdentity(32, 1, IfcGlobalId), 5, 8),
                (4, ObjectIdentity(31, 2, IfcGlobalId), 5, 8), (12, ObjectIdentity(31, 1), 1, 5),
                (4, ObjectIdentity(33, 2, IfcGlobalId), 5, 8), (4, ObjectIdentity(33, 1), 5, 8),
                (4, ObjectIdentity(34, 2, IfcGlobalId), 5, 8), (4, ObjectIdentity(35, 2, IfcGlobalId), 5, 8)));

        var identities = doc.ReadReferenceModelObjectIdentities();
        Assert.Equal([32, 31], identities.Select(identity => identity.Id));
        Assert.Null(identities[0].IfcGlobalId);
        Assert.Equal(ObjectGuid, identities[1].ObjectGuid);
        Assert.Equal(IfcGlobalId, identities[1].IfcGlobalId);
        Assert.Equal(identities, doc.ReadModel().ReferenceModelObjectIdentities);
    }

    [Fact]
    public void ResolvesTheSameIfcGlobalIdWithinEachReferenceModelInsertion()
    {
        var doc = Open(
            Db1Section(1, 72, [1], (4, Object(11, 48), 5, 8), (4, Object(12, 48), 5, 8),
                (4, Object(31, 48), 5, 8), (4, Object(32, 48, BasePointGuid), 5, 8), (4, Object(33, 48), 5, 8)),
            Db1Section(55, 361, [1], (4, Reference(11, "site.ifc"), 5, 8), (4, Reference(12, "site.ifc"), 5, 8)),
            Db1Section(16, 60, [1], (4, Ownership(41, 12, 32), 5, 8), (4, Ownership(42, 11, 31), 5, 8),
                (4, Ownership(43, 11, 33), 5, 8), (12, Ownership(44, 12, 31), 1, 4)),
            Db1Section(75, 140, [1], (4, ObjectIdentity(33, 1), 5, 8),
                (4, ObjectIdentity(32, 2, IfcGlobalId), 5, 8), (4, ObjectIdentity(31, 2, IfcGlobalId), 5, 8)));

        var identities = doc.ReadReferenceModelObjectIdentities();
        Assert.Equal([33, 32, 31], identities.Select(identity => identity.Id));
        Assert.Equal(new int?[] { 11, 12, 11 }, identities.Select(identity => identity.ReferenceModelId));
        Assert.Equal(identities[1].IfcGlobalId, identities[2].IfcGlobalId);
        Assert.NotEqual(identities[1].ObjectGuid, identities[2].ObjectGuid);

        var model = doc.ReadModel();
        Assert.Equal(identities, model.ReferenceModelObjectIdentities);
        Assert.Equal([33, 31], model.GetReferenceModelObjectIdentities(11).Select(identity => identity.Id));
        Assert.Equal(32, Assert.Single(model.GetReferenceModelObjectIdentities(12)).Id);
        Assert.Empty(model.GetReferenceModelObjectIdentities(13));
    }

    [Theory]
    [InlineData(14)]
    [InlineData(13)]
    [InlineData(99)]
    public void KeepsIdentitiesWithAmbiguousOrUnsupportedOwnership(int competingOwner)
    {
        var doc = Open(
            Db1Section(1, 72, [1], (4, Object(11, 48), 5, 8), (4, Object(12, 48), 5, 8), (4, Object(13, 2), 5, 8),
                (4, Object(14, 48), 5, 8), (4, Object(31, 48), 5, 8), (4, Object(32, 48), 5, 8), (4, Object(33, 48), 5, 8), (4, Object(34, 48), 5, 8),
                (4, Object(35, 48), 5, 8), (4, Object(36, 48), 5, 8), (4, Object(37, 48), 5, 8)),
            Db1Section(55, 361, [1], (4, Reference(11, "one.ifc"), 5, 8), (4, Reference(12, "two.ifc"), 5, 8),
                (4, Reference(12, "duplicate.ifc"), 5, 8), (4, Reference(13, "three.ifc"), 5, 8),
                (4, Reference(14, "four.ifc"), 5, 8), (4, Reference(37, "self.ifc"), 5, 8)),
            Db1Section(16, 60, [1], (4, Ownership(41, 11, 31), 5, 8), (4, Ownership(42, competingOwner, 31), 5, 8),
                (4, Ownership(43, 12, 32), 5, 8), (4, Ownership(44, 13, 33), 5, 8), (4, Ownership(45, 34, 11), 5, 8),
                (4, Ownership(46, 11, 35, type: 87), 5, 8), (12, Ownership(47, 11, 36), 1, 4), (4, Ownership(48, 37, 37), 5, 8)),
            Db1Section(32, 60, [1], (4, Ownership(49, 11, 36), 5, 8)),
            Db1Section(75, 140, [1], Enumerable.Range(31, 7)
                .Select(id => ((byte)4, ObjectIdentity(id, 2, IfcGlobalId), 5, 8)).ToArray()));

        var identities = doc.ReadReferenceModelObjectIdentities();
        Assert.Equal(Enumerable.Range(31, 7), identities.Select(identity => identity.Id));
        Assert.All(identities, identity => Assert.Null(identity.ReferenceModelId));
    }

    [Fact]
    public void ReportsAnInvalidIfcGlobalIdAtTheSavedField()
    {
        var doc = Open(Db1Section(1, 72, [1], (4, Object(31, 48), 5, 8)),
            Db1Section(75, 140, [1], (4, ObjectIdentity(31, 2, "9" + IfcGlobalId[1..]), 5, 8)));
        var row = Assert.Single(doc.ReadTables().Single(section => section.Key == 75).Rows);

        var error = Assert.Throws<InvalidDataException>(() => doc.ReadReferenceModelObjectIdentities());
        Assert.Equal(row.Offset + 21, error.Data["Offset"]);
    }

    [Fact]
    public void PreservesReferencesWithUnexpectedOrAmbiguousPlacementRows()
    {
        var doc = Open(
            Db1Section(55, 361, [1],
                (4, Reference(11, "site.ifc"), 5, 8), (4, Reference(12, "building.ifc"), 5, 8)),
            Db1Section(1, 72, [1], (4, Object(11, 2), 5, 8), (4, Object(12, 48), 5, 8)),
            Db1Section(3, 40, [1], (4, Coordinates(11, 21), 5, 8),
                (4, Coordinates(12, 21), 5, 8), (4, Coordinates(12, 22), 5, 8)));

        var references = doc.ReadReferenceModels();
        Assert.Equal(["site.ifc", "building.ifc"], references.Select(item => item.SourcePath));
        Assert.Null(references[0].ObjectGuid);
        Assert.Equal(ObjectGuid, references[1].ObjectGuid);
        Assert.All(references, item =>
        {
            Assert.Null(item.BasePointGuid);
            Assert.Null(item.ModelLocation);
            Assert.Null(item.Axes);
            Assert.False(item.TryGetPlacement(out _));
        });
    }

    [Fact]
    public void ReportsTheFileOffsetOfAnInvalidReferenceBasePointGuid()
    {
        var doc = Open(Db1Section(55, 361, [1], (4, Reference(11, "site.ifc", "invalid"), 5, 8)));
        var row = Assert.Single(doc.ReadTables().Single(section => section.Key == 55).Rows);

        var error = Assert.Throws<InvalidDataException>(() => doc.ReadReferenceModels());

        Assert.Equal(row.Offset + 323, error.Data[FormatError.OffsetKey]);
        var directError = Assert.Throws<InvalidDataException>(() => row.AsReferenceModel());
        Assert.Equal(error.Message, directError.Message);
    }

    [Fact]
    public void ReadsRevisionsEvenWhenAnUnrelatedReferenceFieldIsMalformed()
    {
        string hash = new('a', 39);
        var doc = Open(
            Db1Section(55, 361, [1], (4, Reference(11, "site.ifc", "invalid", revisionList: 51, currentHash: hash), 5, 8)),
            Db1Section(102, 60, [1], (4, ListBlock(51, 0, 31), 5, 8)),
            Db1Section(123, 142, [1], (4, Revision(31, hash), 5, 8)));
        Assert.True(Assert.Single(doc.ReadReferenceModelRevisions()).IsCurrentRevision);
    }

    [Fact]
    public void ReadsRevisionListsInOrderAndMatchesCurrentHashWithinEachModel()
    {
        string firstHash = new('a', 39);
        string secondHash = new('b', 40);
        var doc = Open(
            Db1Section(55, 361, [1],
                (4, Reference(11, "site.ifc", revisionList: 51, currentHash: secondHash), 5, 8),
                (4, Reference(12, "building.ifc", revisionList: 53, currentHash: secondHash), 5, 8)),
            Db1Section(102, 60, [1],
                (4, ListBlock(51, 52, 31), 5, 8),
                (4, ListBlock(52, 0, 32), 5, 8),
                (4, ListBlock(53, 0, 33), 5, 8)),
            Db1Section(123, 142, [1],
                (4, Revision(32, secondHash), 5, 8),
                (4, Revision(33, secondHash), 5, 8),
                (12, Revision(31, secondHash), 4, 5),
                (4, Revision(31, firstHash), 5, 8)));

        var references = doc.ReadReferenceModels();
        Assert.All(references, reference => Assert.Equal(secondHash, reference.CurrentRevisionHash));
        var revisions = doc.ReadReferenceModelRevisions().ToArray();
        Assert.Equal([31, 32, 33], revisions.Select(item => item.Id));
        Assert.Equal([11, 11, 12], revisions.Select(item => item.ReferenceModelId));
        Assert.Equal([firstHash, secondHash, secondHash], revisions.Select(item => item.Hash));
        Assert.Equal([false, true, true], revisions.Select(item => item.IsCurrentRevision));
        var model = doc.ReadModel();
        Assert.Equal(revisions.Take(2), model.GetReferenceModelRevisions(11));
        Assert.Empty(model.GetReferenceModelRevisions(999));
    }

    [Fact]
    public void LeavesTheCurrentRevisionUnresolvedWhenTheHashRepeatsInTheList()
    {
        string hash = new('a', 39);
        var doc = Open(
            Db1Section(55, 361, [1], (4, Reference(11, "site.ifc", revisionList: 51, currentHash: hash), 5, 8)),
            Db1Section(102, 60, [1], (4, ListBlock(51, 0, 31, 32), 5, 8)),
            Db1Section(123, 142, [1], (4, Revision(31, hash), 5, 8), (4, Revision(32, hash), 5, 8)));

        Assert.All(doc.ReadReferenceModelRevisions(), item => Assert.False(item.IsCurrentRevision));
    }

    [Fact]
    public void ReadsStoredRevisionOwnerIdsIndependentlyOfOwnerRecordAvailability()
    {
        var owner = new byte[180];
        Le32(71).CopyTo(owner, 0);
        var doc = Open(
            Db1Section(55, 361, [1], (4, Reference(11, "site.ifc", revisionList: 51), 5, 8)),
            Db1Section(102, 60, [1], (4, ListBlock(51, 0, 31, 32, 33), 5, 8)),
            Db1Section(123, 142, [1], (4, Revision(31, "", ownerId: 71), 5, 8),
                (4, Revision(32, "", ownerId: 72), 5, 8), (4, Revision(33, ""), 5, 8)),
            Db1Section(62, 180, [1], (4, owner, 5, 8)));

        var revisions = doc.ReadModel().GetReferenceModelRevisions(11).ToList();
        Assert.Equal([71, 72, 0], revisions.Select(revision => revision.OwnerId));
        Assert.Equal(Assert.Single(doc.ReadOwnerRecords()).Id, revisions[0].OwnerId);
    }

    [Fact]
    public void NativeJsonIncludesSavedReferencesAndTheirOrderedRevisionsWhenRequested()
    {
        const string source = @"C:\examples\building.ifc";
        string earlierHash = new('a', 39);
        string laterHash = new('b', 40);
        var earlier = Revision(31, earlierHash, ownerId: 71);
        var later = Revision(32, laterHash);
        Ascii("building.ifc").CopyTo(earlier, 60);
        Ascii("building.dgn").CopyTo(later, 60);
        BinaryPrimitives.WriteUInt32LittleEndian(earlier.AsSpan(48), 1_770_000_000);
        BinaryPrimitives.WriteUInt32LittleEndian(earlier.AsSpan(56), 1_443_200_425);
        var model = Open(
            Db1Section(55, 361, [1],
                (4, Reference(11, source, BasePointGuid.ToString("D"), 51, earlierHash), 5, 8),
                (4, Reference(12, "site.dwg"), 5, 8)),
            Db1Section(1, 72, [1], (4, Object(11, 48), 5, 8)),
            Db1Section(3, 40, [1], (4, Coordinates(11, 21), 5, 8)),
            Db1Section(47, 52, [1], (4, Axes(21), 5, 8)),
            Db1Section(102, 60, [1], (4, ListBlock(51, 0, 31, 32), 5, 8)),
            Db1Section(123, 142, [1], (4, later, 5, 8), (4, earlier, 5, 8)),
            Db1Section(141, 8, [1], (4, Phase(11, 7), 5, 8))).ReadModel();

        using var ordinary = JsonDocument.Parse(model.ToJson());
        Assert.False(ordinary.RootElement.TryGetProperty("referenceModels", out _));

        using var json = JsonDocument.Parse(model.ToJson(indented: false, includeProjectMetadata: true));
        var references = json.RootElement.GetProperty("referenceModels").EnumerateArray().ToArray();
        Assert.Equal([11, 12], references.Select(reference => reference.GetProperty("id").GetInt32()));
        var saved = references[0];
        Assert.Equal(ObjectGuid, saved.GetProperty("objectGuid").GetGuid());
        Assert.Equal(BasePointGuid, saved.GetProperty("basePointGuid").GetGuid());
        Assert.Equal(source, saved.GetProperty("sourcePath").GetString());
        Assert.Equal(1.25, saved.GetProperty("scale").GetDouble());
        Assert.Equal(7, saved.GetProperty("phaseNumber").GetInt32());
        Assert.Equal(-2400, saved.GetProperty("modelLocation").GetProperty("y").GetDouble());
        Assert.Equal(21, saved.GetProperty("axes").GetProperty("id").GetInt32());
        Assert.Equal(1, saved.GetProperty("axes").GetProperty("firstDirection").GetProperty("y").GetDouble());
        Assert.Equal(earlierHash, saved.GetProperty("currentRevisionHash").GetString());
        var revisions = saved.GetProperty("revisions").EnumerateArray().ToArray();
        Assert.Equal([31, 32], revisions.Select(revision => revision.GetProperty("id").GetInt32()));
        Assert.Equal([true, false], revisions.Select(revision => revision.GetProperty("isCurrentRevision").GetBoolean()));
        Assert.Equal(earlierHash, revisions[0].GetProperty("hash").GetString());
        Assert.Equal(71, revisions[0].GetProperty("ownerId").GetInt32());
        Assert.Equal("building.ifc", revisions[0].GetProperty("fileName").GetString());
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1_770_000_000), revisions[0].GetProperty("importedAtUtc").GetDateTimeOffset());
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1_443_200_425), revisions[0].GetProperty("sourceModifiedAtUtc").GetDateTimeOffset());
        Assert.Equal($"datastorage/ref/{earlierHash}.ifczip", revisions[0].GetProperty("cachedRelativePath").GetString());
        Assert.Equal($"datastorage/ref/{earlierHash}.trb", revisions[0].GetProperty("cachedTrimBimRelativePath").GetString());
        Assert.False(revisions[1].TryGetProperty("cachedRelativePath", out _));
        Assert.False(revisions[1].TryGetProperty("cachedTrimBimRelativePath", out _));
        Assert.False(saved.TryGetProperty("visibility", out _));
        Assert.False(saved.TryGetProperty("row", out _));
        Assert.False(references[1].TryGetProperty("objectGuid", out _));
        Assert.False(references[1].TryGetProperty("phaseNumber", out _));
        Assert.False(references[1].TryGetProperty("axes", out _));
        Assert.Empty(references[1].GetProperty("revisions").EnumerateArray());
    }

    [Fact]
    public void MetadataJsonReportsNonFiniteReferenceScaleAtTheSavedField()
    {
        var reference = Reference(11, "site.ifc");
        BinaryPrimitives.WriteDoubleLittleEndian(reference.AsSpan(8), double.NaN);
        var model = Open(Db1Section(55, 361, [1], (4, reference, 5, 8))).ReadModel();

        Assert.DoesNotContain("referenceModels", model.ToJson());
        var error = Assert.Throws<InvalidDataException>(() => model.ToJson(indented: false, includeProjectMetadata: true));
        Assert.Equal(Assert.Single(model.ReferenceModels).Row.Offset + 9, error.Data["Offset"]);
    }

    [Theory]
    [InlineData(@"C:\source\référence.IFC", "référence.IFC", 39, true, ".ifczip")]
    [InlineData("source/site.ifczip", "site.ifczip", 40, true, ".ifczip")]
    [InlineData("source/site.DWG", "site.DWG", 40, true, ".dwg")]
    [InlineData("source/site.DXF", "site.DXF", 40, true, ".dxf")]
    [InlineData("site.skp", "site.skp", 39, true, ".skp")]
    [InlineData("site.obj", "site.obj", 40, true, ".obj")]
    [InlineData("source/site.dgn", "site.dgn", 40, true, null)]
    [InlineData("source/site.ifc", "site.ifc", 40, false, null)]
    [InlineData("source/site.ifc", "site.ifc", 38, true, null)]
    public void ReadsRevisionFileNameDatesAndTheSupportedCachePath(string path, string fileName, int hashLength,
        bool validHash, string? cacheExtension)
    {
        string hash = new(validHash ? 'b' : '/', hashLength);
        const uint imported = 1_770_000_000;
        const uint modified = 1_443_200_425;
        var revision = Revision(31, hash);
        BinaryPrimitives.WriteUInt32LittleEndian(revision.AsSpan(48), imported);
        BinaryPrimitives.WriteUInt32LittleEndian(revision.AsSpan(56), modified);
        Encoding.Latin1.GetBytes(path).CopyTo(revision, 60);
        var doc = Open(
            Db1Section(55, 361, [1], (4, Reference(11, "site.ifc", revisionList: 51, currentHash: hash), 5, 8)),
            Db1Section(102, 60, [1], (4, ListBlock(51, 0, 31), 5, 8)),
            Db1Section(123, 142, [1], (4, revision, 5, 8)));

        var result = Assert.Single(doc.ReadReferenceModelRevisions());
        Assert.Equal(fileName, result.FileName);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(imported), result.ImportedAtUtc);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(modified), result.SourceModifiedAtUtc);
        Assert.Equal(cacheExtension is null ? null : $"datastorage/ref/{hash}{cacheExtension}", result.CachedRelativePath);
        Assert.Equal(cacheExtension is null ? null : $"datastorage/ref/{hash}.trb", result.CachedTrimBimRelativePath);
        Assert.True(result.IsCurrentRevision);
    }

    [Theory]
    [InlineData(51, false)]
    [InlineData(52, false)]
    [InlineData(0, true)]
    public void ReportsTheBrokenRevisionLinkOffset(int nextId, bool missingRevision)
    {
        int[] ids = missingRevision ? [31] : [];
        var doc = Open(
            Db1Section(55, 361, [1], (4, Reference(11, "site.ifc", revisionList: 51), 5, 8)),
            Db1Section(102, 60, [1], (4, ListBlock(51, nextId, ids), 5, 8)));
        var block = Assert.Single(doc.ReadTables().Single(section => section.Key == 102).Rows);

        Assert.Single(doc.ReadReferenceModels());
        var error = Assert.Throws<InvalidDataException>(() => doc.ReadReferenceModelRevisions().ToArray());
        Assert.Equal(block.Offset + (missingRevision ? 21 : 5), error.Data[FormatError.OffsetKey]);
    }

    private static Db1Document Open(params byte[][] sections) =>
        Db1Document.Create(Db1TablesPayload([Db1Section(null, 4, [1]), .. sections]), Encoding.Latin1);

    private static byte[] Reference(int id, string path, string basePoint = "", int revisionList = 0, string currentHash = "")
    {
        var body = new byte[361];
        Le32(id).CopyTo(body, 0);
        BinaryPrimitives.WriteDoubleLittleEndian(body.AsSpan(8), 1.25);
        Encoding.Latin1.GetBytes(path).CopyTo(body, 20);
        Le32(revisionList).CopyTo(body, 276);
        Ascii(currentHash).CopyTo(body, 280);
        Ascii(basePoint).CopyTo(body, 322);
        return body;
    }

    private static byte[] ListBlock(int id, int next, params int[] items)
    {
        var body = new byte[60];
        Le32(id).CopyTo(body, 0);
        Le32(next).CopyTo(body, 4);
        Le32(items.Length).CopyTo(body, 8);
        for (int index = 0; index < items.Length; index++)
            Le32(items[index]).CopyTo(body, 20 + index * sizeof(int));
        return body;
    }

    private static byte[] Revision(int id, string hash, int ownerId = 0)
    {
        var body = new byte[142];
        Le32(id).CopyTo(body, 0);
        Ascii(hash).CopyTo(body, 4);
        Le32(ownerId).CopyTo(body, 52);
        return body;
    }

    private static byte[] ObjectIdentity(int id, int kind, string ifcGlobalId = "")
    {
        var body = new byte[140];
        Le32(id).CopyTo(body, 0);
        Le32(kind).CopyTo(body, 12);
        Ascii(ifcGlobalId).CopyTo(body, 20);
        return body;
    }

    private static byte[] Ownership(int id, int owner, int child, int type = 48) =>
        [.. Le32(id), .. Le32(type), .. Le32(owner), .. Le32(child), .. new byte[44]];

    private static byte[] Phase(int id, int number) => [.. Le32(id), .. Le32(number)];

    private static byte[] Object(int id, int type, Guid? guid = null)
    {
        var body = new byte[72];
        Le32(id).CopyTo(body, 0);
        (guid ?? ObjectGuid).ToByteArray(bigEndian: true).CopyTo(body, 12);
        Le32(type).CopyTo(body, 28);
        return body;
    }

    private static byte[] Coordinates(int id, int axesId)
    {
        var body = new byte[40];
        Le32(id).CopyTo(body, 0);
        Le32(axesId).CopyTo(body, 4);
        BinaryPrimitives.WriteDoubleLittleEndian(body.AsSpan(8), 1500);
        BinaryPrimitives.WriteDoubleLittleEndian(body.AsSpan(16), -2400);
        BinaryPrimitives.WriteDoubleLittleEndian(body.AsSpan(24), 325);
        return body;
    }

    private static byte[] Axes(int id)
    {
        var body = new byte[52];
        BinaryPrimitives.WriteDoubleLittleEndian(body.AsSpan(8), 1);
        BinaryPrimitives.WriteDoubleLittleEndian(body.AsSpan(24), -1);
        Le32(id).CopyTo(body, 48);
        return body;
    }
}
