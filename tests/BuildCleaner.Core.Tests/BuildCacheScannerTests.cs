using System.IO;
using BuildCleaner.Core.Formatting;
using BuildCleaner.Core.Models;
using BuildCleaner.Core.Scanning;
using BuildCleaner.Core.Security;
using BuildCleaner.Core.Storage;
using BuildCleaner.Core.Updates;
using Xunit;

namespace BuildCleaner.Core.Tests;

public sealed class BuildCacheScannerTests : IDisposable
{
    private readonly string _tempRoot;

    public BuildCacheScannerTests()
    {
        _tempRoot = Path.Combine(
            Path.GetTempPath(),
            "build_cleaner_dotnet_tests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempRoot);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempRoot))
            {
                Directory.Delete(_tempRoot, recursive: true);
            }
        }
        catch
        {
            // Ignore cleanup errors in test teardown
        }
    }

    [Fact]
    public void ScanAndDelete_RejectsUnscannedAndProtectedTargets_AndDeletesAuthorizedTarget()
    {
        string ws = Path.Combine(_tempRoot, "workspace");
        string proj = Path.Combine(ws, "demo_rust");
        string targetDir = Path.Combine(proj, "target");
        string srcDir = Path.Combine(proj, "src");
        string gitDir = Path.Combine(proj, ".git");

        Directory.CreateDirectory(targetDir);
        Directory.CreateDirectory(srcDir);
        Directory.CreateDirectory(gitDir);

        File.WriteAllText(Path.Combine(proj, "Cargo.toml"), "[package]\nname = \"demo\"\n");
        File.WriteAllBytes(Path.Combine(targetDir, "artifact.bin"), new byte[1024]);
        File.WriteAllText(Path.Combine(srcDir, "main.rs"), "fn main() {}");
        File.WriteAllText(Path.Combine(gitDir, "HEAD"), "ref: refs/heads/main\n");

        var registry = new ScanRegistry();
        var scanner = new BuildCacheScanner(registry);

        ScanReport report = scanner.ScanRoots([ws], includeNodeModules: false);
        Assert.Single(report.Items);
        Assert.Equal(CacheCategory.RustTauri, report.Items[0].Category);
        Assert.Equal(1024, report.Items[0].SizeBytes);

        // Unauthorized targets (src, .git, traversal) must be refused
        DeleteReport badReport = scanner.DeleteItems(
            [
                new DeleteTarget(srcDir, 100),
                new DeleteTarget(gitDir, 100),
                new DeleteTarget(Path.Combine(targetDir, "..", "src"), 100)
            ],
            useRecycleBin: false);

        Assert.Equal(0, badReport.DeletedCount);
        Assert.Equal(3, badReport.Failed.Count);
        Assert.True(Directory.Exists(srcDir));
        Assert.True(Directory.Exists(gitDir));

        // Authorized scan item succeeds and uses backend-recorded byte size
        DeleteReport okReport = scanner.DeleteItems(
            [new DeleteTarget(report.Items[0].FullPath, 999_999)],
            useRecycleBin: false);

        Assert.Equal(1, okReport.DeletedCount);
        Assert.Empty(okReport.Failed);
        Assert.Equal(1024, okReport.FreedBytes);
        Assert.False(Directory.Exists(targetDir));
    }

    [Fact]
    public void PartialScan_PreservesOtherWorkspaceRegistryEntries()
    {
        string ws1 = Path.Combine(_tempRoot, "ws1");
        string ws2 = Path.Combine(_tempRoot, "ws2");
        string t1 = Path.Combine(ws1, "app1", "target");
        string t2 = Path.Combine(ws2, "app2", "target");

        Directory.CreateDirectory(t1);
        Directory.CreateDirectory(t2);
        File.WriteAllText(Path.Combine(ws1, "app1", "Cargo.toml"), "[package]\n");
        File.WriteAllText(Path.Combine(ws2, "app2", "Cargo.toml"), "[package]\n");
        File.WriteAllBytes(Path.Combine(t1, "a.bin"), new byte[16]);
        File.WriteAllBytes(Path.Combine(t2, "b.bin"), new byte[32]);

        var registry = new ScanRegistry();
        var scanner = new BuildCacheScanner(registry);

        ScanReport full = scanner.ScanRoots([ws1, ws2], includeNodeModules: false);
        Assert.Equal(2, full.Items.Count);

        ScanReport partial = scanner.ScanRoots([ws1], includeNodeModules: false);
        Assert.Single(partial.Items);

        DeleteReport delWs2 = scanner.DeleteItems(
            [new DeleteTarget(t2, 0)],
            useRecycleBin: false);
        Assert.Equal(1, delWs2.DeletedCount);
        Assert.Empty(delWs2.Failed);
        Assert.False(Directory.Exists(t2));
        Assert.True(Directory.Exists(t1));
    }

    [Fact]
    public void FormatHelper_FormatsTerabytesWithTbUnit_AndPortableStoragePersistsInDataDir()
    {
        long twoTib = 2L * 1024L * 1024L * 1024L * 1024L;
        Assert.Equal("2.00 TB", FormatHelper.FormatBytes(twoTib));

        var storage = new PortableStorage(_tempRoot);
        Assert.Equal(Path.Combine(_tempRoot, "data"), storage.DataDirectory);

        var winState = new WindowState { Width = 1400, Height = 850, Maximized = true };
        storage.SaveWindowState(winState);
        WindowState loaded = storage.LoadWindowState();
        Assert.Equal(1400, loaded.Width);
        Assert.Equal(850, loaded.Height);
        Assert.True(loaded.Maximized);

        string secret = "ghp_ExampleSecretTokenValue123456";
        string redacted = SecretVault.RedactSecrets($"Authorization: bearer {secret}");
        Assert.DoesNotContain(secret, redacted);
    }

    [Fact]
    public void GitHubUpdateService_ParsesAndComparesSemVer_AndValidatesSha256()
    {
        Assert.True(GitHubUpdateService.CompareSemVer("1.1.0", "1.0.0") > 0);
        Assert.Equal(0, GitHubUpdateService.CompareSemVer("v1.0.0", "1.0.0"));
        Assert.True(GitHubUpdateService.CompareSemVer("1.0.0", "1.0.1") < 0);

        string sampleHex = new string('a', 64);
        string parsed = GitHubUpdateService.ExtractExpectedSha256($"{sampleHex.ToUpperInvariant()}  BuildCleaner.exe\n");
        Assert.Equal(sampleHex, parsed);
    }

    [Fact]
    public void GitHubUpdateService_RejectsFakePeWithOnlyMzHeader()
    {
        string fakeExe = Path.Combine(_tempRoot, "fake.exe");
        byte[] content = new byte[65_536];
        content[0] = (byte)'M';
        content[1] = (byte)'Z';
        File.WriteAllBytes(fakeExe, content);

        Assert.False(GitHubUpdateService.HasValidX64PeHeaders(fakeExe));
    }

    [Fact]
    public void SecretVault_RedactsStandaloneGitHubPersonalAccessToken()
    {
        const string token = "ghp_ExampleSecretTokenValue123456";

        string redacted = SecretVault.RedactSecrets(token);

        Assert.Equal("***", redacted);
    }
}
