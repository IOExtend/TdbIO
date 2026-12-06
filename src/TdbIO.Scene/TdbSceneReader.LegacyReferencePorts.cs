using System.Globalization;
using IOScene;

namespace TdbIO.Scene;

public static partial class TdbSceneReader
{
    private static void AddLegacyPortRelations(SceneDocument scene, Dictionary<uint, int> objectIndices,
        IEnumerable<LegacyReferencePortRelation> relations)
    {
        const string key = "tekla:reference-port";
        var sets = new Dictionary<long, ScenePropertySet>();
        foreach (var relation in relations)
        {
            var from = scene.Elements[objectIndices[relation.FromObjectId] + 1];
            var to = scene.Elements[objectIndices[relation.ToObjectId] + 1];
            if (relation.Kind == LegacyReferencePortRelationKind.ElementAttachment)
                Add(to, from, relation.Id, "element", "Owning element IFC GlobalId");
            else
            {
                Add(from, to, relation.Id, "related-port", "Related port IFC GlobalId");
                Add(to, from, relation.Id, "relating-port", "Relating port IFC GlobalId");
            }
        }

        void Add(SceneElement port, SceneElement peer, uint relationId, string role, string name)
        {
            if (peer.IfcGuid is not string guid) return;
            if (!sets.TryGetValue(port.Id, out var set))
            {
                set = new ScenePropertySet { Id = scene.PropertySets.Count + 1, Key = key, Name = "IFC port relationships" };
                scene.PropertySets.Add(set);
                port.PropertySetIds.Add(set.Id);
                sets.Add(port.Id, set);
            }
            set.Properties.Add(new SceneProperty
            {
                Name = name,
                Key = string.Create(CultureInfo.InvariantCulture, $"{key}:{role}:{relationId}"),
                Value = SceneValue.FromText(guid),
            });
        }
    }
}
