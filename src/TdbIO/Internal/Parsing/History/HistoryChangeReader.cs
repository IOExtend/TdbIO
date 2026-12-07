namespace TdbIO.Internal;

/// <summary>Reads the history tables whose schema and model identifiers have been confirmed.</summary>
internal static class HistoryChangeReader
{
    private static readonly Dictionary<string, string> Schema = new(StringComparer.OrdinalIgnoreCase)
    {
        ["revision"] = Normalize("""
            CREATE TABLE revision(id integer primary key autoincrement, code varchar(80), comment varchar(255),
                user_id integer, time integer, committed integer(1), revision_hash blob, packet_number int,
                foreign key(user_id) references user(id))
            """),
        ["model_item"] = Normalize("""
            CREATE TABLE model_item(id integer primary key, category integer default 0, identifier blob not null,
                type integer, owner_id integer, creation_time_guid blob, foreign key(owner_id) references user(id))
            """),
        ["model_item_revision"] = Normalize("""
            CREATE TABLE model_item_revision(revision_id integer not null references revision(id),
                item_id integer not null references model_item(id), action integer, action_time_guid blob,
                version_data blob, primary key(revision_id, item_id))
            """),
    };

    private static string Normalize(string sql) => string.Concat(sql.Where(c => !char.IsWhiteSpace(c)));

    internal static HistoryChanges Read(byte[] file)
    {
        var database = new SqliteTableReader(file);
        var roots = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase);
        database.ReadRows(1, (_, payload, offset) =>
        {
            var row = new SqliteRecord(payload, offset);
            if (row.ReadText() != "table") return;
            string name = row.ReadText();
            if (!Schema.TryGetValue(name, out string? declaration)) return;
            string tableName = row.ReadText();
            long root = row.ReadRequiredInteger();
            string sql = row.ReadText();
            row.End();
            if (!name.Equals(tableName, StringComparison.OrdinalIgnoreCase)
                || !declaration.Equals(Normalize(sql), StringComparison.OrdinalIgnoreCase)
                || root <= 1 || root > uint.MaxValue || !roots.TryAdd(name, (uint)root))
                throw FormatError.At($"unsupported SQLite declaration for history table '{name}'", offset);
        });
        foreach (string table in Schema.Keys)
        {
            if (!roots.ContainsKey(table)) throw FormatError.At($"missing history table '{table}'", 0);
        }

        var revisions = new List<HistoryRevision>();
        var revisionIds = new HashSet<long>();
        database.ReadRows(roots["revision"], (id, payload, offset) =>
        {
            var row = new SqliteRecord(payload, offset);
            row.RequireNull();
            row.Skip(); // code
            row.Skip(); // comment
            long? userId = row.ReadInteger();
            long? time = row.ReadInteger();
            bool? committed = row.ReadInteger() switch
            {
                null => null,
                0 => false,
                1 => true,
                _ => throw FormatError.At("invalid history commit flag", offset),
            };
            row.Skip(); // revision_hash
            row.Skip(); // packet_number
            row.End();
            revisionIds.Add(id);
            revisions.Add(new HistoryRevision(id, time, committed) { UserId = userId });
        });

        var items = new Dictionary<long, (Guid Guid, long? Type, long? OwnerId, Guid? CreationTimeGuid)>();
        database.ReadRows(roots["model_item"], (id, payload, offset) =>
        {
            var row = new SqliteRecord(payload, offset);
            row.RequireNull();
            row.Skip(); // category
            Guid guid = row.ReadRequiredGuid(bigEndian: true);
            long? type = row.ReadInteger();
            long? ownerId = row.ReadInteger();
            Guid? creationTimeGuid = row.ReadGuid(bigEndian: false);
            row.End();
            items.Add(id, (guid, type, ownerId, creationTimeGuid));
        });

        var actions = new List<HistoryObjectAction>();
        database.ReadRows(roots["model_item_revision"], (_, payload, offset) =>
        {
            var row = new SqliteRecord(payload, offset);
            long revisionId = row.ReadRequiredInteger();
            long itemId = row.ReadRequiredInteger();
            long? code = row.ReadInteger();
            Guid? actionTimeGuid = row.ReadGuid(bigEndian: false);
            row.Skip(); // version_data
            row.End();
            if (!revisionIds.Contains(revisionId) || !items.TryGetValue(itemId, out var item))
                throw FormatError.At("history action refers to a missing revision or item", offset);
            actions.Add(new HistoryObjectAction(revisionId, itemId, item.Guid, item.Type, code)
            {
                OwnerId = item.OwnerId,
                CreationTimeGuid = item.CreationTimeGuid,
                ActionTimeGuid = actionTimeGuid,
            });
        });

        return new HistoryChanges(revisions, actions);
    }
}
