using System.Net;
using System.Text.Json;

namespace Foreman.Advisor;

/// <summary>
/// Reads the running game through its built-in web API (console command <c>web_api_start</c>, default port 3073)
/// and the <c>/api/v1/mod/foreman/...</c> routes of the Foreman mod. Port: COI_WEB_API_PORT, else 3073.
/// </summary>
internal sealed class LiveClient
{
    public const int DefaultPort = 3073;

    private static readonly HttpClient s_http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };

    public int Port { get; } = int.TryParse(Environment.GetEnvironmentVariable("COI_WEB_API_PORT"), out int port) ? port : DefaultPort;

    public string BaseUrl => $"http://127.0.0.1:{Port}";

    /// <summary>Gets a route and reads its JSON answer as <typeparamref name="T"/>.</summary>
    /// <exception cref="LiveException">The game is not reachable, answered with an error, or sent something else.</exception>
    public async Task<T> GetAsync<T>(string pathAndQuery)
    {
        HttpResponseMessage response;
        try
        {
            response = await s_http.GetAsync(BaseUrl + pathAndQuery);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            throw new LiveException(
                $"Can't reach the game at {BaseUrl}. Is Captain of Industry running with a game loaded? Open the console " +
                $"(the ~ key) and run: web_api_start {Port} true  (true = start by itself in every game from now on). ({ex.Message})");
        }

        string body = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode)
        {
            string hint = response.StatusCode == HttpStatusCode.NotFound && pathAndQuery.StartsWith("/api/v1/mod/foreman/")
                ? " The Foreman route is missing: is the mod enabled for this save, and was the game restarted after updating it?"
                : "";
            throw new LiveException($"The game answered {(int)response.StatusCode} for {pathAndQuery}: {body}{hint}");
        }

        try
        {
            return JsonSerializer.Deserialize<T>(body, LiveJson.Options) ?? throw new LiveException($"Empty answer for {pathAndQuery}");
        }
        catch (JsonException ex)
        {
            throw new LiveException($"Unexpected answer for {pathAndQuery}: {ex.Message}");
        }
    }

    /// <summary>Gets a route, or null when it fails (an older mod without it, or the game not answering).</summary>
    public async Task<T?> TryGetAsync<T>(string pathAndQuery)
        where T : class
    {
        try
        {
            return await GetAsync<T>(pathAndQuery);
        }
        catch (LiveException)
        {
            return null;
        }
    }
}
