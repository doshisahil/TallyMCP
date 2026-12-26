using System.Net;
using System.Net.Sockets;
using System.Text;
using TallyMCP.Configuration;

namespace TallyMCP.Tests;

// Uses the static TallyHttpClientExtensions; keep these tests in one class so they never run in parallel.
public class TallyHttpClientTests
{
    private static int FreePort()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        var port = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return port;
    }

    private static TallyMcpOptions Options(int port) =>
        new() { Tally = new TallyOptions { Host = "127.0.0.1", Port = port, TimeoutSeconds = 5 } };

    [Fact]
    public async Task PostToTallyAsync_SendsToConfiguredHostAndPort()
    {
        var port = FreePort();
        using var listener = new HttpListener();
        listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        listener.Start();
        string? received = null;
        var server = Task.Run(async () =>
        {
            var ctx = await listener.GetContextAsync();
            using (var reader = new StreamReader(ctx.Request.InputStream)) received = await reader.ReadToEndAsync();
            var bytes = Encoding.UTF8.GetBytes("<ENVELOPE><BODY/></ENVELOPE>");
            await ctx.Response.OutputStream.WriteAsync(bytes);
            ctx.Response.Close();
        });

        TallyHttpClientExtensions.Configure(Options(port));
        var answer = await TallyHttpClientExtensions.PostToTallyAsync("<ENVELOPE/>");
        await server;

        Assert.Equal("<ENVELOPE><BODY/></ENVELOPE>", answer);
        Assert.Equal("<ENVELOPE/>", received);
        Assert.Equal($"http://127.0.0.1:{port}", TallyHttpClientExtensions.TallyUrl);
    }

    [Fact]
    public async Task PostToTallyAsync_WhenTallyIsDown_ThrowsClearError()
    {
        var port = FreePort();
        TallyHttpClientExtensions.Configure(Options(port));

        var ex = await Assert.ThrowsAsync<TallyUnreachableException>(() => TallyHttpClientExtensions.PostToTallyAsync("<ENVELOPE/>"));
        Assert.Contains($"127.0.0.1:{port}", ex.Message);
        Assert.False(await TallyHttpClientExtensions.IsReachableAsync(TimeSpan.FromSeconds(1)));
    }
}
