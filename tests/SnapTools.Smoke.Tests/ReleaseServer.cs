using System.Net;
using System.Net.Sockets;
using System.Text;

namespace SnapTools.Smoke.Tests;

/// <summary>Hace de GitHub en este equipo: las apps que se abran mientras exista leen de aquí la lista de versiones.</summary>
internal sealed class ReleaseServer : IDisposable
{
    private const string Variable = "SNAPTOOLS_UPDATE_FEED";

    private readonly HttpListener _listener = new();
    private readonly byte[] _response;
    private readonly List<string?> _requests = [];

    public ReleaseServer(string response)
    {
        _response = Encoding.UTF8.GetBytes(response);
        using (var probe = new TcpListener(IPAddress.Loopback, 0))
        {
            probe.Start();
            _listener.Prefixes.Add($"http://localhost:{((IPEndPoint)probe.LocalEndpoint).Port}/");
        }
        _listener.Start();
        _ = ServeAsync();
        Environment.SetEnvironmentVariable(Variable, _listener.Prefixes.Single() + "releases");
    }

    /// <summary>El User-Agent de cada consulta recibida.</summary>
    public IReadOnlyList<string?> Requests
    {
        get { lock (_requests) return [.. _requests]; }
    }

    private async Task ServeAsync()
    {
        try
        {
            while (true)
            {
                var context = await _listener.GetContextAsync();
                lock (_requests) _requests.Add(context.Request.UserAgent);
                context.Response.ContentType = "application/json";
                await context.Response.OutputStream.WriteAsync(_response);
                context.Response.Close();
            }
        }
        catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException)
        {
            // Se ha cerrado el servidor.
        }
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable(Variable, null);
        _listener.Close();
    }
}
