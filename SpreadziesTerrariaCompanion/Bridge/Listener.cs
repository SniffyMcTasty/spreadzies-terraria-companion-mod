using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace SpreadziesTerrariaCompanion.Bridge;

public sealed class Listener : IDisposable
{
    public const string Production = "https://play.terraria-companion.spreadzies.click";
    public const string Development = "http://127.0.0.1:5173";
    private readonly TcpListener socket;
    private readonly CancellationTokenSource stop = new();
    private readonly Access access;
    private readonly string origin;
    private readonly State state;
    private readonly Task loop;
    private readonly SecurityWatch security;
    private readonly CancellationTokenRegistration invalidation;
    private int stopped;
    private int disposed;
    public IPEndPoint Address { get; }
    public string? Code => Pairing.Code;
    public PairingStatus Pairing => Available ? access.Status : default;
    internal bool CancelIfUnpaired() => access.CancelIfUnpaired();
    internal string? IssueResumeTicket() => Available ? access.IssueResumeTicket() : null;
    private bool Available => Volatile.Read(ref stopped) == 0 && security.Allowed;

    public static bool ValidOrigin(string value) =>
        value == Development || Uri.TryCreate(value, UriKind.Absolute, out var uri)
        && uri.GetLeftPart(UriPartial.Authority) == value && uri.UserInfo == ""
        && uri.HostNameType == UriHostNameType.Dns && uri.Host.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-')
        && uri.Scheme == "https" && uri.IdnHost.TrimEnd('.') != "terraria-companion.spreadzies.click";

    internal Listener(State state, string origin, int port, SecurityWatch security, TimeProvider? clock = null)
    {
        if (!ValidOrigin(origin)) throw new ArgumentException("Expected one trusted origin.");
        this.security = security;
        if (!security.Allowed) throw new InvalidOperationException("Security status unavailable.");
        this.origin = origin;
        this.state = state;
        access = new(clock ?? TimeProvider.System);
        socket = new(IPAddress.Loopback, port) { ExclusiveAddressUse = true };
        try { socket.Start(16); }
        catch { socket.Stop(); stop.Dispose(); throw; }
        Address = (IPEndPoint)socket.LocalEndpoint;
        loop = Task.Run(() => Run(stop.Token));
        invalidation = security.Ended.Register(Stop);
    }

    private async Task Run(CancellationToken token)
    {
        var active = new List<Task>();
        try
        {
            while (!token.IsCancellationRequested)
            {
                active.RemoveAll(t => t.IsCompleted);
                if (active.Count >= 8) { await Task.WhenAny(active).ConfigureAwait(false); continue; }
                TcpClient client;
                try { client = await socket.AcceptTcpClientAsync(token).ConfigureAwait(false); }
                catch (SocketException) when (!token.IsCancellationRequested)
                {
                    await Task.Delay(100, token).ConfigureAwait(false);
                    continue;
                }
                active.Add(Serve(client, token));
            }
        }
        catch (Exception e) when (token.IsCancellationRequested && e is OperationCanceledException or SocketException or ObjectDisposedException) { }
        finally { await Task.WhenAll(active).ConfigureAwait(false); }
    }

    // One bodyless HTTP/1.1 request per connection. Reject ambiguous framing.
    private static async Task<(string, string, Dictionary<string, string>)> Read(NetworkStream stream, CancellationToken token)
    {
        byte[] bytes = new byte[8192];
        int count = 0;
        while (count < bytes.Length)
        {
            int n = await stream.ReadAsync(bytes.AsMemory(count), token).ConfigureAwait(false);
            if (n == 0) break;
            count += n;
            if (!bytes.AsSpan(0, count).EndsWith("\r\n\r\n"u8)) continue;
            if (Array.Exists(bytes, b => b > 126)) break;
            var lines = Encoding.ASCII.GetString(bytes, 0, count - 4).Split("\r\n");
            var start = lines[0].Split(' ');
            if (start.Length != 3 || start[2] != "HTTP/1.1" || lines.Length > 65) break;
            var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var line in lines.Skip(1))
            {
                int i = line.IndexOf(':');
                if (i <= 0 || line.Any(c => c < 32) ||
                    !line[..i].All(c => char.IsAsciiLetterOrDigit(c) || c == '-') ||
                    !headers.TryAdd(line[..i], line[(i + 1)..].Trim())) throw new InvalidDataException();
            }
            if (headers.ContainsKey("Transfer-Encoding") || headers.GetValueOrDefault("Content-Length", "0") != "0") break;
            return (start[0], start[1], headers);
        }
        throw new InvalidDataException();
    }

    private async Task Serve(TcpClient client, CancellationToken shutdown)
    {
        using (client)
        using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(shutdown))
        {
            timeout.CancelAfter(TimeSpan.FromSeconds(5));
            try
            {
                var stream = client.GetStream();
                string cors = "";
                async Task Reply(int status, object? body = null, string extra = "")
                {
                    byte[] data = body == null ? [] : JsonSerializer.SerializeToUtf8Bytes(body, Json);
                    string head = $"HTTP/1.1 {status} {((HttpStatusCode)status)}\r\nConnection: close\r\nCache-Control: no-store\r\nVary: Origin\r\nX-Content-Type-Options: nosniff\r\nContent-Type: application/json\r\n{cors}{extra}";
                    if (status is not (204 or 304)) head += $"Content-Length: {data.Length}\r\n";
                    if (!Available) return;
                    await stream.WriteAsync(Encoding.ASCII.GetBytes(head + "\r\n"), timeout.Token).ConfigureAwait(false);
                    if (data.Length > 0 && Available) await stream.WriteAsync(data, timeout.Token).ConfigureAwait(false);
                }
                Task Error(int status, string error) => Reply(status, new { protocol = State.Protocol, error });
                string method, path;
                Dictionary<string, string> headers;
                try { (method, path, headers) = await Read(stream, timeout.Token).ConfigureAwait(false); }
                catch (InvalidDataException) { await Error(400, "invalid").ConfigureAwait(false); return; }
                if (headers.GetValueOrDefault("Host") != Address.ToString() || headers.GetValueOrDefault("Origin") != origin)
                { await Error(403, "forbidden").ConfigureAwait(false); return; }
                cors = $"Access-Control-Allow-Origin: {origin}\r\n";
                if (!path.StartsWith("/api/v1/", StringComparison.Ordinal))
                { await Error(400, "unsupported").ConfigureAwait(false); return; }
                bool items = Catalog.TryRoute(path, out int page);
                if (!items && path is not ("/api/v1/pair" or "/api/v1/tab" or "/api/v1/status" or "/api/v1/world"))
                { await Error(404, "missing").ConfigureAwait(false); return; }
                bool pair = path == "/api/v1/pair";
                bool tab = path == "/api/v1/tab";
                string expected = pair || tab ? "POST" : "GET";
                if (method == "OPTIONS")
                {
                    var names = headers.GetValueOrDefault("Access-Control-Request-Headers", "").ToLowerInvariant().Split(',');
                    if (headers.GetValueOrDefault("Access-Control-Request-Method") != expected ||
                        names.Any(n => n.Trim() is not ("authorization" or "if-none-match")))
                    { await Error(403, "forbidden").ConfigureAwait(false); return; }
                    await Reply(204, null, $"Access-Control-Allow-Methods: {expected}\r\nAccess-Control-Allow-Headers: Authorization, If-None-Match\r\nAccess-Control-Max-Age: 300\r\n").ConfigureAwait(false);
                    return;
                }
                if (method != expected) { await Error(400, "invalid").ConfigureAwait(false); return; }
                if (!Available) return;
                var auth = headers.GetValueOrDefault("Authorization", "");
                if (pair)
                {
                    var result = access.Pair(auth);
                    if (result.Status == 200) security.BindSession();
                    await Reply(result.Status, result.Body).ConfigureAwait(false);
                }
                else if (tab)
                {
                    var result = access.Tab(auth);
                    await Reply(result.Status, result.Body).ConfigureAwait(false);
                }
                else if (!access.Allows(auth)) await Error(401, "unauthorized").ConfigureAwait(false);
                else if (path == "/api/v1/status") await Reply(200, state.Game).ConfigureAwait(false);
                else if (items)
                {
                    var (catalog, failed) = state.Items;
                    if (failed) await Error(503, "invalid").ConfigureAwait(false);
                    else if (catalog == null) await Reply(204).ConfigureAwait(false);
                    else if (catalog.Read(page) is { } result) await Reply(200, result).ConfigureAwait(false);
                    else await Error(404, "missing").ConfigureAwait(false);
                }
                else
                {
                    var snapshot = state.Current;
                    string tag = $"\"{snapshot.Revision}\"";
                    bool same = headers.GetValueOrDefault("If-None-Match") == tag;
                    await Reply(same ? 304 : 200, same ? null : snapshot, $"ETag: {tag}\r\n").ConfigureAwait(false);
                }
            }
            catch (Exception e) when (e is IOException or SocketException or OperationCanceledException or ObjectDisposedException) { }
        }
    }

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    // A timer or HTTP handler may trigger revocation. Never wait for that handler here.
    private void Stop()
    {
        if (Interlocked.Exchange(ref stopped, 1) != 0) return;
        access.Revoke();
        stop.Cancel();
        socket.Stop();
        state.Retire();
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0) return;
        invalidation.Dispose();
        Stop();
        loop.GetAwaiter().GetResult();
        stop.Dispose();
    }
}
