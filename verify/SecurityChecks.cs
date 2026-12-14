using System.Net.Sockets;
using System.Text;
using SpreadziesTerrariaCompanion.Bridge;

internal static class SecurityChecks
{
    public static async Task Run(Action<bool, string> check, Game game, World world)
    {
        await VerifySessionLimit(check, game, world, runTimers: true);
        await VerifySessionLimit(check, game, world, runTimers: false);

        using (var test = new StatusFixture())
        {
            using var grant = test.Watch();
            await grant.Start();
            using var server = new Listener(new State(game), Listener.Development, 0, grant, test.Clock);
            var doc = Encoding.UTF8.GetString(test.Sign()).Replace("|allow", "|stop");
            test.Override = Encoding.UTF8.GetBytes(doc);
            await grant.Refresh();
            check(!grant.Allowed && !grant.EmergencyStop && server.Code == null, "tampering cancels even a pending code");
        }

        foreach (var failure in new[] { "offline", "wrong key", "bad JSON", "future", "expired", "overlong", "stop", "corrupt history" })
        {
            using var test = new StatusFixture();
            using var other = new StatusFixture();
            switch (failure)
            {
                case "offline": test.Offline = true; break;
                case "wrong key": test.Override = other.Sign(); break;
                case "bad JSON": test.Override = "{}"u8.ToArray(); break;
                case "future": test.IssuedOffset = 1; break;
                case "expired": test.IssuedOffset = -900; break;
                case "overlong": test.Lifetime = 901; break;
                case "stop": test.Stop = true; break;
                case "corrupt history": File.WriteAllText(test.History, "{}"); break;
            }
            using var watch = test.Watch();
            await watch.Start();
            check(!watch.Allowed && watch.Ended.IsCancellationRequested, failure);
        }

        using (var test = new StatusFixture())
        {
            var old = test.Sign();
            test.Sequence++;
            using var grant = test.Watch();
            await grant.Start();
            check(grant.Allowed, "valid initial decision");
            test.Override = old;
            using var restart = test.Watch();
            await restart.Start();
            check(!restart.Allowed, "signed rollback denied after restart");
            test.Override = null;
            test.Lifetime--;
            await grant.Refresh();
            check(!grant.Allowed, "same sequence with changed payload");
        }

        using (var test = new StatusFixture())
        {
            test.Lifetime = 120;
            test.Override = test.Sign();
            using var grant = test.Watch();
            await grant.Start();
            test.Clock.Advance(30);
            await grant.Refresh();
            test.Offline = true;
            await grant.Refresh();
            check(grant.Allowed, "temporary outage with valid status");
            test.Clock.Advance(90);
            check(grant.Ended.IsCancellationRequested, "expiry between polls, no extension from duplicate");
        }

        using (var test = new StatusFixture())
        {
            using var grant = test.Watch();
            await grant.Start();
            test.Sequence++;
            test.Epoch++;
            await grant.Refresh();
            check(!grant.Allowed, "missed emergency stop still ends previous authorization");
        }

        using (var test = new StatusFixture())
        {
            using var grant = test.Watch();
            await grant.Start();
            var data = new State(game);
            data.Publish(world);
            using var server = new Listener(data, Listener.Development, 0, grant, test.Clock);
            using var http = new HttpClient { BaseAddress = new Uri("http://" + server.Address) };
            async Task<bool> Pair(string authorization)
            {
                using var req = new HttpRequestMessage(HttpMethod.Post, "/api/v1/pair");
                req.Headers.Add("Origin", Listener.Development);
                req.Headers.Add("Authorization", authorization);
                using var response = await http.SendAsync(req);
                return response.IsSuccessStatusCode;
            }
            check(await Pair("Pair " + server.Code), "pair while allowed");
            for (int i = 1; i <= 14; i++)
            {
                test.Sequence++;
                test.Clock.Advance(300);
                check(SpinWait.SpinUntil(() => test.Clock.PollPending, 3000) && test.Requests == i + 1 && grant.Allowed,
                    "five-minute polling without a game tick or tab");
            }
            var ticket = server.IssueResumeTicket();
            check(ticket != null && await Pair("Resume " + ticket), "reopen after 70 minutes");
            using var pending = new TcpClient();
            await pending.ConnectAsync(server.Address);
            await pending.GetStream().WriteAsync(Encoding.ASCII.GetBytes("GET /api/v1/world HTTP/1.1\r\n"));
            test.Sequence++;
            test.Epoch++;
            test.Stop = true;
            test.Clock.Advance(300);
            check(SpinWait.SpinUntil(() => data.Current.World == null, 3000), "global stop shuts down while idle");
            data.Publish(world);
            check(data.Current.World == null, "late publisher cannot refill retired snapshots");
            check(grant.EmergencyStop, "independent emergency notification");
            check(!server.Pairing.Paired && server.IssueResumeTicket() == null, "no reopening while blocked");
            try
            {
                int n = await pending.GetStream().ReadAsync(new byte[1]).AsTask().WaitAsync(TimeSpan.FromSeconds(2));
                check(n == 0, "pending request closed");
            }
            catch (IOException) { check(true, "pending connection reset"); }
            test.Sequence++;
            test.Stop = false;
            await grant.Refresh();
            check(!grant.Allowed, "recovery cannot restore the grant");
            using var fresh = test.Watch();
            await fresh.Start();
            check(fresh.Allowed && !server.Pairing.Paired, "recovery permits a fresh pairing only");
        }
    }

    private static async Task VerifySessionLimit(Action<bool, string> check, Game game, World world, bool runTimers)
    {
        using var test = new StatusFixture();
        using var watch = test.Watch();
        // Supply signed updates manually to isolate the grant deadline from the polling schedule.
        await watch.Refresh();
        var data = new State(game);
        data.Publish(world);
        using var listener = new Listener(data, Listener.Development, 0, watch, test.Clock);
        using var http = new HttpClient { BaseAddress = new Uri("http://" + listener.Address) };
        async Task<string> Redeem(string authorization)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/pair");
            request.Headers.Add("Origin", Listener.Development);
            request.Headers.Add("Authorization", authorization);
            using var response = await http.SendAsync(request);
            response.EnsureSuccessStatusCode();
            using var json = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            return json.RootElement.GetProperty("session").GetString()!;
        }

        test.Clock.Advance(45);
        var first = await Redeem("Pair " + listener.Code);
        const int day = 24 * 60 * 60;
        const int interval = 10 * 60;
        for (int elapsed = interval; elapsed < day; elapsed += interval)
        {
            test.Clock.Advance(interval);
            test.Sequence++;
            await watch.Refresh();
        }
        test.Clock.Advance(interval - 30);
        var resumed = await Redeem("Resume " + listener.IssueResumeTicket());
        check(first == resumed, "reopen during last minute keeps the original grant");
        test.Sequence++;
        await watch.Refresh();
        test.Clock.Advance(29);
        var outstanding = listener.IssueResumeTicket();
        check(outstanding != null && listener.Pairing.Paired, "grant still valid one second before 24 hours");

        test.Clock.Advance(1, runTimers);
        if (runTimers)
            check(watch.Ended.IsCancellationRequested, "absolute deadline fires without a browser or game update");
        else
            check(listener.IssueResumeTicket() == null, "request path enforces the limit before a delayed callback");
        check(watch.SessionExpired && !watch.Allowed && !listener.Pairing.Paired && data.Current.World == null,
            "signed refresh and resume cannot extend a 24-hour session");

        listener.Dispose();
        test.Sequence++;
        using var fresh = test.Watch();
        await fresh.Refresh();
        using var replacement = new Listener(new State(game), Listener.Development, listener.Address.Port, fresh, test.Clock);
        using var oldTicket = new HttpRequestMessage(HttpMethod.Post, "/api/v1/pair");
        oldTicket.Headers.Add("Origin", Listener.Development);
        oldTicket.Headers.Add("Authorization", "Resume " + outstanding);
        using var denied = await http.SendAsync(oldTicket);
        check(denied.StatusCode == System.Net.HttpStatusCode.Unauthorized, "outstanding ticket dies at session cutoff");
        check(first != await Redeem("Pair " + replacement.Code), "fresh consent starts a new grant in the same world");
    }
}
