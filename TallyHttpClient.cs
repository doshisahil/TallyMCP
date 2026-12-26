using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;
using TallyMCP.Configuration;

public class TallyHttpClient
{
    private readonly HttpClient _httpClient;
    private readonly TallyMcpOptions _options;

    public TallyHttpClient(HttpClient httpClient, IOptions<TallyMcpOptions> options)
    {
        _httpClient = httpClient;
        _options = options.Value;
    }

    public async Task<string> PostToTallyAsync(string xml)
    {
        var content = new StringContent(xml, Encoding.UTF8, "application/xml");
        var response = await _httpClient.PostAsync(_options.Tally.GetUrl(), content);
        return await response.Content.ReadAsStringAsync();
    }
}

/// <summary>
/// Static entry point used by the (static) MCP tools. <see cref="Configure"/> must be called at startup
/// with the validated options; until then the defaults (localhost:9000) apply.
/// </summary>
public static class TallyHttpClientExtensions
{
    private static TallyMcpOptions _options = new();
    private static HttpClient _client = NewClient(_options);

    public static string TallyUrl => _options.Tally.GetUrl();

    public static void Configure(TallyMcpOptions options)
    {
        _options = options;
        _client = NewClient(options);
    }

    public static async Task<string> PostToTallyAsync(string xml)
    {
        var content = new StringContent(xml, Encoding.UTF8, "application/xml");
        HttpResponseMessage response;
        try
        {
            response = await _client.PostAsync(TallyUrl, content);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            throw new TallyUnreachableException(
                $"Tally is not reachable at {TallyUrl}. Check that Tally is open on that PC and its gateway (port {_options.Tally.Port}) is enabled.", ex);
        }
        using (response)
        {
            if (!response.IsSuccessStatusCode)
                throw new TallyUnreachableException($"Tally at {TallyUrl} answered HTTP {(int)response.StatusCode}.");
            return await response.Content.ReadAsStringAsync();
        }
    }

    /// <summary>True when Tally's gateway answers an HTTP request within the timeout.</summary>
    public static async Task<bool> IsReachableAsync(TimeSpan timeout)
    {
        try
        {
            using var cts = new CancellationTokenSource(timeout);
            using var response = await _client.GetAsync(TallyUrl, cts.Token);
            return true; // any HTTP answer means the gateway is up
        }
        catch
        {
            return false;
        }
    }

    private static HttpClient NewClient(TallyMcpOptions options) =>
        new() { Timeout = TimeSpan.FromSeconds(Math.Clamp(options.Tally.TimeoutSeconds, 1, 600)) };
}

public class TallyUnreachableException : ModelContextProtocol.McpException
{
    public TallyUnreachableException(string message, Exception? inner = null) : base(message, inner) { }
}
