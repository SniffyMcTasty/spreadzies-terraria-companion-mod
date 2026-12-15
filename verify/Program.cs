using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using SpreadziesTerrariaCompanion;
using SpreadziesTerrariaCompanion.Bridge;

var game = new Game(1, "0.2.0", "1.4.4.9", "2026.10.3.1", [new("Example", "<b>Example</b>", "2.0")]);
var world = new World("Amber Vale", "Single player", "Expert", false, false, false, false);
var state = new State(game);
state.Publish(world);
static Catalog ExampleCatalog() => new([.. Enumerable.Range(1, 513).Select(type =>
    new CatalogItem(type, (type <= 300 ? "Terraria/" : "Example/") + "Sample" + type, $"Sample {type}",
        1, 9999, 100, false, true, false, 0, 5, "Terraria/Generic", 0, 10, 0, 0, 0, 0))]);
using var fixture = new StatusFixture();
if (args.FirstOrDefault() == "serve")
{
    state.PublishCatalog(ExampleCatalog());
    var worldSecurity = fixture.Watch();
    await worldSecurity.Start();
    string origin = args.ElementAtOrDefault(1) ?? Listener.Development;
    int port = int.Parse(args.ElementAtOrDefault(2) ?? "18765");
    Listener? listener = new Listener(state, origin, port, worldSecurity);
    port = listener.Address.Port;
    // The test driver reads the synthetic challenge over a private pipe.
    if (Console.IsOutputRedirected) Console.WriteLine($"{listener.Address.Port} {listener.Code}");
    else Console.WriteLine($"Open {origin}/en/dashboard/#port={listener.Address.Port} and enter {listener.Code}. Type change, leave or quit.");
    while (Console.ReadLine() is string command && command != "quit")
    {
        // Simulate missing game shutdown hooks by returning with a live synthetic listener.
        if (command == "missed-exit" && Console.IsInputRedirected && Console.IsOutputRedirected) return;
        if (command == "reopen" && Console.IsInputRedirected && Console.IsOutputRedirected)
            Console.WriteLine(listener?.IssueResumeTicket() ?? "unpaired");
        else if (command == "leave")
        {
            listener?.Dispose();
            worldSecurity.Dispose();
            listener = null;
        }
        else if (command == "enter" && listener == null)
        {
            state = new State(game);
            state.Publish(world with { Name = "New session" });
            state.PublishCatalog(ExampleCatalog());
            fixture.Sequence++;
            worldSecurity = fixture.Watch();
            await worldSecurity.Start();
            listener = new Listener(state, origin, port, worldSecurity);
            Console.WriteLine(listener.Code);
        }
        else if (command == "change")
            state.Publish(world with { Eye = true, Hardmode = true });
    }
    listener?.Dispose();
    worldSecurity.Dispose();
    return;
}

using var security = fixture.Watch();
await security.Start();
int checks = 0;
void Check(bool ok, string name)
{
    if (!ok) throw new Exception(name);
    checks++;
}
var placement = new PanelPosition();
Check(placement.Place(1000, 800, 400, 164, 0, 0, 0) == (300, 192), "default window placement");
Check(placement.Place(1000, 800, 400, 164, 258, 0, 0) == (300, 270), "default clears inventory");
placement.Begin(340, 284, 300, 270);
Check(placement.Dragging && placement.Place(1000, 800, 400, 164, 258, 340, 284) == (300, 270), "grab without jump");
Check(placement.Place(1000, 800, 400, 164, 258, 120, 100) == (80, 86), "keep title grab offset");
Check(placement.Place(1000, 800, 400, 164, 0, -10, -12) == (0, 0), "drag against top left");
Check(placement.Place(1000, 800, 300, 44, 0, 1100, 810) == (700, 756), "checking window against bottom right");
placement.Stop();
Check(!placement.Dragging && placement.Place(1000, 800, 400, 164, 0, 12, 12) == (600, 636), "expanded code stays visible");
Check(placement.Place(800, 600, 500, 164, 258, 20, 20) == (300, 436), "clamp after scale or screen change");
Check(placement.Place(1000, 800, 300, 44, 0, 340, 284) == (700, 756), "restore position after temporary resize");
placement.Begin(730, 770, 700, 756);
placement.Place(1000, 800, 300, 44, 0, 180, 210);
placement.Stop();
Check(placement.Place(1000, 800, 500, 164, 258, 900, 700) == (150, 196), "cancel grab and reopen in place");

Check(state.Current.Revision == 2, "first world");
state.Publish(world with { });
Check(state.Current.Revision == 2, "unchanged");
state.Publish(null);
Check(state.Current is { Revision: 3, World: null }, "unload");
state.Publish(world);
Check(Listener.ValidOrigin(Listener.Production) && Listener.ValidOrigin("https://private.example:9443"), "https");
foreach (var bad in new[] { "null", "*", "https://terraria-companion.spreadzies.click", "http://localhost:5173", "https://*.example", "https://a.example/", "https://user@a.example", "https://a.example?x" })
    Check(!Listener.ValidOrigin(bad), "invalid origin");
var clock = new Clock();
var expired = new Access(clock);
var first = expired.Code;
clock.Advance();
Check(expired.Pair("Pair " + first).Status == 401 && expired.Code == null, "expiry");
var panel = new Access(clock);
var pending = panel.Code;
Check(panel.Status == new PairingStatus(pending, 120, false), "initial countdown");
clock.Advance(31);
Check(panel.Status.SecondsLeft == 89, "countdown uses monotonic time");
Check(panel.IssueResumeTicket() == null, "unpaired button never grants a session");
Check(panel.CancelIfUnpaired() && panel.Pair("Pair " + pending).Status == 401, "closing invalidates unused code");
var race = new Access(clock);
var raceCode = race.Code;
bool cancelled = false;
int pairStatus = 0;
await Task.WhenAll(Task.Run(() => cancelled = race.CancelIfUnpaired()), Task.Run(() => pairStatus = race.Pair("Pair " + raceCode).Status));
Check(cancelled ? pairStatus == 401 && !race.Status.Paired : pairStatus == 200 && race.Status.Paired, "atomic dismiss versus pairing");
var limited = new Access(clock);
var valid = limited.Code;
for (int i = 0; i < 5; i++) Check(limited.Pair("Pair wrong").Status == 401, "failed attempt");
Check(limited.Pair("Pair " + valid).Status == 429, "attempt budget");
using var server = new Listener(state, Listener.Development, 0, security, clock);
Check(server.Address.Address.Equals(IPAddress.Loopback), "IPv4 loopback");
try { using var conflict = new Listener(state, Listener.Development, server.Address.Port, security); throw new Exception("port conflict"); }
catch (SocketException) { checks++; }
using var client = new HttpClient(new SocketsHttpHandler { UseProxy = false }) { BaseAddress = new Uri("http://" + server.Address), Timeout = TimeSpan.FromSeconds(4) };
string? token = null;
var samples = new Dictionary<string, JsonElement>();
async Task<JsonElement> Request(string path, int expected, string? auth = null, string origin = Listener.Development, string? host = null, string? tag = null, string? sample = null)
{
    using var req = new HttpRequestMessage(path is "v1/pair" or "v1/tab" ? HttpMethod.Post : HttpMethod.Get, "api/" + path);
    req.Headers.Host = host;
    req.Headers.Add("Origin", origin);
    if (auth != null) req.Headers.Add("Authorization", auth);
    if (tag != null) req.Headers.Add("If-None-Match", tag);
    using var res = await client.SendAsync(req);
    Check((int)res.StatusCode == expected, path + " " + res.StatusCode);
    if (expected == 403) Check(!res.Headers.Contains("Access-Control-Allow-Origin"), "CORS rejection");
    if (expected is 204 or 304) return default;
    var json = JsonSerializer.Deserialize<JsonElement>(await res.Content.ReadAsStringAsync());
    Check(json.GetProperty("protocol").GetInt32() == 1, "protocol");
    if (expected >= 400) Check(json.EnumerateObject().Count() == 2 && json.TryGetProperty("error", out _), "no game disclosure");
    if (sample != null) samples[sample] = json;
    return json;
}
foreach (var method in new[] { "POST", "DELETE" })
{
    using var preflight = new HttpRequestMessage(HttpMethod.Options, "api/v1/pair");
    preflight.Headers.Add("Origin", Listener.Development);
    preflight.Headers.Add("Access-Control-Request-Method", method);
    preflight.Headers.Add("Access-Control-Request-Headers", "authorization");
    using var reply = await client.SendAsync(preflight);
    Check((int)reply.StatusCode == (method == "POST" ? 204 : 403), "preflight method");
    Check(reply.Headers.GetValues("Access-Control-Allow-Origin").Single() == Listener.Development, "exact CORS");
}
await Request("v1/status", 401, sample: "error");
await Request("v1/world", 403, origin: "https://evil.example");
await Request("v1/status", 403, host: "localhost");
await Request("v1/status", 403, origin: Listener.Production);
await Request("v1/status", 403, host: "127.0.0.1:1");
await Request("v2/status", 400);
await Request("v1/status?x", 404);
await Request("v1/items/0", 401);
await Request("v1/items/0", 403, origin: "https://evil.example");
foreach (string suffix in new[] { "", "-1", "00", "0?x", "512", "+1", "1/2", "1%00", "999999999" })
    await Request("v1/items/" + suffix, 404);
await Request("v1/tab", 401, "Refresh " + new string('A', 64));
var code = server.Code;
Check(code?.Length == 12 && first != code, "distinct pairing secrets");
var pair = await Request("v1/pair", 200, "Pair " + code);
token = pair.GetProperty("session").GetString();
Check(token?.Length == 64 && server.Code == null, "separate session");
await Request("v1/pair", 401, "Pair " + code);
await Request("v1/status", 401, "Bearer " + code);
var bearer = "Bearer " + token;
Check(server.Pairing is { Paired: true, Code: null, SecondsLeft: 0 } && !server.CancelIfUnpaired(), "closing paired panel keeps session");
var oldTicket = server.IssueResumeTicket();
var ticket = server.IssueResumeTicket();
Check(ticket?.Length == 64 && ticket != token && ticket != oldTicket, "separate reconnect ticket");
await Request("v1/pair", 401, "Resume " + oldTicket);
await Request("v1/status", 401, "Bearer " + ticket);
await Request("v1/pair", 403, "Resume " + ticket, origin: Listener.Production);
await Request("v1/pair", 403, "Resume " + ticket, host: "localhost");
var resumed = await Request("v1/pair", 200, "Resume " + ticket);
Check(resumed.GetProperty("session").GetString() == token, "reopening preserves the original bearer");
await Request("v1/pair", 401, "Resume " + ticket);
var stale = server.IssueResumeTicket();
clock.Advance(60);
await Request("v1/pair", 401, "Resume " + stale);
var beforeRevoke = server.IssueResumeTicket();
var firstTab = (await Request("v1/tab", 200, bearer)).GetProperty("tab").GetString();
var otherTab = (await Request("v1/tab", 200, bearer)).GetProperty("tab").GetString();
Check(firstTab != otherTab && firstTab != token, "separate tab handles");
await Request("v1/tab", 401, "Refresh " + beforeRevoke);
await Request("v1/world", 401, "Bearer " + firstTab);
await Request("v1/tab", 403, "Refresh " + firstTab, origin: Listener.Production);
var refreshed = await Request("v1/tab", 200, "Refresh " + firstTab);
var nextTab = refreshed.GetProperty("tab").GetString();
Check(nextTab != firstTab && refreshed.GetProperty("session").GetString() == token, "refresh rotates the handle and preserves the grant");
await Request("v1/tab", 401, "Refresh " + firstTab);
await Request("v1/tab", 200, "Refresh " + otherTab);
samples["tab"] = JsonSerializer.SerializeToElement(new {protocol=1,session=new string('B',64),tab=new string('C',64)});
await Request("v1/status", 200, bearer, sample: "status");
await Request("v1/world", 200, bearer, sample: "world");
await Request("v1/items/0", 204, bearer);
state.PublishCatalog(ExampleCatalog());
state.PublishCatalog(new Catalog([]));
var page = await Request("v1/items/0", 200, bearer, sample: "items");
Check(page.GetProperty("items").GetArrayLength() == 256 && page.GetProperty("total").GetInt32() == 513, "first full page");
page = await Request("v1/items/1", 200, bearer);
Check(page.GetProperty("items")[0].GetProperty("type").GetInt32() == 257, "second page position");
page = await Request("v1/items/2", 200, bearer);
Check(page.GetProperty("items").GetArrayLength() == 1 &&
    page.GetProperty("items")[0].GetProperty("key").GetString() == "Example/Sample513", "last partial page");
await Request("v1/items/3", 404, bearer);
Check(new Catalog([]).Read(0)?.Total == 0, "empty catalog");
Check(new Catalog([.. ExampleCatalog().Read(0)!.Items]).Read(1) == null, "exact page boundary");
await Request("v1/world", 304, bearer, tag: "\"4\"");
state.Publish(world with { Hardmode = true });
await Request("v1/world", 200, bearer, tag: "\"4\"");
foreach (var header in new[] { "Host: duplicate", "Transfer-Encoding: chunked", "Content-Length: 1", " Bad: space", "X: " + new string('x', 8200) })
{
    using var tcp = new TcpClient();
    await tcp.ConnectAsync(server.Address);
    await tcp.GetStream().WriteAsync(Encoding.ASCII.GetBytes($"GET /api/v1/status HTTP/1.1\r\nHost: {server.Address}\r\n{header}\r\n\r\n"));
    var line = await new StreamReader(tcp.GetStream()).ReadLineAsync();
    Check(line?.StartsWith("HTTP/1.1 400") == true, "invalid framing");
}
using var stalled = new TcpClient();
await stalled.ConnectAsync(server.Address);
server.Dispose();
state.PublishCatalog(ExampleCatalog());
Check(state.Items.Data == null, "retirement discards catalog and refuses stale publication");
try { await client.GetAsync("api/v1/status"); throw new Exception("still accepting"); }
catch (HttpRequestException) { checks++; }
state = new State(game);
state.Publish(world with { Name = "Different session" });
using var replacement = new Listener(state, Listener.Development, server.Address.Port, security);
await Request("v1/status", 401, bearer);
await Request("v1/items/0", 401, bearer);
await Request("v1/pair", 401, "Resume " + beforeRevoke);
await Request("v1/tab", 401, "Refresh " + nextTab);
var unused = replacement.Code;
replacement.Dispose();
using var rejoined = new Listener(new State(game), Listener.Development, server.Address.Port, security);
await Request("v1/pair", 401, "Pair " + unused);
await Request("v1/world", 401, bearer);
await SecurityChecks.Run(Check, game, world);
samples["pair"] = JsonSerializer.SerializeToElement(new { protocol = pair.GetProperty("protocol"), session = new string('A', 64) });
if (args.Length > 0) File.WriteAllText(args[0], JsonSerializer.Serialize(samples));
Console.WriteLine($"{checks} checks passed on .NET {Environment.Version}");
sealed class Clock : TimeProvider
{
    private long now;
    public override long GetTimestamp() => now;
    public void Advance(int seconds = 120) => now += TimestampFrequency * seconds;
}
