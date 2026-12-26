using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Unplug;

/// <summary>A release that is newer than the running one. The installer is null when there is none that can be verified.</summary>
public sealed record AppUpdate(string Version, Uri ReleasePage, ReleaseAsset? Installer);

/// <summary>A file attached to a release, with the SHA-256 hash GitHub reports for it (lowercase hex).</summary>
public sealed record ReleaseAsset(string Name, Uri DownloadUrl, string Sha256);

/// <summary>Compares release versions like 1.2.3, v1.2.3 or 1.2.3-rc.1+build.</summary>
public static class ReleaseVersion
{
    /// <summary>
    /// A release is newer than its own pre-releases. A pre-release is never offered over the same numbers, and a version
    /// that cannot be read is not newer.
    /// </summary>
    public static bool IsNewer(string candidate, string current) =>
        TryParse(candidate, out var next, out bool nextIsPreRelease) && TryParse(current, out var now, out bool nowIsPreRelease)
        && (next > now || (next == now && nowIsPreRelease && !nextIsPreRelease));

    /// <summary>Without a leading v and without build metadata.</summary>
    public static string Clean(string version) => version.Trim().TrimStart('v', 'V').Split('+')[0];

    static bool TryParse(string text, out Version version, out bool isPreRelease)
    {
        var parts = Clean(text).Split('-', 2);
        isPreRelease = parts.Length > 1;
        bool ok = Version.TryParse(parts[0], out var parsed);
        version = ok ? new Version(parsed!.Major, parsed.Minor, Math.Max(parsed.Build, 0)) : new Version();
        return ok;
    }
}

/// <summary>
/// Looks for a newer release on GitHub and downloads its installer. Only stable releases count, and an installer is
/// offered only when GitHub reports its SHA-256 hash, which the download is checked against.
/// </summary>
public sealed class UpdateChecker(HttpClient http)
{
    public static readonly Uri LatestRelease = new("https://api.github.com/repos/ceyhunkeklik/unplug/releases/latest");

    /// <summary>Returns the latest release when it is newer, otherwise null.</summary>
    /// <param name="currentVersion">The running version.</param>
    /// <param name="runtimeId">The installer to pick: win-x64 or win-arm64.</param>
    /// <param name="stop">Cancels the request.</param>
    /// <exception cref="HttpRequestException">GitHub could not be reached or answered with an error.</exception>
    /// <exception cref="InvalidDataException">GitHub's answer could not be read.</exception>
    public async Task<AppUpdate?> CheckAsync(string currentVersion, string runtimeId, CancellationToken stop)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, LatestRelease);
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        request.Headers.Add("X-GitHub-Api-Version", "2022-11-28");
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("Unplug", ReleaseVersion.Clean(currentVersion)));

        using var response = await http.SendAsync(request, stop).ConfigureAwait(false);
        // No stable release has been published yet.
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();

        GitHubRelease? release;
        try { release = JsonSerializer.Deserialize(await response.Content.ReadAsStringAsync(stop).ConfigureAwait(false), GitHubJson.Default.GitHubRelease); }
        catch (JsonException e) { throw new InvalidDataException("GitHub's release could not be read.", e); }
        if (release?.TagName is not { } tag || !IsGitHubPage(release.HtmlUrl, out var page)) throw new InvalidDataException("GitHub's release has no version or page.");

        if (release.Draft || release.PreRelease || !ReleaseVersion.IsNewer(tag, currentVersion)) return null;
        return new AppUpdate(ReleaseVersion.Clean(tag), page, FindInstaller(release.Assets, runtimeId));
    }

    /// <exception cref="InvalidDataException">The download does not match the hash GitHub reported.</exception>
    public async Task DownloadAsync(ReleaseAsset asset, Stream destination, CancellationToken stop)
    {
        using var response = await http.GetAsync(asset.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, stop).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await using var source = await response.Content.ReadAsStreamAsync(stop).ConfigureAwait(false);
        var buffer = new byte[81920];
        int read;
        while ((read = await source.ReadAsync(buffer, stop).ConfigureAwait(false)) > 0)
        {
            hash.AppendData(buffer, 0, read);
            await destination.WriteAsync(buffer.AsMemory(0, read), stop).ConfigureAwait(false);
        }
        var actual = Convert.ToHexStringLower(hash.GetHashAndReset());
        if (actual != asset.Sha256) throw new InvalidDataException($"{asset.Name} has SHA-256 {actual}, but GitHub reported {asset.Sha256}.");
    }

    static ReleaseAsset? FindInstaller(List<GitHubAsset>? assets, string runtimeId)
    {
        const string sha256 = "sha256:";
        foreach (var asset in assets ?? [])
            if (asset.Name is { } name && name.EndsWith($"-{runtimeId}-setup.msi", StringComparison.OrdinalIgnoreCase)
                && IsGitHubPage(asset.DownloadUrl, out var url)
                && asset.Digest is { } digest && digest.StartsWith(sha256, StringComparison.OrdinalIgnoreCase)
                && digest.Length == sha256.Length + 64 && digest[sha256.Length..].All(char.IsAsciiHexDigit))
                return new ReleaseAsset(name, url, digest[sha256.Length..].ToLowerInvariant());
        return null;
    }

    /// <summary>Only https links on github.com are followed or opened.</summary>
    static bool IsGitHubPage(string? text, [NotNullWhen(true)] out Uri? url) =>
        Uri.TryCreate(text, UriKind.Absolute, out url) && url.Scheme == Uri.UriSchemeHttps && url.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase);
}

sealed record GitHubRelease(
    [property: JsonPropertyName("tag_name")] string? TagName,
    [property: JsonPropertyName("html_url")] string? HtmlUrl,
    [property: JsonPropertyName("draft")] bool Draft,
    [property: JsonPropertyName("prerelease")] bool PreRelease,
    [property: JsonPropertyName("assets")] List<GitHubAsset>? Assets);

sealed record GitHubAsset(
    [property: JsonPropertyName("name")] string? Name,
    [property: JsonPropertyName("browser_download_url")] string? DownloadUrl,
    [property: JsonPropertyName("digest")] string? Digest);

[JsonSerializable(typeof(GitHubRelease))]
sealed partial class GitHubJson : JsonSerializerContext;
