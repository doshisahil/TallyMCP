namespace TallyMCP.Configuration;

public class TallyMcpOptions
{
    public const string SectionName = "TallyMCP";

    public ServerOptions Server { get; set; } = new();
    public TallyOptions Tally { get; set; } = new();
}

public class ServerOptions
{
    public string Host { get; set; } = "localhost";
    public int Port { get; set; } = 3001;

    public string GetUrl() => $"http://{Host}:{Port}";
}

public class TallyOptions
{
    public string Host { get; set; } = "localhost";
    public int Port { get; set; } = 9000;
    /// <summary>Seconds to wait for Tally to answer one request (large imports can take a while).</summary>
    public int TimeoutSeconds { get; set; } = 120;

    public string GetUrl() => $"http://{Host}:{Port}";
}