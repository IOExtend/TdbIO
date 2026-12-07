using System.Text;

namespace TdbIO.Internal;

internal static class GeneratedReinforcementGroupReader
{
    private const int SourceRelationType = 60005;
    private const int MemberRelationType = 60003;

    internal static void Link(IReadOnlyList<TableSection> sections, IReadOnlyList<ModelGeneratedReinforcementGroup> groups,
        Func<int, ModelObject?> findObject, IReadOnlyDictionary<int, int> numberingIds,
        IReadOnlyDictionary<int, ReinforcementNumberingRow> numbering, ILookup<int, TableRow> points)
    {
        if (groups.Count == 0) return;
        var activeRelations = sections
            .Where(section => section.Key == RelationRow.TableKey && section.RowSize == RelationRow.ExpectedRowSize)
            .SelectMany(section => section.Rows)
            .Where(row => row.IsActive);
        var docRelations = activeRelations
            .Where(row => Bytes.I32(row.Body.Span, 4) is SourceRelationType or MemberRelationType)
            .Select(row => row.AsRelation()).ToList();
        var bySourceLink = docRelations.Where(row => row.Type == SourceRelationType).ToLookup(row => row.Id2, row => row.Id1);
        var byMemberLink = docRelations.Where(row => row.Type == MemberRelationType).ToLookup(row => row.Id1, row => row.Id2);
        var pourLinks = activeRelations
            .Where(row => Bytes.I32(row.Body.Span, 4) == PourObjectReader.PourMemberRelationType)
            .ToLookup(row => Bytes.I32(row.Body.Span, 8), row => Bytes.I32(row.Body.Span, 12));
        var members = TableRowIndex.Create(sections, GeneratedReinforcementMemberIdentityRow.TableKey,
            GeneratedReinforcementMemberIdentityRow.ExpectedRowSize);
        var bounds = TableRowIndex.Create(sections, 136, 48);

        var groupsBySource = new Dictionary<ModelReinforcement, List<ModelGeneratedReinforcementGroup>>();
        foreach (var group in groups)
        {
            var source = FindSource(bySourceLink[group.Id], findObject);
            group.Source = source;
            if (source != null)
            {
                if (!groupsBySource.TryGetValue(source, out var linked))
                    groupsBySource.Add(source, linked = []);
                linked.Add(group);
            }

            group.StoredBounds = ReadBounds(group, bounds, points);
            var linkedMembers = new List<ModelGeneratedReinforcementMember>();
            var seen = new HashSet<int>();
            foreach (int id in byMemberLink[group.Id])
            {
                if (id <= 0 || !seen.Add(id)) continue;
                var member = TableRowIndex.FindUnique(members, id);
                Guid? guid = member?.AsGeneratedReinforcementMemberIdentity().Guid;
                ReinforcementNumberingRow? number = numberingIds.TryGetValue(id, out int entry) &&
                    numbering.TryGetValue(entry, out var stored) ? stored : null;
                linkedMembers.Add(new ModelGeneratedReinforcementMember(id, guid, number)
                {
                    StoredPourObjectId = FindStoredPourObjectId(pourLinks[id]),
                });
            }
            group.Members = linkedMembers.AsReadOnly();
        }

        foreach (var (source, linked) in groupsBySource)
            source.GeneratedGroups = linked.AsReadOnly();
    }

    private static int? FindStoredPourObjectId(IEnumerable<int> ids)
    {
        int? result = null;
        foreach (int id in ids)
        {
            if (id < 0 || result.HasValue && result.Value != id) return null;
            result = id;
        }
        return result;
    }

    private static ModelReinforcement? FindSource(IEnumerable<int> ids, Func<int, ModelObject?> findObject)
    {
        ModelReinforcement? source = null;
        foreach (int id in ids)
        {
            if (findObject(id) is not ModelReinforcement { Subtype: 9 } candidate) continue;
            if (source != null && source != candidate) return null;
            source = candidate;
        }
        return source;
    }

    private static ReinforcementGroupBounds? ReadBounds(ModelGeneratedReinforcementGroup group,
        ILookup<int, TableRow> bounds, ILookup<int, TableRow> points)
    {
        if (TableRowIndex.FindUnique(bounds, group.Id) is not { } row) return null;
        var body = row.Body.Span;
        if (!Guid.TryParseExact(Encoding.ASCII.GetString(body.Slice(4, 36)), "D", out Guid guid) ||
            guid != group.Guid || Bytes.I32(body, 40) != 0)
            return null;

        const int valuesOffset = 44;
        int id = Bytes.I32(body, valuesOffset);
        if (TableRowIndex.FindUnique(points, id) is not { } block ||
            Bytes.I32(block.Body.Span, ReinforcementPathReader.ComponentCountOffset) != 6 ||
            Bytes.I32(block.Body.Span, ReinforcementPathReader.NextBlockIdOffset) != 0)
            return null;

        var values = ReinforcementPathReader.ReadScalarValues(id, row.Offset + 1 + valuesOffset, points);
        var min = new ModelVector3D(values[0], values[1], values[2]);
        var max = new ModelVector3D(values[3], values[4], values[5]);
        return min.X <= max.X && min.Y <= max.Y && min.Z <= max.Z ? new ReinforcementGroupBounds(min, max) : null;
    }
}
