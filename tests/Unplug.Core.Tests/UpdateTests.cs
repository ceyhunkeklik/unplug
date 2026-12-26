using System.Net;
using System.Security.Cryptography;
using System.Text;
using Unplug;
using Xunit;

public class UpdateTests
{
    static readonly byte[] s_msi = Encoding.ASCII.GetBytes("pretend installer");
    static readonly string s_hash = Convert.ToHexStringLower(SHA256.HashData(s_msi));
    static readonly ReleaseAsset s_asset = new("setup.msi", new Uri("https://github.com/x/x64.msi"), s_hash);

    static string Release(string tag, bool prerelease = false, string? digest = null, string page = "https://github.com/ceyhunkeklik/unplug/releases/tag/v1.2.0") => $$"""
        {
          "tag_name": "{{tag}}", "html_url": "{{page}}", "draft": false, "prerelease": {{(prerelease ? "true" : "false")}},
          "assets": [
            { "name": "Unplug-1.2.0-win-x64-portable.zip", "browser_download_url": "https://github.com/x/zip", "digest": "sha256:{{s_hash}}" },
            { "name": "Unplug-1.2.0-win-arm64-setup.msi", "browser_download_url": "https://github.com/x/arm64.msi", "digest": "sha256:{{s_hash}}" },
            { "name": "Unplug-1.2.0-win-x64-setup.msi", "browser_download_url": "https://github.com/x/x64.msi", "digest": {{digest ?? $"\"sha256:{s_hash.ToUpperInvariant()}\""}} }
          ]
        }
        """;

    static FakeGitHub Answer(string text) => new(HttpStatusCode.OK, Encoding.UTF8.GetBytes(text));
    static Task<AppUpdate?> Check(FakeGitHub github, string current = "1.1.0", string rid = "win-x64") =>
        new UpdateChecker(new HttpClient(github)).CheckAsync(current, rid, CancellationToken.None);

    [Theory]
    [InlineData("1.2.0", "1.1.9", true), InlineData("v1.10.0", "1.9.0", true), InlineData("1.1", "1.0.0", true)]
    [InlineData("1.0.0", "1.0.0-rc.1", true), InlineData("1.0.0", "1.0.0-rc.1+abc", true)]
    [InlineData("1.0.0", "1.0.0", false), InlineData("1.0.0", "1.0.0+abc", false), InlineData("0.9.0", "1.0.0", false)]
    [InlineData("1.0.0-rc.2", "1.0.0-rc.1", false), InlineData("1.0.0-rc.1", "1.0.0", false)]
    [InlineData("latest", "1.0.0", false), InlineData("1.2.0", "", false)]
    public void Tells_whether_a_release_is_newer(string candidate, string current, bool newer) => Assert.Equal(newer, ReleaseVersion.IsNewer(candidate, current));

    [Theory]
    [InlineData("win-x64", "x64"), InlineData("win-arm64", "arm64")]
    public async Task Offers_the_installer_for_this_processor(string rid, string file)
    {
        var github = Answer(Release("v1.2.0"));
        var update = await Check(github, "1.1.0+abc123", rid);
        Assert.Equal("1.2.0", update!.Version);
        Assert.Equal(new ReleaseAsset($"Unplug-1.2.0-{rid}-setup.msi", new Uri($"https://github.com/x/{file}.msi"), s_hash), update.Installer);
        Assert.Equal((UpdateChecker.LatestRelease, "Unplug/1.1.0"), github.Requests.Single());
    }

    [Theory]
    [InlineData("v1.1.0", false), InlineData("v1.0.9", false), InlineData("not a version", false), InlineData("v2.0.0", true)]
    public async Task Offers_only_newer_stable_releases(string tag, bool prerelease) => Assert.Null(await Check(Answer(Release(tag, prerelease))));

    [Fact]
    public async Task Offers_nothing_before_the_first_release() => Assert.Null(await Check(new(HttpStatusCode.NotFound, [])));

    [Theory]
    [InlineData("null"), InlineData("\"sha1:abc\""), InlineData("\"sha256:not-hex\"")]
    public async Task Offers_no_installer_without_a_hash(string digest)
    {
        var update = await Check(Answer(Release("v1.2.0", digest: digest)));
        Assert.NotNull(update);
        Assert.Null(update.Installer);
    }

    [Theory]
    [InlineData("http://github.com/x"), InlineData("https://example.com/x"), InlineData("file:///c:/x")]
    public async Task Refuses_a_page_outside_github(string page) =>
        await Assert.ThrowsAsync<InvalidDataException>(() => Check(Answer(Release("v1.2.0", page: page))));

    [Fact]
    public async Task Reports_answers_it_cannot_use()
    {
        await Assert.ThrowsAsync<InvalidDataException>(() => Check(Answer("<html>")));
        await Assert.ThrowsAsync<HttpRequestException>(() => Check(new(HttpStatusCode.Forbidden, [])));
    }

    [Fact]
    public async Task Accepts_only_a_download_that_matches_its_hash()
    {
        using var file = new MemoryStream();
        await new UpdateChecker(new HttpClient(new FakeGitHub(HttpStatusCode.OK, s_msi))).DownloadAsync(s_asset, file, CancellationToken.None);
        Assert.Equal(s_msi, file.ToArray());
        await Assert.ThrowsAsync<InvalidDataException>(() => new UpdateChecker(new HttpClient(new FakeGitHub(HttpStatusCode.OK, [1, 2, 3]))).DownloadAsync(s_asset, new MemoryStream(), CancellationToken.None));
    }

    [Fact]
    public void Settings_from_before_this_option_check_for_updates()
    {
        var path = Path.GetTempFileName();
        File.WriteAllText(path, """{"Settings":{"Language":"tr-TR"}}""");
        Assert.True(Config.Load(path).Settings.CheckForUpdates);
        File.Delete(path);
    }

    sealed class FakeGitHub(HttpStatusCode status, byte[] body) : HttpMessageHandler
    {
        public List<(Uri?, string)> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken stop)
        {
            Requests.Add((request.RequestUri, request.Headers.UserAgent.ToString()));
            return Task.FromResult(new HttpResponseMessage(status) { Content = new ByteArrayContent(body) });
        }
    }
}
