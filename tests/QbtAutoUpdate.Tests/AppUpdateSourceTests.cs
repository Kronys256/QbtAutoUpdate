using QbtAutoUpdate.Core;

namespace QbtAutoUpdate.Tests;

public class AppUpdateSourceTests
{
    [Fact]
    public void Reads_the_tag_of_the_latest_release()
    {
        const string json = """
            {"url":"https://api.github.com/repos/Kronys256/QbtAutoUpdate/releases/1","html_url":"https://evil.example/",
             "tag_name":"v1.2.0","draft":false,"prerelease":false,"assets":[{"name":"QbtAutoUpdate-win-x64.exe"}],"body":"Notes"}
            """;

        Assert.Equal(QbtVersion.Parse("1.2.0"), AppUpdateSource.ParseLatest(json, out string? error));
        Assert.Null(error);
    }

    [Theory]
    [InlineData("""{"tag_name":"v1.2.0-rc1"}""")]
    [InlineData("""{"tag_name":"1.2.0"}""")]
    [InlineData("""{"tag_name":"v1.2"}""")]
    [InlineData("""{"tag_name":"v1.2.0.1"}""")]
    [InlineData("""{"tag_name":"v1.2.0","prerelease":true}""")]
    [InlineData("""{"tag_name":"v1.2.0","draft":true}""")]
    [InlineData("""{"tag_name":12}""")]
    [InlineData("""{"message":"Not Found"}""")]
    [InlineData("""[]""")]
    [InlineData("""not json""")]
    public void Ignores_anything_but_a_published_release_tag(string json)
    {
        Assert.Null(AppUpdateSource.ParseLatest(json, out string? error));
        Assert.NotNull(error);
    }

    [Fact]
    public void The_release_page_is_built_from_the_version_on_the_official_repository()
    {
        Assert.Equal("https://github.com/Kronys256/QbtAutoUpdate/releases/tag/v1.2.0", AppUpdateSource.ReleasePage(QbtVersion.Parse("1.2.0")));
        Assert.True(HostPolicy.IsAllowed(AppUpdateSource.LatestUrl));
    }

    [Fact]
    public void The_current_version_is_the_build_version()
    {
        Assert.Equal(SafeHttpClient.ProductVersion, AppUpdateSource.Current.ToString());
        Assert.NotEqual(default, AppUpdateSource.Current);
    }
}
