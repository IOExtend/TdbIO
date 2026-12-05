using TdbIO.Internal;
using Xunit;

namespace TdbIO.Tests;

/// <summary>The drawing table and the drawing-file container against the private vectors. Entries are selected by the
/// keys of their expected values, never by name.</summary>
public partial class VectorTests
{
    [SkippableFact]
    public void DrawingTableVectorDecodesAsExpected()
    {
        foreach (var entry in TableJson.Selected(TestVectors.WithKeys("drawings"), "drawing tables"))
        {
            string name = TestVectors.Name(entry);
            byte[] data = TestVectors.Read(entry);
            var expected = TableJson.Expected(entry);
            var sections = SectionWalker.Walk(data, 0, expected.GetProperty("ordinal").GetInt32(), SectionMode.Db1, null);
            var section = Assert.Single(sections);
            Assert.Equal(expected.GetProperty("K").GetInt32(), section.Key);
            Assert.Equal(expected.GetProperty("row_size").GetInt32(), section.RowSize);
            Assert.Equal(expected.GetProperty("rows").GetInt32(), section.Rows.Count);
            var drawings = section.AsDrawings();
            var rows = expected.GetProperty("drawings").EnumerateArray().ToList();
            Assert.Equal(rows.Count, drawings.Count);
            for (int i = 0; i < rows.Count; i++)
            {
                var e = rows[i];
                string at = $"{name}: drawing {i}";
                Assert.True(e.GetProperty("id").GetInt32() == drawings[i].Id, $"{at}: id");
                Assert.True(e.GetProperty("obj_type").GetInt32() == drawings[i].ObjType, $"{at}: obj_type");
                Assert.Equal(e.GetProperty("mark").GetString(), drawings[i].Mark);
                Assert.True(e.GetProperty("created").GetDouble() == drawings[i].CreatedAt, $"{at}: created");
                Assert.True(e.GetProperty("modified").GetDouble() == drawings[i].ModifiedAt, $"{at}: modified");
                Assert.Equal(e.GetProperty("file_name").GetString(), drawings[i].FileName);
                Assert.Equal(e.GetProperty("type_name").GetString(), drawings[i].TypeName);
                Assert.Equal((e.GetProperty("a").GetInt32(), e.GetProperty("b").GetInt32()),
                    (section.Rows[i].A, section.Rows[i].B));
            }
            Assert.Equal(expected.GetProperty("descriptors").EnumerateArray().Select(x => (uint)x.GetInt32()).ToArray(),
                section.Descriptors.ToArray());
            TestVectors.CheckKeys(entry, ["ordinal", "K", "row_size", "descriptors", "rows", "drawings"], []);
        }
    }

    [SkippableFact]
    public void DgContainerVectorMatchesTheHeader()
    {
        foreach (var entry in TableJson.Selected(TestVectors.WithKeys("list_count", "list"), ".dg containers"))
        {
            string name = TestVectors.Name(entry);
            byte[] data = TestVectors.Read(entry);
            var expected = TableJson.Expected(entry);
            Assert.True(data[6] == expected.GetProperty("type_byte").GetByte(), $"{name}: type byte");
            Assert.Equal(XsteelHeader.DrawingType, data[6]);
            using var stream = new MemoryStream(Synthetic.Gzip(data));
            Assert.Equal(TdbFileKind.Drawing, TdbFile.DetectKind(stream));
            var drawing = Assert.IsType<DrawingDocument>(TdbFile.Open(stream));
            Assert.Equal(expected.GetProperty("version").GetString(), drawing.Version);
            Assert.Equal(expected.GetProperty("list_count").GetInt32() + 1, drawing.HeaderEntryCount);
            Assert.Equal(expected.GetProperty("list").EnumerateArray().Select(x => x.GetUInt32()),
                Enumerable.Range(0, drawing.HeaderEntryCount).Select(drawing.GetHeaderEntryId));

            Assert.Equal(expected.GetProperty("content_start").GetInt32(), drawing.ContentOffset);
            Assert.Equal(data.Length - drawing.ContentOffset, drawing.Content.Length);
            if (expected.TryGetProperty("first_content_hex", out var content))
                Assert.Equal(content.GetString(), Convert.ToHexString(drawing.Content.Span).ToLowerInvariant());
            // Opening the document checks the flag bytes. The manifest also records a word in the raw content.
            TestVectors.CheckKeys(entry,
                ["type_byte", "version", "list_count", "list", "content_start", "first_content_hex"],
                ["flags", "content_word_at_11"]);
        }
    }
}
