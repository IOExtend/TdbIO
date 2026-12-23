using System.Globalization;
using IOScene;
using TdbIO.Tests;
using Xunit;

namespace TdbIO.Scene.Tests;

public sealed partial class TdbSceneReaderTests
{
    [Theory]
    [InlineData("ru-RU")]
    [InlineData("sr-Latn-RS")]
    [InlineData("fr-FR")]
    public void Read_WritesIdenticalPartLengthAndSceneJsonAcrossCultures(string cultureName)
    {
        string folder = Directory.CreateTempSubdirectory("tdbio-culture-").FullName;
        string path = Path.Combine(folder, "model.db1");
        var originalCulture = CultureInfo.CurrentCulture;
        try
        {
            File.WriteAllBytes(path, Synthetic.ParametricProfilePartDb1("C", "200*60*3", length: 1234.5));
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            var expected = TdbSceneReader.Read(path).Document;
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
            var actual = TdbSceneReader.Read(path).Document;

            var length = Assert.Single(Assert.Single(actual.PropertySets, set => set.Key == "tekla:part").Properties,
                property => property.Key == "tekla:part:length").Value;
            Assert.Equal("1234.5 mm", length.Text);
            Assert.Equal(1.2345, length.Number!.Value, 12);
            Assert.Equal("m", length.Unit);
            Assert.Equal(Serialize(expected), Serialize(actual));
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
            Directory.Delete(folder, recursive: true);
        }

        static byte[] Serialize(SceneDocument document)
        {
            using var stream = new MemoryStream();
            SceneJson.Write(document, stream);
            return stream.ToArray();
        }
    }
}
