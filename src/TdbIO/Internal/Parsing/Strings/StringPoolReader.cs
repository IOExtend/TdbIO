using System.Globalization;
using System.Runtime.InteropServices;

namespace TdbIO.Internal;

/// <summary>Resolves DB1 string pool links and decodes each complete value.</summary>
internal sealed class StringPoolReader
{
    private readonly IReadOnlyList<TableRow> rows;
    private readonly Dictionary<int, TableRow> chunks;
    private readonly HashSet<int> childIds = [];
    private readonly RowText? text;
    private readonly long? duplicateOffset;
    private readonly HashSet<int>? duplicateIds;

    internal StringPoolReader(IReadOnlyList<TableSection> sections)
    {
        var section = sections.FirstOrDefault(s => s.Key == StringPoolRow.TableKey && s.RowSize == StringPoolRow.ExpectedRowSize);
        text = section?.Text;
        rows = section?.Rows ?? [];
        chunks = new(rows.Count);
        foreach (var row in rows)
        {
            if (!row.IsActive) continue;
            int id = Bytes.I32(row.Body.Span, 0);
            if (!chunks.TryAdd(id, row))
            {
                duplicateOffset ??= row.Offset + 1;
                (duplicateIds ??= []).Add(id);
                // Model reading has historically used the last active row for a repeated ID.
                chunks[id] = row;
            }
            int next = Bytes.I32(row.Body.Span, 4);
            if (next > 0) childIds.Add(next);
        }
    }

    internal Dictionary<int, string> ReadTextValues()
    {
        var values = new Dictionary<int, string>(chunks.Count);
        var visited = new HashSet<int>();
        var chain = new HashSet<int>();
        var buffer = new List<byte>(128);
        foreach (var row in rows)
        {
            if (!row.IsActive) continue;
            int id = Bytes.I32(row.Body.Span, 0);
            if (!childIds.Contains(id) && !(visited.Contains(id) && values.ContainsKey(id)))
                ReadValue(id, row.Offset + 1);
        }
        // Unvisited chunks can contain a cycle without a head.
        foreach (var row in rows)
        {
            if (!row.IsActive) continue;
            int id = Bytes.I32(row.Body.Span, 0);
            if (!visited.Contains(id)) ReadValue(id, row.Offset + 1);
        }
        return values;

        void ReadValue(int id, long sourceOffset)
        {
            Join(id, sourceOffset, buffer, chain, visited);
            values[id] = Decode(id, buffer);
        }
    }

    internal Dictionary<int, string> ReadReferencedTextValues(IReadOnlySet<int> ids)
    {
        var values = new Dictionary<int, string>(ids.Count);
        var chain = new HashSet<int>();
        var buffer = new List<byte>(128);
        foreach (int id in ids)
        {
            if (id <= 0 || !chunks.TryGetValue(id, out var row)) continue;
            Join(id, row.Offset + 1, buffer, chain, visited: null, requireUnique: true);
            values.Add(id, Decode(id, buffer));
        }
        return values;
    }

    internal IReadOnlyList<PoolSaveStamp> ReadSaveStamps()
    {
        if (duplicateOffset is long duplicate)
            throw FormatError.At("duplicate active string pool chunk ID", duplicate);

        var stamps = new List<PoolSaveStamp>();
        var chain = new HashSet<int>();
        var buffer = new List<byte>(128);
        foreach (var row in rows)
        {
            if (!row.IsActive) continue;
            int id = Bytes.I32(row.Body.Span, 0);
            if (id <= 0 || childIds.Contains(id) || !ChunkBytes(row).StartsWith(HiddenText.SavePrefix)) continue;
            Join(id, row.Offset + 1, buffer, chain, visited: null);
            stamps.Add(new PoolSaveStamp(id, row.Offset, HiddenText.ParseStoredStamp(CollectionsMarshal.AsSpan(buffer))));
        }
        return stamps.AsReadOnly();
    }

    private void Join(int id, long sourceOffset, List<byte> buffer, HashSet<int> chain, HashSet<int>? visited,
        bool requireUnique = false)
    {
        buffer.Clear();
        chain.Clear();
        while (id > 0)
        {
            if (!chain.Add(id)) throw FormatError.At($"Cycle detected in string pool chain at id {id}", sourceOffset);
            if (!chunks.TryGetValue(id, out var row))
                throw FormatError.At($"Missing string pool chunk link {id}", sourceOffset);
            if (requireUnique && duplicateIds?.Contains(id) == true)
                throw FormatError.At("duplicate active string pool chunk ID", row.Offset + 1);

            visited?.Add(id);
            buffer.AddRange(ChunkBytes(row));
            id = Bytes.I32(row.Body.Span, 4);
            sourceOffset = row.Offset + 1 + sizeof(int);
        }
    }

    private string Decode(int id, List<byte> buffer)
    {
        try
        {
            return TextDecoding.DecodeUnmarked(CollectionsMarshal.AsSpan(buffer), text?.Encoding, out _, text?.CodePage);
        }
        catch (InvalidDataException e) when (e.Data[FormatError.OffsetKey] is long inner)
        {
            // The offset within the joined bytes does not identify one position in the file.
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"string pool chain {id}: {FormatError.WithoutOffset(e.Message)} at byte {inner} of the joined chunks"),
                e.InnerException ?? e);
        }
    }

    private static ReadOnlySpan<byte> ChunkBytes(TableRow row)
    {
        ReadOnlySpan<byte> bytes = row.Body.Span[16..];
        int nul = bytes.IndexOf((byte)0);
        return nul >= 0 ? bytes[..nul] : bytes;
    }
}
