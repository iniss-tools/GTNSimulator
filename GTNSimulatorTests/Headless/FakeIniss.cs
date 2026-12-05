using System.Net;
using System.Net.Sockets;
using System.Text;

namespace GTNSimulatorTests.Headless;

/// <summary>
///     INISS bez INISSu - prijíma spojenia GTN a zbiera prijaté riadky.
/// </summary>
internal sealed class FakeIniss : IDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly List<string> _lines = [];
    private readonly Lock _sync = new();

    public FakeIniss()
    {
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _ = AcceptAsync();
    }

    public int Port { get; }

    public IReadOnlyList<string> Lines
    {
        get
        {
            lock (_sync)
                return _lines.ToList();
        }
    }

    /// <summary>
    ///     Počká, kým príde aspoň zadaný počet riadkov.
    /// </summary>
    public bool WaitFor(int count, TimeSpan timeout)
    {
        var end = DateTime.UtcNow + timeout;
        while (Lines.Count < count)
        {
            if (DateTime.UtcNow > end)
                return false;
            Thread.Sleep(20);
        }

        return true;
    }

    public void Dispose() => _listener.Dispose();

    private async Task AcceptAsync()
    {
        try
        {
            while (true)
            {
                var client = await _listener.AcceptTcpClientAsync();
                _ = ReadAsync(client);
            }
        }
        catch (Exception e) when (e is SocketException or ObjectDisposedException)
        {
            // listener zastaveny
        }
    }

    private async Task ReadAsync(TcpClient client)
    {
        try
        {
            using (client)
            using (var reader = new StreamReader(client.GetStream(), Encoding.Latin1))
            {
                while (await reader.ReadLineAsync() is { } line)
                {
                    if (line.Length == 0)
                        continue;

                    lock (_sync)
                        _lines.Add(line);
                }
            }
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException or SocketException)
        {
            // spojenie zatvorene
        }
    }
}
