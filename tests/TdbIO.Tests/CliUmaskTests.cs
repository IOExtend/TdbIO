using System.Runtime.InteropServices;
using TdbIO.CommandLine;
using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

/// <summary>For tests that change the umask. It belongs to the whole process, so no other test runs beside them.</summary>
[CollectionDefinition(nameof(ProcessUmask), DisableParallelization = true)]
public sealed class ProcessUmask
{
}

/// <summary>The <c>tdbio</c> command line under a umask that restricts what it creates.</summary>
[Collection(nameof(ProcessUmask))]
public sealed class CliUmaskTests
{
    [DllImport("libc", EntryPoint = "umask")]
    private static extern int SetUmask(int mask);

    [Fact]
    public void Export_WritesTheFileUnderAUmaskThatClosesNewFoldersToTheirOwner()
    {
        if (OperatingSystem.IsWindows()) return; // Windows has no umask.
        string root = Directory.CreateTempSubdirectory("tdbio-umask-").FullName;
        try
        {
            string input = Path.Combine(root, "header.db1");
            File.WriteAllBytes(input, Gzip(Db1TablesPayload(Db1Section(null, 4, [1], (0x04, Counting(4), 1, 2)))));
            string folder = Directory.CreateDirectory(Path.Combine(root, "out")).FullName;
            string output = Path.Combine(folder, "building.ifc");
            var stderr = new StringWriter();

            int previous = SetUmask(Convert.ToInt32("177", 8));
            int exit;
            try
            {
                exit = Cli.Run(["export", input, output], new StringWriter(), stderr);
            }
            finally
            {
                SetUmask(previous);
            }

            Assert.True(exit == Cli.ExitOk, stderr.ToString());
            Assert.Equal(output, Assert.Single(Directory.GetFileSystemEntries(folder)));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
