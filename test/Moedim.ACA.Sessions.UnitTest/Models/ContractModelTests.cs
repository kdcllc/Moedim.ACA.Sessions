using Moedim.ACA.Sessions.Models;
using Moedim.ACA.Sessions.Options;

namespace Moedim.ACA.Sessions.UnitTest.Models;

public class ContractModelTests
{
    [Fact]
    public void Code_IsSanitizedRegardlessOfInitializerOrder()
    {
        const string raw = "```python\nprint(1)\n```";
        var codeFirst = new CodeExecutionRequest { SessionId = "session1", Code = raw, SanitizeInput = false };
        var flagFirst = new CodeExecutionRequest { SessionId = "session1", SanitizeInput = false, Code = raw };
        var sanitized = new CodeExecutionRequest { SessionId = "session1", Code = raw };

        Assert.Equal(raw, codeFirst.Code);
        Assert.Equal(raw, flagFirst.Code);
        Assert.Equal("print(1)", sanitized.Code);
    }

    [Theory]
    [InlineData("Succeeded", true)]
    [InlineData("failed", true)]
    [InlineData("CANCELED", true)]
    [InlineData("Running", false)]
    [InlineData("NotStarted", false)]
    [InlineData(null, false)]
    public void IsTerminal_ChecksFinalStatus(string? status, bool expected)
        => Assert.Equal(expected, CodeExecutionStatus.IsTerminal(status));

    [Theory]
    [InlineData("Directory", true)]
    [InlineData("directory", true)]
    [InlineData("File", false)]
    public void IsDirectory_IgnoresCase(string type, bool expected)
    {
        var metadata = new RemoteFileMetadata { Name = "n", Type = type, LastModifiedAt = DateTimeOffset.UtcNow };

        Assert.Equal(expected, metadata.IsDirectory);
    }

    [Theory]
    [InlineData(null, "/mnt/data/n")]
    [InlineData("/", "/mnt/data/n")]
    [InlineData("/a/b/", "/mnt/data/a/b/n")]
    public void FullPath_CombinesDirectoryAndName(string? directory, string expected)
    {
        var metadata = new RemoteFileMetadata { Name = "n", Type = "File", Directory = directory, LastModifiedAt = DateTimeOffset.UtcNow };

        Assert.Equal(expected, metadata.FullPath);
    }

    [Fact]
    public void Options_HaveContractDefaults()
    {
        var http = new SessionsHttpClientOptions();

        Assert.Equal("2025-10-02-preview", http.ApiVersion);
        Assert.Equal(["https://dynamicsessions.io/.default"], http.Scopes);
        Assert.True(http.ValidateIdentifiers);
        Assert.Equal(5, new AzureTokenProviderOptions().RefreshBeforeMinutes);
    }
}
