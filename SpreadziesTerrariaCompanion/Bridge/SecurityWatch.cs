using System.Globalization;
using System.Net.Security;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace SpreadziesTerrariaCompanion.Bridge;

// A private build trusts only the development authority. The dashboard cannot select it.
internal sealed class SecurityWatch : IDisposable
{
    private const string Endpoint = "https://100.104.56.21:18443/status.json";
    private const string Certificate = "FC6DAB67D42578CC8D3061C9C58228A402E518AE25F423206A4F89B13737DCA3";
    private const string PublicKey = "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEjhQJ9lP9X/zsaj9vYYWKn96nooRglbNoCD2IetH0/Um9+TGn7CV2RUfR3/nmqFL2cYfEHuRdhaVFzpqCKQctwg==";
    private const int MaxBytes = 2048;
    private static readonly HttpClient Client = new(new HttpClientHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        UseProxy = false,
        ServerCertificateCustomValidationCallback = (_, cert, _, errors) =>
            cert != null && (errors & ~SslPolicyErrors.RemoteCertificateChainErrors) == 0
            && cert.GetCertHashString(HashAlgorithmName.SHA256) == Certificate
            && DateTime.UtcNow >= cert.NotBefore.ToUniversalTime()
            && DateTime.UtcNow < cert.NotAfter.ToUniversalTime()
    }) { Timeout = TimeSpan.FromSeconds(8), MaxResponseContentBufferSize = MaxBytes };

    private static async Task<byte[]> Fetch(CancellationToken token)
    {
        using var response = await Client.GetAsync(Endpoint, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength is not (> 0 and <= MaxBytes))
            throw new InvalidDataException();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        var bytes = new byte[(int)response.Content.Headers.ContentLength.Value];
        using var stream = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
        await stream.ReadExactlyAsync(bytes, timeout.Token).ConfigureAwait(false);
        return bytes;
    }

    private sealed record Decision(long Sequence, long Epoch, long Issued, long Expires, bool Stop);
    private readonly string history;
    private readonly byte[] publicKey;
    private readonly TimeProvider clock;
    private readonly Func<CancellationToken, Task<byte[]>> fetch;
    private readonly CancellationTokenSource ended = new();
    private readonly object gate = new();
    private readonly ITimer deadline;
    private Decision? current;
    private DateTimeOffset observed;
    private long timestamp;
    private TimeSpan lifetime;
    private static readonly TimeSpan SessionLimit = TimeSpan.FromHours(24);
    private long? pairedAt;
    private DateTimeOffset sessionExpires;
    private int disposed;

    public SecurityWatch(string directory) : this(Path.Combine(directory, "security-dev-v1.json"),
        Convert.FromBase64String(PublicKey), TimeProvider.System, Fetch) { }

    internal SecurityWatch(string history, byte[] publicKey, TimeProvider clock, Func<CancellationToken, Task<byte[]>> fetch)
    {
        this.history = history;
        this.publicKey = publicKey;
        this.clock = clock;
        this.fetch = fetch;
        deadline = clock.CreateTimer(_ => CheckDeadline(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    public CancellationToken Ended => ended.Token;
    public bool EmergencyStop { get; private set; }
    public bool SessionExpired { get; private set; }

    // Only the first code exchange starts the clock. Resuming and polling never renew it.
    internal void BindSession()
    {
        lock (gate)
        {
            if (ended.IsCancellationRequested || pairedAt.HasValue) return;
            pairedAt = clock.GetTimestamp();
            sessionExpires = clock.GetUtcNow() + SessionLimit;
            // The first manifest deadline is already earlier than the session limit.
        }
    }

    public bool Allowed
    {
        get
        {
            lock (gate)
            {
                if (ended.IsCancellationRequested || current == null) return false;
                if (Remaining() > TimeSpan.Zero) return true;
            }
            ended.Cancel();
            return false;
        }
    }

    // Use both clocks. A backward correction cannot buy more time, and sleep
    // counts even on platforms where the monotonic clock pauses during suspend.
    private TimeSpan Remaining()
    {
        static TimeSpan Earlier(TimeSpan a, TimeSpan b) => a < b ? a : b;

        var now = clock.GetUtcNow();
        if (now < observed) return TimeSpan.Zero;
        var manifest = Earlier(DateTimeOffset.FromUnixTimeSeconds(current!.Expires) - now,
            lifetime - clock.GetElapsedTime(timestamp));
        if (pairedAt is not long start) return manifest;

        var session = Earlier(sessionExpires - now, SessionLimit - clock.GetElapsedTime(start));
        if (session <= TimeSpan.Zero) SessionExpired = true;
        return Earlier(manifest, session);
    }

    private void CheckDeadline()
    {
        lock (gate)
        {
            if (ended.IsCancellationRequested || current == null) return;
            // A successful refresh can race with a previously scheduled callback.
            var remaining = Remaining();
            if (remaining > TimeSpan.Zero)
            {
                deadline.Change(remaining, Timeout.InfiniteTimeSpan);
                return;
            }
        }
        ended.Cancel();
    }

    private Decision Verify(byte[] document)
    {
        if (document.Length > MaxBytes) throw new InvalidDataException();
        using var json = JsonDocument.Parse(document, new JsonDocumentOptions { MaxDepth = 2 });
        var root = json.RootElement;
        if (root.EnumerateObject().Count() != 2) throw new InvalidDataException();
        string payload = root.GetProperty("payload").GetString() ?? throw new InvalidDataException();
        byte[] signature = root.GetProperty("signature").GetBytesFromBase64();
        using var key = ECDsa.Create();
        key.ImportSubjectPublicKeyInfo(publicKey, out _);
        if (!key.VerifyData(Encoding.UTF8.GetBytes(payload), signature, HashAlgorithmName.SHA256,
                DSASignatureFormat.Rfc3279DerSequence)) throw new InvalidDataException();

        var fields = payload.Split('|');
        if (fields.Length != 6 || fields[0] != "terraria-companion-dev-v1" || fields[5] is not ("allow" or "stop"))
            throw new InvalidDataException();
        static long Number(string value)
        {
            if (!long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out long n)
                || n.ToString(CultureInfo.InvariantCulture) != value) throw new InvalidDataException();
            return n;
        }
        var result = new Decision(Number(fields[1]), Number(fields[2]), Number(fields[3]), Number(fields[4]), fields[5] == "stop");
        if (result.Sequence == 0 || result.Expires <= result.Issued || result.Expires - result.Issued > 900)
            throw new InvalidDataException();
        return result;
    }

    // Persist the signed document itself so a corrupt or conflicting high-water mark fails closed.
    private void Remember(Decision next, byte[] document)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(history)!);
        using var fileLock = File.Open(history + ".lock", FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
        try
        {
            var previous = Verify(File.ReadAllBytes(history));
            if (next.Sequence < previous.Sequence || next.Epoch < previous.Epoch || next.Issued < previous.Issued)
                throw new InvalidDataException();
            if (next.Sequence == previous.Sequence)
            {
                if (next != previous) throw new InvalidDataException();
                return;
            }
        }
        catch (FileNotFoundException) { }
        string temp = history + ".tmp";
        using (var output = File.Open(temp, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            output.Write(document);
            output.Flush(true);
        }
        File.Move(temp, history, true);
    }

    internal async Task Refresh()
    {
        if (ended.IsCancellationRequested) return;
        try
        {
            byte[] bytes;
            try { bytes = await fetch(ended.Token).ConfigureAwait(false); }
            catch (Exception error) when (error is HttpRequestException or OperationCanceledException or EndOfStreamException)
            {
                // A transport failure can use only the time left on an existing decision.
                if (!Allowed) ended.Cancel();
                return;
            }

            var next = Verify(bytes);
            var now = clock.GetUtcNow();
            long seconds = now.ToUnixTimeSeconds();
            if (next.Issued > seconds || next.Expires <= seconds) throw new InvalidDataException();
            Remember(next, bytes);
            lock (gate)
            {
                if (ended.IsCancellationRequested) return;
                EmergencyStop = next.Stop || current != null && next.Epoch != current.Epoch;
                if (EmergencyStop || current != null && (Remaining() <= TimeSpan.Zero || next.Sequence < current.Sequence))
                    throw new InvalidDataException();
                if (current == next) return;
                observed = now;
                timestamp = clock.GetTimestamp();
                lifetime = DateTimeOffset.FromUnixTimeSeconds(next.Expires) - now;
                current = next;
                var remaining = Remaining();
                if (remaining <= TimeSpan.Zero) throw new InvalidDataException();
                deadline.Change(remaining, Timeout.InfiniteTimeSpan);
            }
        }
        catch (Exception) { ended.Cancel(); }
    }

    public async Task Start()
    {
        await Refresh().ConfigureAwait(false);
        if (Allowed) _ = Poll();
    }

    private async Task Poll()
    {
        try
        {
            while (!ended.IsCancellationRequested)
            {
                await Task.Delay(TimeSpan.FromMinutes(5), clock, ended.Token).ConfigureAwait(false);
                await Refresh().ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (ended.IsCancellationRequested) { }
        catch (Exception) { ended.Cancel(); }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0) return;
        ended.Cancel();
        deadline.Dispose();
    }
}
