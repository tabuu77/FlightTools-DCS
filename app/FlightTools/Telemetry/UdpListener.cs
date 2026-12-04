using System.Net;
using System.Net.Sockets;

namespace FlightTools.Telemetry;

// Receives packets from the DCS export script. Security rules 1 and 2: bound to 127.0.0.1 only,
// packets from any other address are dropped, and nothing is ever sent back.
public sealed class UdpListener : IDisposable
{
    public const int Port = 47820;

    private readonly UdpClient _udp;
    private readonly CancellationTokenSource _cts = new();

    public event Action<Packet>? PacketReceived;
    public event Action<string>? Error;

    public UdpListener()
    {
        _udp = new UdpClient(new IPEndPoint(IPAddress.Loopback, Port));
    }

    public void Start() => _ = Task.Run(Loop);

    private async Task Loop()
    {
        while (!_cts.IsCancellationRequested)
        {
            try
            {
                var result = await _udp.ReceiveAsync(_cts.Token);
                if (!IPAddress.IsLoopback(result.RemoteEndPoint.Address)) continue;
                // Our packets are well under 4 KB; anything much bigger is not from our script and is dropped unread.
                if (result.Buffer.Length > 16384) continue;
                var packet = PacketJson.Parse(result.Buffer);
                if (packet != null) PacketReceived?.Invoke(packet);
            }
            catch (OperationCanceledException) { break; }
            catch (ObjectDisposedException) { break; }
            catch (Exception ex) { Error?.Invoke(ex.Message); }
        }
    }

    public void Dispose()
    {
        _cts.Cancel();
        _udp.Dispose();
    }
}
