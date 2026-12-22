using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace McLauncher.Updates;

public interface IReleaseCheck
{
    Task<string?> LatestUpdate { get; }
}

public sealed class GitHubUpdates(HttpClient client, Version current, string? token) : IReleaseCheck
{
    const string Endpoint = "https://api.github.com/repos/Bright1337/blauncher/releases/latest";
    Task<string?>? check;
    public Task<string?> LatestUpdate => check ??= CheckAsync();

    record Release([property: JsonPropertyName("tag_name")] string? Tag,
        [property: JsonPropertyName("draft")] bool Draft,
        [property: JsonPropertyName("prerelease")] bool Prerelease);

    async Task<string?> CheckAsync()
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, Endpoint);
            request.Headers.UserAgent.ParseAdd($"BLauncher/{current}");
            request.Headers.Accept.ParseAdd("application/vnd.github+json");
            if (!string.IsNullOrWhiteSpace(token))
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Trim());

            using var response = await client.SendAsync(request);
            if (!response.IsSuccessStatusCode) return null;
            var release = JsonSerializer.Deserialize<Release>(await response.Content.ReadAsStringAsync());
            if (release is not { Draft: false, Prerelease: false, Tag: { Length: > 0 } tag }) return null;
            var number = tag[0] is 'v' or 'V' ? tag[1..] : tag;
            if (!Version.TryParse(number, out var latest) || latest.Build < 0 ||
                latest.Revision >= 0 || latest.ToString() != number) return null;
            return latest > new Version(current.Major, current.Minor, current.Build) ? tag : null;
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException
            or JsonException or FormatException or InvalidOperationException)
        {
            return null;
        }
    }
}
