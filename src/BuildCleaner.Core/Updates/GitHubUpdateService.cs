using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace BuildCleaner.Core.Updates;

public sealed record UpdateCheckResult(
    bool UpdateAvailable,
    string Status,
    string CurrentVersion,
    string? LatestVersion,
    string? ReleaseName,
    string? ReleaseUrl,
    string? AssetName,
    string? AssetUrl,
    long? AssetSize,
    string? Sha256Url,
    string Message
);

public sealed record UpdateDownloadProgress(
    string Phase,
    long DownloadedBytes,
    long? TotalBytes,
    int Percent,
    string Message
);

public sealed class GitHubUpdateService
{
    public const string DefaultRepository = "aozora-kenzu/Build-Cleaner";

    private readonly HttpClient _httpClient;
    private readonly string _repository;

    public GitHubUpdateService(string repository = DefaultRepository, HttpClient? httpClient = null)
    {
        _repository = repository;
        _httpClient = httpClient ?? CreateDefaultClient();
    }

    private static HttpClient CreateDefaultClient()
    {
        var client = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(25)
        };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("BuildCleaner", "1.0"));
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return client;
    }

    public async Task<UpdateCheckResult> CheckLatestReleaseAsync(
        string currentVersion,
        CancellationToken cancellationToken = default)
    {
        string normalizedCurrent = NormalizeVersionString(currentVersion);
        string endpoint = $"https://api.github.com/repos/{_repository}/releases/latest";

        try
        {
            using HttpResponseMessage resp = await _httpClient.GetAsync(endpoint, cancellationToken);
            if (resp.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                return new UpdateCheckResult(
                    UpdateAvailable: false,
                    Status: "no_releases",
                    CurrentVersion: normalizedCurrent,
                    LatestVersion: null,
                    ReleaseName: null,
                    ReleaseUrl: $"https://github.com/{_repository}/releases",
                    AssetName: null,
                    AssetUrl: null,
                    AssetSize: null,
                    Sha256Url: null,
                    Message: "No releases published yet."
                );
            }

            resp.EnsureSuccessStatusCode();
            string json = await resp.Content.ReadAsStringAsync(cancellationToken);
            using JsonDocument doc = JsonDocument.Parse(json);
            JsonElement root = doc.RootElement;

            string rawTag = root.TryGetProperty("tag_name", out JsonElement tagEl)
                ? (tagEl.GetString() ?? string.Empty)
                : string.Empty;
            string latestNorm = NormalizeVersionString(rawTag);
            string releaseName = root.TryGetProperty("name", out JsonElement nameEl) && !string.IsNullOrWhiteSpace(nameEl.GetString())
                ? nameEl.GetString()!
                : $"Build-Cleaner {rawTag}";
            string releaseUrl = root.TryGetProperty("html_url", out JsonElement urlEl) && !string.IsNullOrWhiteSpace(urlEl.GetString())
                ? urlEl.GetString()!
                : $"https://github.com/{_repository}/releases";

            string? chosenExeName = null;
            string? chosenExeUrl = null;
            long? chosenExeSize = null;
            string? chosenShaUrl = null;

            if (root.TryGetProperty("assets", out JsonElement assetsEl) && assetsEl.ValueKind == JsonValueKind.Array)
            {
                var assets = new List<(string Name, string Url, long? Size)>();
                foreach (JsonElement asset in assetsEl.EnumerateArray())
                {
                    string aName = asset.TryGetProperty("name", out JsonElement n) ? (n.GetString() ?? string.Empty) : string.Empty;
                    string aUrl = asset.TryGetProperty("browser_download_url", out JsonElement u) ? (u.GetString() ?? string.Empty) : string.Empty;
                    long? aSize = asset.TryGetProperty("size", out JsonElement s) && s.ValueKind == JsonValueKind.Number && s.TryGetInt64(out long sz)
                        ? sz
                        : null;
                    if (!string.IsNullOrWhiteSpace(aName) && !string.IsNullOrWhiteSpace(aUrl))
                    {
                        assets.Add((aName, aUrl, aSize));
                    }
                }

                var exeAsset = assets.FirstOrDefault(a =>
                    a.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
                    a.Name.Contains("BuildCleaner", StringComparison.OrdinalIgnoreCase))
                    .Name is not null
                    ? assets.First(a =>
                        a.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
                        a.Name.Contains("BuildCleaner", StringComparison.OrdinalIgnoreCase))
                    : assets.FirstOrDefault(a => a.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase));

                if (!string.IsNullOrEmpty(exeAsset.Name))
                {
                    chosenExeName = exeAsset.Name;
                    chosenExeUrl = exeAsset.Url;
                    chosenExeSize = exeAsset.Size;

                    var shaAsset = assets.FirstOrDefault(a =>
                        string.Equals(a.Name, exeAsset.Name + ".sha256", StringComparison.OrdinalIgnoreCase));
                    if (!string.IsNullOrEmpty(shaAsset.Url))
                    {
                        chosenShaUrl = shaAsset.Url;
                    }
                }
            }

            bool isNewer = CompareSemVer(latestNorm, normalizedCurrent) > 0;
            return new UpdateCheckResult(
                UpdateAvailable: isNewer && !string.IsNullOrEmpty(chosenExeUrl),
                Status: isNewer ? "update_available" : "up_to_date",
                CurrentVersion: normalizedCurrent,
                LatestVersion: latestNorm,
                ReleaseName: releaseName,
                ReleaseUrl: releaseUrl,
                AssetName: chosenExeName,
                AssetUrl: chosenExeUrl,
                AssetSize: chosenExeSize,
                Sha256Url: chosenShaUrl,
                Message: isNewer
                    ? $"Update {latestNorm} is available."
                    : $"Already running latest version ({normalizedCurrent})."
            );
        }
        catch (Exception ex)
        {
            return new UpdateCheckResult(
                UpdateAvailable: false,
                Status: "error",
                CurrentVersion: normalizedCurrent,
                LatestVersion: null,
                ReleaseName: null,
                ReleaseUrl: $"https://github.com/{_repository}/releases",
                AssetName: null,
                AssetUrl: null,
                AssetSize: null,
                Sha256Url: null,
                Message: $"Update check failed: {ex.Message}"
            );
        }
    }

    public async Task<string> DownloadAndVerifyAssetAsync(
        string assetUrl,
        string? sha256Url,
        string destinationExePath,
        IProgress<UpdateDownloadProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        string? dir = Path.GetDirectoryName(destinationExePath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        string tempFile = destinationExePath + ".download";
        try
        {
            using HttpResponseMessage resp = await _httpClient.GetAsync(
                assetUrl,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken);
            resp.EnsureSuccessStatusCode();

            long? totalBytes = resp.Content.Headers.ContentLength;
            long downloaded = 0;

            await using Stream remoteStream = await resp.Content.ReadAsStreamAsync(cancellationToken);
            await using FileStream localStream = new(tempFile, FileMode.Create, FileAccess.Write, FileShare.None);

            byte[] buffer = new byte[65536];
            int read;
            while ((read = await remoteStream.ReadAsync(buffer, cancellationToken)) > 0)
            {
                await localStream.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                downloaded += read;
                int pct = totalBytes is > 0
                    ? Math.Clamp((int)((downloaded * 100) / totalBytes.Value), 0, 100)
                    : 0;
                progress?.Report(new UpdateDownloadProgress(
                    Phase: "downloading",
                    DownloadedBytes: downloaded,
                    TotalBytes: totalBytes,
                    Percent: pct,
                    Message: $"Downloading update... {pct}%"));
            }

            localStream.Flush();
            localStream.Close();

            if (!HasValidX64PeHeaders(tempFile))
            {
                throw new InvalidDataException("Downloaded update is not a valid win-x64 PE executable.");
            }

            if (!string.IsNullOrWhiteSpace(sha256Url))
            {
                progress?.Report(new UpdateDownloadProgress(
                    Phase: "verifying",
                    DownloadedBytes: downloaded,
                    TotalBytes: totalBytes,
                    Percent: 99,
                    Message: "Verifying SHA-256 checksum..."));

                string shaText = await _httpClient.GetStringAsync(sha256Url, cancellationToken);
                string expectedHash = ExtractExpectedSha256(shaText);
                string actualHash = ComputeFileSha256Hex(tempFile);
                if (!string.Equals(expectedHash, actualHash, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException(
                        $"SHA-256 mismatch: expected {expectedHash}, got {actualHash}.");
                }
            }

            File.Move(tempFile, destinationExePath, overwrite: true);
            progress?.Report(new UpdateDownloadProgress(
                Phase: "ready",
                DownloadedBytes: downloaded,
                TotalBytes: totalBytes,
                Percent: 100,
                Message: "Update downloaded and verified."));

            return destinationExePath;
        }
        catch
        {
            if (File.Exists(tempFile))
            {
                try { File.Delete(tempFile); } catch { }
            }
            throw;
        }
    }

    public static string ExtractExpectedSha256(string sha256FileContent)
    {
        if (string.IsNullOrWhiteSpace(sha256FileContent))
        {
            throw new FormatException("Checksum file is empty.");
        }

        string firstToken = sha256FileContent
            .Trim()
            .Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .FirstOrDefault() ?? string.Empty;

        if (firstToken.Length != 64 || !firstToken.All(Uri.IsHexDigit))
        {
            throw new FormatException("Invalid SHA-256 hex digest format.");
        }

        return firstToken.ToLowerInvariant();
    }

    public static string ComputeFileSha256Hex(string filePath)
    {
        using FileStream fs = File.OpenRead(filePath);
        byte[] hash = SHA256.HashData(fs);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    public static bool HasValidX64PeHeaders(string filePath)
    {
        try
        {
            using FileStream stream = File.OpenRead(filePath);
            if (stream.Length < 65_536)
            {
                return false;
            }

            using var reader = new PEReader(stream, PEStreamOptions.LeaveOpen);
            PEHeaders headers = reader.PEHeaders;
            return headers.CoffHeader.Machine == Machine.Amd64
                && headers.CoffHeader.NumberOfSections > 0
                && headers.PEHeader is { Magic: PEMagic.PE32Plus, AddressOfEntryPoint: > 0, SizeOfImage: > 0 };
        }
        catch (Exception ex) when (
            ex is IOException
                or UnauthorizedAccessException
                or BadImageFormatException
                or ArgumentException
                or InvalidOperationException)
        {
            return false;
        }
    }

    public static string NormalizeVersionString(string version)
    {
        string trimmed = (version ?? string.Empty).Trim();
        if (trimmed.StartsWith("v", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = trimmed[1..];
        }
        int dashIdx = trimmed.IndexOf('-');
        if (dashIdx >= 0)
        {
            trimmed = trimmed[..dashIdx];
        }
        return string.IsNullOrWhiteSpace(trimmed) ? "0.0.0" : trimmed;
    }

    public static int CompareSemVer(string left, string right)
    {
        int[] a = ParseVersionParts(left);
        int[] b = ParseVersionParts(right);
        int len = Math.Max(a.Length, b.Length);
        for (int i = 0; i < len; i++)
        {
            int va = i < a.Length ? a[i] : 0;
            int vb = i < b.Length ? b[i] : 0;
            if (va != vb)
            {
                return va.CompareTo(vb);
            }
        }
        return 0;
    }

    private static int[] ParseVersionParts(string ver)
    {
        string norm = NormalizeVersionString(ver);
        return norm.Split('.', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => int.TryParse(p, out int n) ? n : 0)
            .ToArray();
    }
}
