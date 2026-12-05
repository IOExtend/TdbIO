using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Xunit;

namespace TdbIO.Tests;

public class LibraryBoundaryTests
{
    [Fact]
    public void TheCoreUsesItsOwnAssemblyAndHasNoPresentationDependencies()
    {
        var core = typeof(TdbFile).Assembly;

        Assert.Equal("TdbIO", core.GetName().Name);
        Assert.DoesNotContain(core.GetReferencedAssemblies(), reference =>
            reference.Name is "TdbIO.Scene" or "TdbIO.Cli" or "IOScene" or "IOViewer" or "Clipper2Lib");
        Assert.DoesNotContain(core.GetCustomAttributes<InternalsVisibleToAttribute>(), friend =>
            new AssemblyName(friend.AssemblyName).Name is "TdbIO.Scene" or "TdbIO.Cli");

        using var input = new MemoryStream(Synthetic.StraightReinforcementDb1(withHook: false));
        var document = Assert.IsType<Db1Document>(TdbFile.Open(input));
        using var json = JsonDocument.Parse(document.ReadModel().ToJson());
        Assert.Single(json.RootElement.GetProperty("reinforcements").EnumerateArray());
    }

    [Fact]
    public void IfcCompatibilityMatchesTheSelectedBuildMode()
    {
        var core = typeof(TeklaModel).Assembly;
        var legacyTypes = new[]
        {
            "TdbIO.TeklaIfcExportOptions",
            "TdbIO.Internal.Export.IfcExporter",
            "TdbIO.Internal.Export.StepWriter",
            "TdbIO.Internal.Export.ProxyProfileDimensions",
        };
        var legacyMethods = typeof(TeklaModel).GetMethods().Where(method => method.Name is "ToIfc" or "WriteIfc");

#if TDBIO_NATIVE_CORE_ONLY
        Assert.All(legacyTypes, name => Assert.Null(core.GetType(name)));
        Assert.Empty(legacyMethods);
#else
        Assert.All(legacyTypes, name => Assert.NotNull(core.GetType(name)));
        Assert.Equal(["ToIfc", "WriteIfc", "WriteIfc"], legacyMethods.Select(method => method.Name).Order());
#endif
    }
}
