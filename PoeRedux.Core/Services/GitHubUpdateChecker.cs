using System.Text.Json;
using System.Text.Json.Serialization;
using System.Reflection;

namespace PoeRedux.Services;

public static partial class GitHubUpdateChecker
{
    private const string GitHubApiUrl = "https://api.github.com/repos/{0}/{1}/releases/latest";

    /// <summary>The project whose releases this app offers and installs. A copy of the app with other changes must name its own.</summary>
    public const string Owner = "runninghorseq", Repository = "FugaPoeRedux";

    // The program is about 23 MB.
    private const long MaxSize = 200 * 1024 * 1024;

    internal static HttpClient Http => _httpClient;

    private static readonly HttpClient _httpClient = new()
    {
        DefaultRequestHeaders = 
        {
            { "User-Agent", "PoeRedux" }
        }
    };

    public record UpdateInfo(bool IsUpdateAvailable, string? LatestVersion, string? CurrentVersion, string? DownloadUrl, UpdateFile? File = null, Phrase? Notes = null);

    [JsonSerializable(typeof(GitHubRelease))]
    private sealed partial class ReleaseJson : JsonSerializerContext;

    private class GitHubRelease
    {
        [JsonPropertyName("tag_name")]
        public string TagName { get; set; } = string.Empty;

        [JsonPropertyName("html_url")]
        public string HtmlUrl { get; set; } = string.Empty;

        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;

        [JsonPropertyName("prerelease")]
        public bool PreRelease { get; set; }

        [JsonPropertyName("body")]
        public string? Body { get; set; }

        [JsonPropertyName("assets")]
        public List<GitHubAsset>? Assets { get; set; }
    }

    private sealed class GitHubAsset
    {
        [JsonPropertyName("name")]
        public string? Name { get; set; }

        [JsonPropertyName("size")]
        public long Size { get; set; }

        [JsonPropertyName("digest")]
        public string? Digest { get; set; }

        [JsonPropertyName("browser_download_url")]
        public string? Url { get; set; }
    }

    /// <summary>
    /// Checks if a newer version is available on GitHub
    /// </summary>
    /// <param name="owner">GitHub repository owner</param>
    /// <param name="repo">GitHub repository name</param>
    /// <returns>UpdateInfo with details about available update</returns>
    public static async Task<UpdateInfo?> CheckForUpdatesAsync(string owner, string repo)
    {
        try
        {
            var apiUrl = string.Format(GitHubApiUrl, owner, repo);

            // The client's own limit is for a download. A player who asked waits for this.
            using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            using var response = await _httpClient.GetAsync(apiUrl, stop.Token);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            return Read(await response.Content.ReadAsStringAsync(stop.Token), GetCurrentVersion(), owner, repo);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>What GitHub's answer means for a program of version <paramref name="currentVersion"/>, or null when it cannot be read.</summary>
    internal static UpdateInfo? Read(string json, string currentVersion, string owner, string repo)
    {
        try
        {
            var release = JsonSerializer.Deserialize(json, ReleaseJson.Default.GitHubRelease);

            if (release == null || release.PreRelease)
            {
                return null;
            }

            var latestVersion = ParseVersion(release.TagName);
            var current = ParseVersion(currentVersion);

            if (latestVersion > current)
            {
                return new UpdateInfo(
                    IsUpdateAvailable: true,
                    LatestVersion: release.TagName,
                    CurrentVersion: currentVersion,
                    DownloadUrl: release.HtmlUrl,
                    File: FileOf(release, owner, repo),
                    Notes: ReleaseNotes.Of(release.Body) is { } notes ? Phrase.Raw(notes) : null
                );
            }

            return new UpdateInfo(
                IsUpdateAvailable: false,
                LatestVersion: release.TagName,
                CurrentVersion: currentVersion,
                DownloadUrl: null
            );
        }
        catch
        {
            return null;
        }
    }

    // The program of the release, or null when it is not exactly as scripts/build-release.sh makes it: then only the page is offered.
    private static UpdateFile? FileOf(GitHubRelease release, string owner, string repo)
    {
        const string sha256 = "sha256:";
        var name = $"PoeRedux-{release.TagName}-win-x64.exe";
        if (release.Assets?.Find(a => a.Name == name) is not { Url: { } url, Digest: { } digest, Size: > 0 and <= MaxSize } asset
            || url != $"https://github.com/{owner}/{repo}/releases/download/{release.TagName}/{name}"
            || !digest.StartsWith(sha256, StringComparison.Ordinal))
            return null;
        var hash = digest[sha256.Length..].ToUpperInvariant();
        return hash.Length == 64 && hash.All(char.IsAsciiHexDigit) ? new UpdateFile(url, asset.Size, hash) : null;
    }

    /// <summary>The app's version, such as "v1.2.4".</summary>
    public static string GetCurrentVersion()
    {
        // The app's version, not this library's: the library is built without one.
        var assembly = Assembly.GetEntryAssembly() ?? Assembly.GetExecutingAssembly();
        var version = assembly.GetName().Version;
        return version != null ? $"v{version.Major}.{version.Minor}.{version.Build}" : "v1.0.0";
    }

    private static Version ParseVersion(string versionString)
    {
        var cleanVersion = versionString.TrimStart('v', 'V');
        
        if (Version.TryParse(cleanVersion, out var version))
        {
            return version;
        }

        return new Version(0, 0, 0);
    }
}
