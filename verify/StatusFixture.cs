using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SpreadziesTerrariaCompanion.Bridge;

internal sealed class StatusFixture : IDisposable
{
    private readonly ECDsa signer = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private readonly string directory = Directory.CreateTempSubdirectory("companion-security-").FullName;
    public string History => Path.Combine(directory, "status.json");
    public TestClock Clock { get; } = new();
    public int Requests;
    public int Sequence = 1;
    public int Epoch;
    public int Lifetime = 900;
    public int IssuedOffset;
    public bool Stop, Offline;
    public byte[]? Override;

    public byte[] Sign()
    {
        long issued = Clock.GetUtcNow().ToUnixTimeSeconds() + IssuedOffset;
        string payload = $"terraria-companion-dev-v1|{Sequence}|{Epoch}|{issued}|{issued + Lifetime}|{(Stop ? "stop" : "allow")}";
        var signature = signer.SignData(Encoding.ASCII.GetBytes(payload), HashAlgorithmName.SHA256,
            DSASignatureFormat.Rfc3279DerSequence);
        return JsonSerializer.SerializeToUtf8Bytes(new { payload, signature });
    }

    public SecurityWatch Watch() => new(History, signer.ExportSubjectPublicKeyInfo(), Clock, _ =>
    {
        Interlocked.Increment(ref Requests);
        if (Offline) throw new HttpRequestException();
        return Task.FromResult(Override ?? Sign());
    });

    public void Dispose()
    {
        signer.Dispose();
        Directory.Delete(directory, true);
    }
}

// Advance game-independent deadlines and Task.Delay without waiting in real time.
internal sealed class TestClock : TimeProvider
{
    private long seconds;
    private readonly List<Alarm> alarms = [];
    public override DateTimeOffset GetUtcNow() => DateTimeOffset.FromUnixTimeSeconds(1800000000 + seconds);
    public override long GetTimestamp() => seconds * TimestampFrequency;

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan due, TimeSpan period)
    {
        var alarm = new Alarm(this, callback, state);
        alarm.Change(due, period);
        return alarm;
    }

    public bool PollPending
    {
        get { lock (alarms) return alarms.Any(a => a.Due == seconds + 300); }
    }

    public void Advance(int elapsed, bool runTimers = true)
    {
        seconds += elapsed;
        if (!runTimers) return;
        Alarm[] ready;
        lock (alarms) ready = alarms.Where(x => x.Due <= seconds).ToArray();
        foreach (var alarm in ready) alarm.Fire();
    }

    private sealed class Alarm(TestClock clock, TimerCallback callback, object? state) : ITimer
    {
        public double Due { get; private set; }
        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            lock (clock.alarms)
            {
                clock.alarms.Remove(this);
                if (dueTime != Timeout.InfiniteTimeSpan)
                {
                    Due = clock.seconds + dueTime.TotalSeconds;
                    clock.alarms.Add(this);
                }
                return true;
            }
        }
        public void Fire() { Dispose(); callback(state); }
        public void Dispose() { lock (clock.alarms) clock.alarms.Remove(this); }
        public ValueTask DisposeAsync() { Dispose(); return ValueTask.CompletedTask; }
    }
}
