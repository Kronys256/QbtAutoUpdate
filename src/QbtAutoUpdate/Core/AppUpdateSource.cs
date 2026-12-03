using System.Text.Json;
using System.Text.RegularExpressions;

namespace QbtAutoUpdate.Core;

/// <summary>
/// Newer releases of QbtAutoUpdate itself, read from the GitHub API. They are only announced, never
/// downloaded nor installed by the tool (DECISIONS D-45): the executable is not code-signed yet, so
/// installing it unattended would trust whoever controls the GitHub repository with SYSTEM rights.
/// </summary>
public sealed partial class AppUpdateSource(SafeHttpClient http, ILog log)
{
    public const string Repository = "Kronys256/QbtAutoUpdate";
    public static readonly Uri LatestUrl = new($"https://api.github.com/repos/{Repository}/releases/latest");

    // The answer carries the release notes and the asset list: a few kilobytes.
    private const int MaxBytes = 512 * 1024;
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

    /// <summary>The version of this executable (the tag it was built from).</summary>
    public static QbtVersion Current { get; } =
        QbtVersion.TryParse(SafeHttpClient.ProductVersion, out QbtVersion version) ? version : default;

    /// <summary>The release page, built from a parsed version: never a URL taken from the answer.</summary>
    public static string ReleasePage(QbtVersion version) => $"https://github.com/{Repository}/releases/tag/v{version}";

    /// <summary>The latest published release, or null when GitHub cannot be reached or answers something unexpected.</summary>
    public async Task<QbtVersion?> GetLatestAsync(CancellationToken cancellationToken)
    {
        try
        {
            string json = await http.GetStringAsync(LatestUrl, MaxBytes, Timeout, cancellationToken).ConfigureAwait(false);
            QbtVersion? latest = ParseLatest(json, out string? error);
            if (latest is null)
                log.Warn($"{LatestUrl.Host}: unexpected answer for the latest QbtAutoUpdate release ({error}).");
            return latest;
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested && VersionSource.IsNetworkFailure(ex))
        {
            log.Warn($"Latest QbtAutoUpdate release unavailable: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// Reads <c>tag_name</c>. Only plain "vX.Y.Z" tags count (the release workflow refuses anything
    /// else); drafts and pre-releases are ignored, although /releases/latest never returns them.
    /// </summary>
    internal static QbtVersion? ParseLatest(string json, out string? error)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 16 });
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("tag_name", out JsonElement tag)
                || tag.ValueKind != JsonValueKind.String)
            {
                error = "missing \"tag_name\" string";
                return null;
            }
            if (IsTrue(root, "draft") || IsTrue(root, "prerelease"))
            {
                error = "a draft or a pre-release";
                return null;
            }

            string text = tag.GetString()!;
            if (!TagPattern().IsMatch(text) || !QbtVersion.TryParse(text, out QbtVersion version))
            {
                error = $"\"tag_name\" is not a release tag: '{(text.Length > 40 ? text[..40] + "…" : text)}'";
                return null;
            }
            error = null;
            return version;
        }
        catch (JsonException ex)
        {
            error = "invalid JSON: " + ex.Message;
            return null;
        }
    }

    private static bool IsTrue(JsonElement root, string name) =>
        root.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.True;

    [GeneratedRegex(@"^v\d{1,6}\.\d{1,6}\.\d{1,6}$", RegexOptions.CultureInvariant)]
    private static partial Regex TagPattern();
}
