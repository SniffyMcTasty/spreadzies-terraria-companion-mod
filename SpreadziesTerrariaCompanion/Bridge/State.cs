using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace SpreadziesTerrariaCompanion.Bridge;

public record Entry(string Id, string Name, string Version);
public record Game(int Protocol, string Companion, string Terraria, string Loader, ImmutableArray<Entry> Mods);
public record World(string Name, string Mode, string Difficulty, bool Hardmode, bool Eye, bool Skeletron, bool MoonLord);
public record Snapshot(int Protocol, long Revision, World? World);

public sealed class State(Game game)
{
    public const int Protocol = 1;
    public Game Game { get; } = game;
    private volatile Snapshot current = new(Protocol, 1, null);
    public Snapshot Current => current;

    // A background security deadline can retire this store during a game update.
    private readonly object gate = new();
    private bool retired;
    private Catalog? catalog;
    private bool catalogFailed;

    internal (Catalog? Data, bool Failed) Items
    {
        get { lock (gate) return (catalog, catalogFailed); }
    }

    internal void PublishCatalog(Catalog? result)
    {
        lock (gate)
        {
            if (retired || catalog != null || catalogFailed) return;
            catalog = result;
            catalogFailed = result == null;
        }
    }

    public void Publish(World? world)
    {
        lock (gate)
        {
            var prior = current;
            if (!retired && prior.World != world) current = new(Protocol, prior.Revision + 1, world);
        }
    }

    internal void Retire()
    {
        lock (gate)
        {
            retired = true;
            catalog = null;
            current = new(Protocol, current.Revision + 1, null);
        }
    }
}

public readonly record struct PairingStatus(string? Code, int SecondsLeft, bool Paired);

internal sealed class Access(TimeProvider clock)
{
    private readonly object gate = new();
    private readonly long issued = clock.GetTimestamp();
    private string? code = Convert.ToHexString(RandomNumberGenerator.GetBytes(6));
    private string? session;
    private int failures;
    private string? resumeTicket;
    private long resumeIssued;
    // Independent of the short-lived Reopen dashboard ticket. Cap abandoned
    // tab handles without relying on browser close notifications.
    private readonly List<string> tabs = [];
    private const int MaxTabs = 64;

    public PairingStatus Status
    {
        get
        {
            lock (gate)
            {
                int remaining = Math.Max(0, (int)Math.Ceiling(120 - clock.GetElapsedTime(issued).TotalSeconds));
                if (remaining == 0) code = null;
                return new(code, code == null ? 0 : remaining, session != null);
            }
        }
    }

    public string? Code => Status.Code;

    // Serialize dismissal with redemption: whichever wins determines whether the session survives.
    public bool CancelIfUnpaired()
    {
        lock (gate)
        {
            if (session != null) return false;
            code = null;
            return true;
        }
    }

    public string? IssueResumeTicket()
    {
        lock (gate)
        {
            if (session == null) return null;
            resumeIssued = clock.GetTimestamp();
            return resumeTicket = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        }
    }

    private static bool Matches(string? secret, string prefix, string supplied) =>
        secret != null && CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(prefix + secret), Encoding.ASCII.GetBytes(supplied));

    public (int Status, object Body) Pair(string auth)
    {
        lock (gate)
        {
            if (auth.StartsWith("Resume ", StringComparison.Ordinal))
            {
                if (session == null || clock.GetElapsedTime(resumeIssued) >= TimeSpan.FromSeconds(60)
                    || !Matches(resumeTicket, "Resume ", auth))
                    return (401, new { protocol = State.Protocol, error = "unauthorized" });
                resumeTicket = null;
                return (200, new { protocol = State.Protocol, session });
            }
            if (failures >= 5) return (429, new { protocol = State.Protocol, error = "limited" });
            if (!Matches(Code, "Pair ", auth))
            {
                if (++failures >= 5) code = null;
                return (401, new { protocol = State.Protocol, error = "unauthorized" });
            }
            code = null;
            session = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            return (200, new { protocol = State.Protocol, session });
        }
    }

    public bool Allows(string auth) { lock (gate) return Matches(session, "Bearer ", auth); }

    public (int Status, object Body) Tab(string auth)
    {
        lock (gate)
        {
            if (!Matches(session, "Bearer ", auth))
            {
                int index = tabs.FindIndex(ticket => Matches(ticket, "Refresh ", auth));
                if (session == null || index < 0)
                    return (401, new { protocol = State.Protocol, error = "unauthorized" });
                tabs.RemoveAt(index);
            }
            string tab = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            if (tabs.Count == MaxTabs) tabs.RemoveAt(0);
            tabs.Add(tab);
            return (200, new { protocol = State.Protocol, session, tab });
        }
    }

    public void Revoke()
    {
        lock (gate)
        {
            tabs.Clear();
            code = session = resumeTicket = null;
        }
    }
}
