using System.Net.WebSockets;

namespace TrayDeck.Core.Network.Remote;

/// <summary>
/// Adapts the engine's TLS WebSocket to <see cref="ILinkSocket"/> so the same session code runs on a LAN/tunnel socket
/// and on the UDP P2P link: one message in, one message out, and the same close semantics.
/// </summary>
public sealed class WebSocketLink(WebSocket ws) : ILinkSocket
{
    private readonly WebSocket _ws = ws;
    public string Kind => "websocket";
    public bool IsOpen => _ws.State == WebSocketState.Open;

    public async Task<(byte[] Data, bool Closed)> ReceiveAsync(CancellationToken ct)
    {
        var buffer = new byte[Protocol.ProtocolInfo.MaxControlMessageBytes];
        int len = 0;
        while (true)
        {
            var r = await _ws.ReceiveAsync(new ArraySegment<byte>(buffer, len, buffer.Length - len), ct);
            if (r.MessageType == WebSocketMessageType.Close) return ([], true);
            len += r.Count;
            if (len >= buffer.Length) throw new Protocol.ProtocolException(Protocol.ErrorCodes.PayloadTooLarge, "message too large");
            if (r.EndOfMessage) return (buffer.AsSpan(0, len).ToArray(), false);
        }
    }

    public async Task SendAsync(ReadOnlyMemory<byte> data, CancellationToken ct) =>
        await _ws.SendAsync(data, WebSocketMessageType.Text, true, ct);

    public async Task CloseAsync(string reason)
    {
        try
        {
            using var t = new CancellationTokenSource(2000);
            if (_ws.State == WebSocketState.Open) await _ws.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, reason, t.Token);
        }
        catch { }
    }

    public void Abort() { try { _ws.Abort(); } catch { } }

    public async ValueTask DisposeAsync()
    {
        try { _ws.Dispose(); } catch { }
        await Task.CompletedTask;
    }
}
