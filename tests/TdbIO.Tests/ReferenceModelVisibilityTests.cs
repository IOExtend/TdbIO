using System.Text;
using Xunit;

namespace TdbIO.Tests;

public sealed class ReferenceModelVisibilityTests
{
    private static readonly Guid Visible = new("d1791dcb-7342-4e97-ab0c-978524bcef3b");
    private static readonly Guid Hidden = new("effa88dc-e7df-4581-8aaa-ceda1bb47b0a");

    [Fact]
    public void ReadsVisibleGuidsAndIgnoresOtherSettings()
    {
        var input = Encoding.UTF8.GetBytes($"\uFEFFREFE\t{Visible:D}\t1\r\nDIMS 0\r\nREFER ignored\nREFE {Hidden:D} 0");
        var visible = ReferenceModelVisibility.ReadVisibleGuids(input);

        Assert.Equal(Visible, Assert.Single(visible));
        Assert.DoesNotContain(Hidden, visible);
    }

    [Fact]
    public void EmptyAndUnrelatedSettingsContainNoVisibleGuids()
    {
        Assert.Empty(ReferenceModelVisibility.ReadVisibleGuids([]));
        Assert.Empty(ReferenceModelVisibility.ReadVisibleGuids("PHAS 1\r\n"u8));
        Assert.Empty(ReferenceModelVisibility.ReadVisibleGuids("PHAS not-a-number\nPHAS 1"u8));
    }

    [Theory]
    [InlineData("REFE")]
    [InlineData("REFE invalid 1")]
    [InlineData("REFE d1791dcb-7342-4e97-ab0c-978524bcef3b1")]
    [InlineData("REFE d1791dcb-7342-4e97-ab0c-978524bcef3b 2")]
    [InlineData("REFE d1791dcb-7342-4e97-ab0c-978524bcef3b 1 extra")]
    public void InvalidRecordsReportTheirByteOffsetAndLine(string record)
    {
        const string header = "\uFEFFPHAS 1\r\n";
        var input = Encoding.UTF8.GetBytes(header + record);
        var error = Assert.Throws<InvalidDataException>(() => ReferenceModelVisibility.ReadVisibleGuids(input));

        Assert.Equal((long)Encoding.UTF8.GetByteCount(header), error.Data["Offset"]);
        Assert.EndsWith("line 2", error.Message);
    }

    [Fact]
    public void RepeatedGuidReportsTheSecondRecord()
    {
        string first = $"REFE {Visible:D} 1\n";
        var input = Encoding.ASCII.GetBytes(first + $"REFE {Visible:D} 0\n");
        var error = Assert.Throws<InvalidDataException>(() => ReferenceModelVisibility.ReadVisibleGuids(input));

        Assert.Equal((long)first.Length, error.Data["Offset"]);
        Assert.EndsWith("line 2", error.Message);
    }
}
