using System.Buffers.Binary;
using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public sealed class Db1ModificationEventTests
{
    [Fact]
    public void ResolvesSavedObjectAndDependencyRowsInEventOrder()
    {
        var document = Model(
            Db1Section(1, 72, [1], (4, Body(72, 30), 1, 4), (12, Body(72, 31), 2, 7)),
            Db1Section(38, 24, [1], (4, Body(24, 500, 0, 30), 81, 83)),
            Db1Section(39, 24, [1], (12, Body(24, 501, 0, 31), 21, 34)),
            Db1Section(132, 20, [1],
                (12, Body(20, 17, 31, 98, 0, 15), 18, 20),
                (4, Body(20, 18, 30, 52, 17, 50), 19, 19),
                (4, Body(20, 19, 30, 5, 18, 51), 20, 20),
                (4, Body(20, 20, 30, 53, 500, 82), 21, 21),
                (12, Body(20, 21, 31, 53, 501, 35), 22, 25),
                (4, Body(20, 22, 30, 54, 18, 28), 23, 23),
                (4, Body(20, 23, 30, 101, 0, 27), 24, 24)));

        var events = document.ReadModificationEvents().ToArray();
        Assert.Equal([17, 18, 19, 20, 21, 22, 23], events.Select(item => item.Modification.ModificationId));
        Assert.True(events[0].Row.IsDeleted);
        Assert.Equal(20L, events[0].Row.DeletionTimeId);
        Assert.Equal(31, events[0].ObjectRow!.Value.AsObject().Id);
        Assert.True(events[0].ObjectRow!.Value.IsDeleted);
        Assert.Equal(30, events[1].ObjectRow!.Value.AsObject().Id);
        Assert.Equal(132, events[1].DependencyTableKey);
        Assert.Equal(events[0].Row, events[1].DependencyRow);
        Assert.Null(events[1].TimeReference);
        Assert.Equal(events[1].Row, events[2].DependencyRow);
        Assert.Equal(38, events[3].DependencyTableKey);
        Assert.Equal(500, events[3].DependencyRow!.Value.AsNumAttr().Id);
        Assert.Equal(new Db1ModificationTimeReference(38, events[3].DependencyRow!.Value), events[3].TimeReference);
        Assert.Equal(39, events[4].DependencyTableKey);
        Assert.True(events[4].DependencyRow!.Value.IsDeleted);
        Assert.Null(events[5].DependencyRow);
        Assert.Null(events[6].ObjectRow);

        var model = document.ReadModel();
        Assert.Equal(events.Where(item => item.Modification.Id == 30), model.GetModificationEvents(30));
        Assert.Empty(model.GetModificationEvents(999));
    }

    [Fact]
    public void ResolvesWeldUpdateTimeAndPreservesTheJournalDependency()
    {
        var document = Model(
            Db1Section(1, 72, [1], (4, Body(72, 30, 0, 0, 0, 0, 0, 0, 13), 1, 1)),
            Db1Section(20, 24, [1], (4, Body(24, 30, 7), 1, 49), (12, Body(24, 30, 8), 1, 49)),
            Db1Section(132, 20, [1],
                (4, Body(20, 17, 31, 98, 0, 15), 18, 20),
                (4, Body(20, 18, 32, 98, 0, 15), 19, 49),
                (4, Body(20, 19, 30, 52, 17, 50), 52, 52),
                (4, Body(20, 20, 30, 52, 18, 50), 52, 52)));

        var events = document.ReadModificationEvents().ToArray();
        Assert.Equal(132, events[2].DependencyTableKey);
        Assert.Equal(events[0].Row, events[2].DependencyRow);
        var reference = Assert.IsType<Db1ModificationTimeReference>(events[2].TimeReference);
        Assert.Equal(20, reference.TableKey);
        Assert.Equal(7, reference.Row.AsWelding().CommonAttrId);
        Assert.Equal(49L, reference.Row.DeletionTimeId);
        Assert.Equal(new Db1ModificationTimeReference(132, events[1].Row), events[3].TimeReference);
    }

    [Theory]
    [InlineData(2, 4, 17, 50, 1, 49, false)] // Object type
    [InlineData(13, 12, 17, 50, 1, 49, false)] // Dependency marker
    [InlineData(13, 4, 99, 50, 1, 49, false)] // Missing dependency
    [InlineData(13, 4, 17, 51, 1, 50, false)] // Event time offset
    [InlineData(13, 4, 17, 50, 49, 49, false)] // Weld without an update
    [InlineData(13, 4, 17, 50, 1, 48, false)] // Weld time
    [InlineData(13, 4, 17, 50, 1, 49, true)] // Ambiguous weld
    public void LeavesUnconfirmedWeldUpdateTimeUnresolved(
        int type, byte dependencyMarker, int dependencyId, int storedTime, int weldCreation, int weldTime, bool duplicate)
    {
        var weld = Body(24, 30);
        var document = Model(
            Db1Section(1, 72, [1], (4, Body(72, 30, 0, 0, 0, 0, 0, 0, type), 1, 1)),
            Db1Section(20, 24, [1],
                (4, weld, weldCreation, weldTime), (duplicate ? (byte)4 : (byte)12, weld, weldCreation, weldTime)),
            Db1Section(132, 20, [1],
                (dependencyMarker, Body(20, 17, 31, 98, 0, 15), 18, 20),
                (4, Body(20, 19, 30, 52, dependencyId, storedTime), 52, 52)));

        Assert.Null(document.ReadModificationEvents().Last().TimeReference);
    }

    [Fact]
    public void KeepsUnresolvedRowsWithAmbiguousOrInconsistentReferences()
    {
        var document = Model(
            Db1Section(1, 72, [1], (4, Body(72, 30), 1, 4), (4, Body(72, 30), 3, 5)),
            Db1Section(38, 24, [1],
                (4, Body(24, 500, 0, 30), 81, 83),
                (4, Body(24, 501, 0, 99), 81, 83),
                (12, Body(24, 502, 0, 30), 81, 83)),
            Db1Section(39, 24, [1], (4, Body(24, 500, 0, 30), 81, 83)),
            Db1Section(132, 20, [1],
                (4, Body(20, 50, 30, 53, 500, 82), 70, 70),
                (4, Body(20, 50, 30, 53, 500, 92), 71, 71),
                (4, Body(20, 51, 30, 52, 50, 82), 72, 72),
                (4, Body(20, 52, 30, 53, 501, 82), 73, 73),
                (4, Body(20, 53, 30, 53, 502, 82), 74, 74),
                (4, Body(20, 54, 30, 5, 900, 82), 75, 75)));

        var events = document.ReadModificationEvents().ToArray();

        Assert.Equal(6, events.Length);
        Assert.All(events, item =>
        {
            Assert.Null(item.ObjectRow);
            Assert.Null(item.DependencyRow);
            Assert.Null(item.DependencyTableKey);
        });
    }

    [Fact]
    public void ResolvesGroupedDependenciesByIdObjectAndMarkerInFileOrder()
    {
        var document = Model(
            Db1Section(1, 72, [1], (4, Body(72, 501), 1, 1)),
            Db1Section(10000212, 32, [1],
                (4, Body(32, 500, 4, 30), 11, 11),
                (4, Body(32, 500, 1, 31), 12, 12),
                (12, Body(32, 500, 2, 30), 13, 16),
                (4, Body(32, 500, 3, 30), 14, 14),
                (4, Body(32, 501, 1, 31), 15, 15)),
            Db1Section(10000212, 24, [1], (4, Body(24, 502, 1, 30), 17, 17)),
            Db1Section(132, 20, [1],
                (4, Body(20, 50, 30, 54, 500, 20), 20, 20),
                (12, Body(20, 51, 30, 54, 500, 21), 21, 22),
                (4, Body(20, 52, 30, 54, 501, 22), 22, 22),
                (4, Body(20, 53, 30, 54, 502, 23), 23, 23)));

        var events = document.ReadModificationEvents().ToArray();

        Assert.Equal(10000212, events[0].DependencyTableKey);
        Assert.Null(events[0].DependencyRow);
        Assert.Equal([11L, 14L], events[0].GroupedDependencyRows.Select(row => row.CreationTimeId));
        Assert.Equal(10000212, events[1].DependencyTableKey);
        Assert.True(Assert.Single(events[1].GroupedDependencyRows).IsDeleted);
        Assert.All(events[2..], item =>
        {
            Assert.Null(item.DependencyTableKey);
            Assert.Null(item.DependencyRow);
            Assert.Empty(item.GroupedDependencyRows);
        });
        Assert.Equal(events, document.ReadModel().GetModificationEvents(30));
        Assert.Empty(default(Db1ModificationEvent).GroupedDependencyRows);
    }

    [Fact]
    public void ResolvesCodeFiftyFourTimeReferencesFromItsGroupOrAssembly()
    {
        var document = Model(
            Db1Section(1, 72, [1], (4, Body(72, 40, 40, 80), 3, 3)),
            Db1Section(10000212, 32, [1], (4, Body(32, 500, 1, 31), 4, 4)),
            Db1Section(132, 20, [1],
                (4, Body(20, 106, 31, 54, 500, 105), 107, 107),
                (4, Body(20, 99, 30, 54, 500, 98), 100, 100),
                (4, Body(20, 103, 90, 52, 99, 101), 104, 104),
                (4, Body(20, 199, 80, 98, 0, 0), 200, 200),
                (4, Body(20, 202, 40, 54, 40, 201), 203, 203)));

        var events = document.ReadModificationEvents().ToArray();

        Assert.Equal(new Db1ModificationTimeReference(132, events[2].Row), events[0].TimeReference);
        Assert.Equal(10000212, events[0].DependencyTableKey);
        Assert.Single(events[0].GroupedDependencyRows);
        Assert.Equal(events[1].Row, events[2].DependencyRow);
        Assert.Equal(new Db1ModificationTimeReference(132, events[3].Row), events[4].TimeReference);
        Assert.Null(events[4].DependencyTableKey);
        Assert.Equal(events[0], Assert.Single(document.ReadModel().GetModificationEvents(31)));
    }

    [Fact]
    public void LeavesUnconfirmedCodeFiftyFourTimeReferencesUnresolved()
    {
        var document = Model(
            Db1Section(1, 72, [1], (4, Body(72, 40, 40, 80), 3, 3)),
            Db1Section(132, 20, [1],
                (4, Body(20, 99, 30, 54, 500, 98), 100, 101),
                (4, Body(20, 103, 90, 52, 99, 101), 104, 104),
                (4, Body(20, 106, 31, 54, 501, 105), 107, 107),
                (4, Body(20, 109, 91, 52, 99, 102), 110, 110),
                (4, Body(20, 112, 32, 54, 500, 111), 113, 113),
                (4, Body(20, 119, 92, 52, 99, 101), 120, 120),
                (4, Body(20, 120, 93, 98, 0, 88), 120, 120),
                (4, Body(20, 122, 33, 54, 500, 121), 123, 123),
                (4, Body(20, 199, 81, 98, 0, 0), 200, 200),
                (4, Body(20, 202, 40, 54, 40, 201), 203, 203)));

        Assert.All(document.ReadModificationEvents().Where(item => item.Modification.ModType == 54),
            item => Assert.Null(item.TimeReference));
    }

    [Fact]
    public void ResolvesTimeReferencesForSupportedEventsAndPreservesRawDependency()
    {
        var document = Model(
            Db1Section(1, 72, [1], (4, Body(72, 30), 1, 15)),
            Db1Section(3, 40, [1], (4, Body(40, 30), 2, 16)),
            Db1Section(10, 64, [1], (4, Body(64, 30), 3, 17)),
            Db1Section(13, 32, [1], (4, Body(32, 30), 4, 18)),
            Db1Section(39, 24, [1],
                (4, Body(24, 500, 0, 30), 10, 14),
                (4, Body(24, 501, 0, 31), 10, 14),
                (12, Body(24, 502, 0, 30), 10, 14),
                (4, Body(24, 503, 0, 99), 19, 20)),
            Db1Section(141, 8, [1], (4, Body(8, 30, 11), 5, 13)),
            Db1Section(132, 20, [1],
                (4, Body(20, 50, 30, 1, 0, 11), 21, 21),
                (4, Body(20, 51, 30, 2, 0, 14), 22, 22),
                (4, Body(20, 52, 30, 3, 0, 16), 23, 23),
                (4, Body(20, 53, 30, 5, 52, 17), 24, 24),
                (4, Body(20, 54, 30, 50, 0, 18), 25, 25),
                (4, Body(20, 55, 30, 98, 0, 19), 26, 26),
                (4, Body(20, 56, 99, 103, 0, 20), 27, 27),
                (12, Body(20, 57, 30, 52, 55, 27), 28, 29),
                (4, Body(20, 58, 30, 2, 0, 6), 30, 30)));

        var events = document.ReadModificationEvents().ToArray();

        Assert.Equal(new int?[] { 39, 141, 1, 3, 10, 13, 39, 132, null },
            events.Select(item => item.TimeReference?.TableKey));
        Assert.Equal(500, events[0].TimeReference!.Value.Row.AsStrAttr().Id);
        Assert.Null(events[0].DependencyTableKey);
        Assert.Equal(11, events[1].TimeReference!.Value.Row.AsObjectPhase().PhaseNumber);
        Assert.Equal(events[2].Row, events[3].DependencyRow);
        Assert.Null(events[6].ObjectRow);
        Assert.Equal(events[5].Row, events[7].TimeReference!.Value.Row);
    }

    [Theory]
    [InlineData(48, 0, 4, 80, 102, 0, true)]
    [InlineData(1, 0, 4, 80, 102, 0, false)]
    [InlineData(48, 1, 4, 80, 102, 0, false)]
    [InlineData(48, 0, 12, 80, 102, 0, false)]
    [InlineData(48, 0, 4, 100, 102, 0, false)]
    [InlineData(48, 0, 4, 80, 103, 0, false)]
    [InlineData(48, 0, 4, 80, 102, 6, false)]
    public void ResolvesOnlyConfirmedCodeNinetyEightReferenceModelUpdates(int type, int subtype, int marker,
        int referenceCreation, int eventEnd, int dependency, bool resolves)
    {
        byte[] body = Body(361, 30);
        BinaryPrimitives.WriteDoubleLittleEndian(body.AsSpan(8), 1.625);
        Ascii("campus.ifc").CopyTo(body, 20);
        Le32(41).CopyTo(body, 276);
        string hash = new('a', 40);
        Ascii(hash).CopyTo(body, 280);
        var document = Model(
            Db1Section(1, 72, [1], (4, Body(72, 30, 0, 0, 0, 0, 0, 0, type, subtype), 1, 1)),
            Db1Section(55, 361, [1], ((byte)marker, body, referenceCreation, 100)),
            Db1Section(132, 20, [1], (4, Body(20, 90, 30, 98, dependency, 101), 60, eventEnd)));

        var change = Assert.Single(document.ReadModificationEvents());
        if (resolves)
        {
            var reference = Assert.IsType<Db1ModificationTimeReference>(change.TimeReference);
            Assert.Equal(55, reference.TableKey);
            Assert.Equal(referenceCreation, reference.Row.CreationTimeId);
            Assert.Equal(100, reference.Row.DeletionTimeId);
            Assert.Equal(new ReferenceModelRow(reference.Row, 30, "campus.ifc", 1.625, 41, hash, null),
                change.ReadUpdatedReferenceModel());
            Assert.Equal(change, Assert.Single(document.ReadModel().GetModificationEvents(30)));
        }
        else
        {
            Assert.Null(change.TimeReference);
            Assert.Null(change.ReadUpdatedReferenceModel());
        }
    }

    [Fact]
    public void ReportsTheSavedTextOffsetWhenReadingAMalformedReferenceUpdate()
    {
        byte[] body = Body(361, 30);
        Ascii("invalid").CopyTo(body, 322);
        var document = Model(
            Db1Section(1, 72, [1], (4, Body(72, 30, 0, 0, 0, 0, 0, 0, 48), 1, 1)),
            Db1Section(55, 361, [1], (4, body, 80, 100)),
            Db1Section(132, 20, [1], (4, Body(20, 90, 30, 98, 0, 101), 60, 102)));

        var change = Assert.Single(document.ReadModificationEvents());
        var matched = Assert.IsType<Db1ModificationTimeReference>(change.TimeReference);
        var error = Assert.Throws<InvalidDataException>(() => change.ReadUpdatedReferenceModel());
        Assert.Equal(matched.Row.Offset + 323, error.Data["Offset"]);
    }

    [Fact]
    public void ResolvesSavedIdentityAndJournalRowsOfTheSameReferenceModel()
    {
        var document = Model(
            Db1Section(1, 72, [1], (4, Body(72, 30, 0, 0, 0, 0, 0, 0, 48), 1, 1),
                (4, Body(72, 31, 0, 0, 0, 0, 0, 0, 48), 1, 1), (4, Body(72, 32, 0, 0, 0, 0, 0, 0, 48), 1, 1),
                (4, Body(72, 33, 0, 0, 0, 0, 0, 0, 48), 1, 1)),
            Db1Section(55, 361, [1], (4, Body(361, 30), 1, 1), (4, Body(361, 32), 1, 1)),
            Db1Section(16, 60, [1], (4, Body(60, 41, 48, 30, 31), 1, 1), (4, Body(60, 42, 48, 32, 33), 1, 1)),
            Db1Section(75, 140, [1], (4, Body(140, 31, 0, 0, 2), 100, 100), (4, Body(140, 33), 55, 55)),
            Db1Section(132, 20, [1], (4, Body(20, 90, 30, 98, 0, 101), 60, 102),
                (4, Body(20, 91, 32, 98, 0, 111), 90, 112), (4, Body(20, 92, 33, 98, 0, 130), 110, 131)));

        var events = document.ReadModificationEvents().ToArray();
        var reference = Assert.IsType<Db1ModificationTimeReference>(events[0].TimeReference);
        Assert.Equal(75, reference.TableKey);
        Assert.Equal(31, BinaryPrimitives.ReadInt32LittleEndian(reference.Row.Body.Span));
        Assert.Equal(new Db1ModificationTimeReference(132, events[2].Row), events[1].TimeReference);

        var model = document.ReadModel();
        Assert.Equal(events[0], Assert.Single(model.GetModificationEvents(30)));
        Assert.Equal(events[1], Assert.Single(model.GetModificationEvents(32)));
    }

    [Theory]
    [InlineData(32, 4, 0, 60, 100, 100, 102)]
    [InlineData(30, 12, 0, 60, 100, 100, 102)]
    [InlineData(30, 4, 9, 60, 100, 100, 102)]
    [InlineData(30, 4, 0, 100, 100, 100, 102)]
    [InlineData(30, 4, 0, 60, 99, 100, 102)]
    [InlineData(30, 4, 0, 60, 100, 100, 103)]
    public void LeavesUnverifiedReferenceChildTimeLinksUnresolved(int owner, int marker, int dependency,
        int eventCreation, int identityCreation, int identityEnd, int eventEnd)
    {
        var document = Model(
            Db1Section(1, 72, [1], (4, Body(72, 30, 0, 0, 0, 0, 0, 0, 48), 1, 1),
                (4, Body(72, 31, 0, 0, 0, 0, 0, 0, 48), 1, 1), (4, Body(72, 32, 0, 0, 0, 0, 0, 0, 48), 1, 1)),
            Db1Section(55, 361, [1], (4, Body(361, 30), 1, 1), (4, Body(361, 32), 1, 1)),
            Db1Section(16, 60, [1], (4, Body(60, 41, 48, owner, 31), 1, 1)),
            Db1Section(75, 140, [1], ((byte)marker, Body(140, 31), identityCreation, identityEnd)),
            Db1Section(132, 20, [1], (4, Body(20, 90, 30, 98, dependency, 101), eventCreation, eventEnd)));

        Assert.Null(Assert.Single(document.ReadModificationEvents()).TimeReference);
    }

    [Theory]
    [InlineData(12, 0, 130, 131)]
    [InlineData(4, 7, 130, 131)]
    [InlineData(4, 0, 130, 132)]
    [InlineData(4, 0, 99, 100)]
    public void LeavesAnUnverifiedChildJournalEventUnresolved(int marker, int dependency, int storedTime, int endTime)
    {
        var document = Model(
            Db1Section(1, 72, [1], (4, Body(72, 30, 0, 0, 0, 0, 0, 0, 48), 1, 1),
                (4, Body(72, 31, 0, 0, 0, 0, 0, 0, 48), 1, 1)),
            Db1Section(55, 361, [1], (4, Body(361, 30), 1, 1)),
            Db1Section(16, 60, [1], (4, Body(60, 41, 48, 30, 31), 1, 1)),
            Db1Section(75, 140, [1], (4, Body(140, 31), 55, 55)),
            Db1Section(132, 20, [1], (4, Body(20, 90, 30, 98, 0, 101), 60, 102),
                ((byte)marker, Body(20, 91, 31, 98, dependency, storedTime), 100, endTime)));

        var parent = Assert.Single(document.ReadModificationEvents(), item => item.Modification.Id == 30);
        Assert.Null(parent.TimeReference);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LeavesCompetingReferenceTimeLinksUnresolved(bool childEvent)
    {
        var document = Model(
            Db1Section(1, 72, [1], (4, Body(72, 30, 0, 0, 0, 0, 0, 0, 48), 1, 1),
                (4, Body(72, 31, 0, 0, 0, 0, 0, 0, 48), 1, 1)),
            Db1Section(55, 361, [1], (4, Body(361, 30), 1, 1)),
            Db1Section(16, 60, [1], (4, Body(60, 41, 48, 30, 31), 1, 1)),
            Db1Section(75, 140, [1], (4, Body(140, 31), 100, 100)),
            childEvent
                ? Db1Section(132, 20, [1], (4, Body(20, 91, 31, 98, 0, 130), 100, 131))
                : Db1Section(3, 40, [1], (4, Body(40, 30), 90, 100)),
            Db1Section(132, 20, [1], (4, Body(20, 90, 30, 98, 0, 101), 60, 102)));

        var parent = Assert.Single(document.ReadModificationEvents(), item => item.Modification.Id == 30);
        Assert.Null(parent.TimeReference);
    }

    [Theory]
    [InlineData(99, 99, 4, 12, 1, true)]
    [InlineData(90, 90, 4, 12, 1, false)]
    [InlineData(90, 99, 4, 12, 1, false)]
    [InlineData(99, 100, 4, 12, 1, false)]
    [InlineData(99, 99, 12, 12, 1, false)]
    [InlineData(99, 99, 4, 13, 1, false)]
    [InlineData(99, 99, 4, 12, 2, false)]
    public void ResolvesNewAxesFromTheUpdatedReferenceModelPlacement(int axesStart, int axesEnd, int marker,
        int axesId, int axisCount, bool resolves)
    {
        byte[] axes = Body(52, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, axesId);
        BinaryPrimitives.WriteDoubleLittleEndian(axes.AsSpan(8), 1);
        BinaryPrimitives.WriteDoubleLittleEndian(axes.AsSpan(24), -1);
        var document = Model(
            Db1Section(1, 72, [1], (4, Body(72, 30, 0, 0, 0, 0, 0, 0, 48), 1, 1)),
            Db1Section(3, 40, [1], (4, Body(40, 30, 12), 80, 100)),
            Db1Section(47, 52, [1], Enumerable.Repeat(((byte)marker, axes, axesStart, axesEnd), axisCount).ToArray()),
            Db1Section(132, 20, [1], (4, Body(20, 90, 30, 98, 0, 101), 60, 102)));

        var change = Assert.Single(document.ReadModificationEvents());
        Assert.Equal(3, change.TimeReference?.TableKey);
        Assert.Null(change.ReadUpdatedReferenceModel());
        Assert.Equal(change, Assert.Single(document.ReadModel().GetModificationEvents(30)));
        if (resolves)
        {
            var updated = Assert.IsType<TableRow>(change.UpdatedReferenceModelAxesRow);
            Assert.Equal(new CoordsysAxesRow(12, new(0, 1, 0), new(-1, 0, 0)), updated.AsCoordsysAxes());
            Assert.NotEqual(change, change with { UpdatedReferenceModelAxesRow = null });
        }
        else
        {
            Assert.Null(change.UpdatedReferenceModelAxesRow);
        }
    }

    [Theory]
    [InlineData(1, 80, 0, 102)]
    [InlineData(48, 100, 0, 102)]
    [InlineData(48, 80, 6, 102)]
    [InlineData(48, 80, 0, 103)]
    public void LeavesAxesUnresolvedWithoutAConfirmedReferenceModelPlacementEvent(int type, int originCreation,
        int dependency, int eventEnd)
    {
        byte[] axes = Body(52);
        BinaryPrimitives.WriteInt32LittleEndian(axes.AsSpan(48), 12);
        var document = Model(
            Db1Section(1, 72, [1], (4, Body(72, 30, 0, 0, 0, 0, 0, 0, type), 1, 1)),
            Db1Section(3, 40, [1], (4, Body(40, 30, 12), originCreation, 100)),
            Db1Section(47, 52, [1], (4, axes, 99, 99)),
            Db1Section(132, 20, [1], (4, Body(20, 90, 30, 98, dependency, 101), 60, eventEnd)));

        var change = Assert.Single(document.ReadModificationEvents());
        Assert.Equal(3, change.TimeReference?.TableKey);
        Assert.Null(change.UpdatedReferenceModelAxesRow);
    }

    [Fact]
    public void LeavesDeletedReferenceModelRowsAndEventsUnresolved()
    {
        var document = Model(
            Db1Section(1, 72, [1], (12, Body(72, 30, 0, 0, 0, 0, 0, 0, 48), 1, 1)),
            Db1Section(55, 361, [1], (12, Body(361, 30), 80, 100)),
            Db1Section(132, 20, [1], (12, Body(20, 90, 30, 98, 0, 101), 60, 102)));

        Assert.Null(Assert.Single(document.ReadModificationEvents()).TimeReference);
    }

    [Fact]
    public void LeavesAReferenceModelTimeUnresolvedWhenAnotherRowMatches()
    {
        var document = Model(
            Db1Section(1, 72, [1], (4, Body(72, 30, 0, 0, 0, 0, 0, 0, 48), 1, 1)),
            Db1Section(3, 40, [1], (4, Body(40, 30), 80, 100)),
            Db1Section(55, 361, [1], (4, Body(361, 30), 80, 100)),
            Db1Section(132, 20, [1], (4, Body(20, 90, 30, 98, 0, 101), 60, 102)));

        Assert.Null(Assert.Single(document.ReadModificationEvents()).TimeReference);
    }

    [Fact]
    public void LeavesAmbiguousAndUnsupportedTimeReferencesUnresolved()
    {
        var document = Model(
            Db1Section(38, 24, [1], (4, Body(24, 500, 0, 30), 17, 17)),
            Db1Section(39, 24, [1], (4, Body(24, 501, 0, 30), 17, 17)),
            Db1Section(141, 8, [1], (4, Body(8, 30, 11), 18, 19)),
            Db1Section(132, 20, [1],
                (4, Body(20, 50, 30, 1, 0, 18), 22, 22),
                (4, Body(20, 51, 30, 98, 0, 20), 23, 23),
                (4, Body(20, 52, 30, 4, 0, 18), 24, 24)));

        Assert.All(document.ReadModificationEvents(), item => Assert.Null(item.TimeReference));
    }

    [Fact]
    public void ResolvesCodeFourPourAssignmentAndEarlierUnassignedRelation()
    {
        var document = Model(
            Db1Section(16, 60, [1],
                (4, Body(60, 501, 99, 30, 0), 5, 21),
                (4, Body(60, 502, 99, 31, 60), 6, 25),
                (4, Body(60, 503, 99, 32, 61), 7, 29),
                (4, Body(60, 504, 16, 31, 60), 8, 25),
                (12, Body(60, 505, 99, 31, 0), 9, 25)),
            Db1Section(132, 20, [1],
                (4, Body(20, 23, 31, 4, 0, 22), 24, 24),
                (4, Body(20, 27, 32, 4, 0, 26), 28, 28),
                (4, Body(20, 19, 30, 4, 0, 18), 20, 20)));

        var events = document.ReadModificationEvents().ToArray();

        Assert.Equal(502, events[0].UpdatedPourAssignmentRow!.Value.AsRelation().Id);
        Assert.Equal(60, events[0].UpdatedPourAssignmentRow!.Value.AsRelation().Id2);
        Assert.Equal(new Db1ModificationTimeReference(16, events[2].UpdatedPourAssignmentRow!.Value), events[0].TimeReference);
        Assert.Equal(503, events[1].UpdatedPourAssignmentRow!.Value.AsRelation().Id);
        Assert.Null(events[1].TimeReference);
        Assert.Null(events[2].TimeReference);
        Assert.Null(events[0].DependencyTableKey);
        Assert.Equal(events[0], Assert.Single(document.ReadModel().GetModificationEvents(31)));
    }

    [Fact]
    public void ResolvesSupersededPourAssignmentsOnlyForMatchingJournalRows()
    {
        var document = Model(
            Db1Section(1, 72, [1], (4, Body(72, 60, 0, 0, 0, 0, 0, 0, 90), 1, 1)),
            Db1Section(16, 60, [1],
                (12, Body(60, 501, 99, 30, 0), 5, 21),
                (12, Body(60, 502, 99, 31, 60), 6, 25),
                (4, Body(60, 503, 99, 31, 0), 6, 25)),
            Db1Section(132, 20, [1],
                (12, Body(20, 23, 31, 4, 0, 22), 24, 28),
                (12, Body(20, 19, 30, 4, 0, 18), 20, 28)));
        var events = document.ReadModificationEvents().ToArray();

        Assert.Equal(502, events[0].UpdatedPourAssignmentRow!.Value.AsRelation().Id);
        Assert.Equal(new Db1ModificationTimeReference(16, events[1].UpdatedPourAssignmentRow!.Value), events[0].TimeReference);
        Assert.Empty(Assert.Single(document.ReadModel().PourObjects).RelatedObjectIds);
    }

    [Fact]
    public void LeavesAmbiguousOrUnconfirmedPourWritesUnresolved()
    {
        var document = Model(
            Db1Section(16, 60, [1],
                (4, Body(60, 501, 99, 30, 0), 5, 21),
                (4, Body(60, 502, 99, 30, 70), 6, 21),
                (4, Body(60, 503, 99, 31, 60), 7, 25),
                (4, Body(60, 504, 99, 32, 0), 8, 29),
                (4, Body(60, 505, 99, 33, 0), 33, 33),
                (4, Body(60, 506, 99, 34, 0), 9, 41),
                (4, Body(60, 507, 99, 35, 0), 10, 41),
                (4, Body(60, 508, 99, 36, 80), 11, 45)),
            Db1Section(132, 20, [1],
                (4, Body(20, 19, 30, 4, 0, 18), 20, 20),
                (4, Body(20, 23, 31, 4, 0, 22), 24, 24),
                (4, Body(20, 27, 32, 4, 0, 27), 28, 28),
                (4, Body(20, 31, 33, 4, 0, 30), 32, 32),
                (4, Body(20, 39, 34, 4, 0, 38), 40, 40),
                (4, Body(20, 40, 35, 4, 0, 38), 40, 40),
                (4, Body(20, 43, 36, 4, 0, 42), 44, 44)));

        var events = document.ReadModificationEvents().ToArray();

        Assert.Null(events[0].UpdatedPourAssignmentRow);
        Assert.NotNull(events[1].UpdatedPourAssignmentRow);
        Assert.Null(events[2].UpdatedPourAssignmentRow);
        Assert.Null(events[3].UpdatedPourAssignmentRow);
        Assert.All(events[4..], item => Assert.NotNull(item.UpdatedPourAssignmentRow));
        Assert.All(events, item => Assert.Null(item.TimeReference));
    }

    private static Db1Document Model(params byte[][] sections)
    {
        byte[] data = Db1TablesPayload([Db1Section(null, 4, [1]), .. sections]);
        using var stream = new MemoryStream(Gzip(data));
        return Assert.IsType<Db1Document>(TdbFile.Open(stream));
    }

    private static byte[] Body(int size, params int[] values)
    {
        var body = new byte[size];
        for (int index = 0; index < values.Length; index++)
            BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(index * sizeof(int)), values[index]);
        return body;
    }
}
