using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using CodexUsage.Core;

if (args is ["--version"]) { Console.WriteLine("99.0.0 (Synthetic test CLI)"); return; }
if (args is ["--help"]) { Console.WriteLine("Commands:\n  auth    Manage authentication"); return; }
if (args is ["auth", "login"]) { await Task.Delay(TimeSpan.FromMinutes(1)); return; }
if (args.Contains("--fake-server")) { await FakeServer(); return; }
var passed = 0;
void Check(bool value, string name) { if (!value) throw new Exception("FAIL: " + name); Console.WriteLine("PASS: " + name); passed++; }
UsageSnapshot Parse(string json) { using var d = JsonDocument.Parse(json); return UsageAdapter.Parse(d.RootElement, DateTimeOffset.FromUnixTimeSeconds(1700000000)); }
var multi = Parse("""
{"rateLimitsByLimitId":{"codex":{"limitId":"codex","limitName":"General","primary":{"usedPercent":38.125,"windowDurationMins":300,"resetsAt":1700003600},"secondary":{"usedPercent":110,"windowDurationMins":10080,"resetsAt":1700600000}},"other_id":{"limitName":null,"primary":{"usedPercent":0,"resetsAt":0}},"unknown":null},"rateLimits":{"limitId":"codex","primary":{"usedPercent":99}}}
""");
Check(multi.Buckets.Count == 3, "Multiple buckets; legacy mirror deduplicated; null bucket retained");
Check(multi.Buckets[0].Name == "General" && multi.Buckets[1].Name == "Other Id", "Supplied name preferred and ID label derived");
Check(multi.Buckets[0].Windows.Count == 2, "Primary and secondary windows retained");
var w = multi.Buckets[0].Windows[0];
Check(w.UsedPercent == 38.125 && w.RemainingPercent == 61.875, "Fractional percentage preserved without counts");
Check(multi.Buckets[0].Windows[1].RemainingPercent == 0, "Remaining clamped at zero for over-limit usage");
Check(multi.Buckets[1].Windows[0].UsedPercent == 0 && multi.Buckets[1].Windows[0].ResetUtc == DateTimeOffset.UnixEpoch, "Explicit zero is meaningful");
Check(w.ResetUtc == DateTimeOffset.FromUnixTimeSeconds(1700003600), "Unix seconds converted correctly");
var nulls = Parse("""{"rateLimits":{"limitId":"nulls","primary":{"usedPercent":null,"windowDurationMins":null,"resetsAt":null},"secondary":null}}""");
var n = nulls.Buckets[0].Windows[0];
Check(n.UsedPercent is null && n.RemainingPercent is null && n.ResetUtc is null && n.ResetLocal(TimeZoneInfo.Utc) == "Unavailable", "Null values remain unavailable, never zero");
Check(nulls.Buckets[0].Windows.Count == 1, "Absent secondary not fabricated");
var unknown = Parse("""{"rateLimitsByLimitId":{"future":{"primary":{"usedPercent":"42","windowDurationMins":{},"resetsAt":1.5,"futureMetric":100},"secondary":"changed"}}}""");
Check(unknown.Buckets[0].Windows.All(x => x.UsedPercent is null && x.ResetUtc is null), "Changed field types fail closed to unavailable");
Check(Parse("""{"rateLimitsByLimitId":{}}""").Buckets.Count == 0, "Honest empty map");
Check(Parse("""{"rateLimits":null,"rateLimitsByLimitId":null}""").Buckets.Count == 0, "Null bucket collections produce honest empty state");
Check(new QuotaWindow("primary", null, null, long.MaxValue).ResetUtc is null, "Out-of-range timestamp is unavailable");
Check(w.DurationLabel == "5-hour window" && multi.Buckets[0].Windows[1].DurationLabel == "1 week window", "Duration derives from server minutes");
Check(w.Countdown(DateTimeOffset.FromUnixTimeSeconds(1700003601)) == "Refreshing…", "Expired reset never invents recovered usage");
var zone = TimeZoneInfo.FindSystemTimeZoneById(OperatingSystem.IsWindows() ? "Eastern Standard Time" : "America/New_York");
var before = new QuotaWindow("primary", 10, 60, new DateTimeOffset(2026, 3, 8, 6, 59, 0, TimeSpan.Zero).ToUnixTimeSeconds());
var after = before with { ResetsAt = before.ResetsAt + 120 };
Check(TimeZoneInfo.ConvertTime(before.ResetUtc!.Value, zone).Hour == 1 && TimeZoneInfo.ConvertTime(after.ResetUtc!.Value, zone).Hour == 3, "Spring daylight-saving gap conversion");
var fall1 = new DateTimeOffset(2026, 11, 1, 5, 30, 0, TimeSpan.Zero); var fall2 = fall1.AddHours(1);
Check(TimeZoneInfo.ConvertTime(fall1, zone).Hour == 1 && TimeZoneInfo.ConvertTime(fall2, zone).Hour == 1 && TimeZoneInfo.ConvertTime(fall1, zone).Offset != TimeZoneInfo.ConvertTime(fall2, zone).Offset, "Fall repeated local hour retains distinct offsets");
Check(TimeZoneInfo.ConvertTime(w.ResetUtc!.Value, TimeZoneInfo.CreateCustomTimeZone("test", TimeSpan.FromMinutes(330), "test", "test")).Offset == TimeSpan.FromMinutes(330), "Half-hour local timezone conversion");
var state = new UsageState(); state.Success(multi); state.Failure();
Check(state.Snapshot == multi && state.IsStale(multi.FetchedAt.AddMinutes(1)), "Outage retains timestamped stale snapshot");
state.Success(multi); Check(!state.Stale && state.Connection == "Connected", "Successful reconnect clears stale state");
Check(state.IsStale(multi.FetchedAt.AddMinutes(7)), "Silent connection becomes stale after freshness threshold");
state.Clear("Sign in required"); Check(state.Snapshot is null, "Sign-out clears cached view");
Check(RetryPolicy.Delay(0, 0) >= TimeSpan.FromSeconds(.8) && RetryPolicy.Delay(7, 1) <= TimeSpan.FromSeconds(144) && RetryPolicy.Delay(2, 0) < RetryPolicy.Delay(2, 1), "Bounded exponential retry and jitter");
// Claude quota parsing and read-only HTTP behavior use synthetic credentials only.
using (var json = JsonDocument.Parse("""{"five_hour":{"utilization":32.5,"resets_at":"2026-12-11T18:20:00+00:00"},"seven_day":{"utilization":101,"resets_at":null},"seven_day_sonnet":null,"seven_day_opus":{"utilization":"4","resets_at":"invalid"},"seven_day_breakdown":{"rows":[]},"extra_usage":{"utilization":99}}"""))
{
    var claude = ClaudeUsageAdapter.Parse(json.RootElement, DateTimeOffset.UtcNow);
    Check(claude.Buckets.Count == 3, "Claude retains session, weekly and model quotas, excludes breakdown and billing");
    Check(claude.Buckets[0].Windows[0].RemainingPercent == 67.5 && claude.Buckets[0].Windows[0].WindowDurationMins == 300, "Claude utilization is percent used, preserves fractions");
    Check(claude.Buckets[0].Windows[0].ResetUtc == new DateTimeOffset(2026, 12, 11, 18, 20, 0, TimeSpan.Zero), "Claude ISO reset converted to UTC");
    Check(claude.Buckets[1].Windows[0].RemainingPercent == 0 && claude.Buckets[1].Windows[0].WindowDurationMins == 10080, "Claude over-limit weekly quota clamps remaining to zero");
    Check(claude.Buckets[2].Windows[0].UsedPercent is null && claude.Buckets[2].Windows[0].ResetUtc is null, "Claude malformed values stay unavailable");
}
Check(ClaudeCodeCli.SupportsAuthCommands("Commands:\n  auth [options] Manage authentication\n  doctor Check health"), "Claude CLI detects modern auth commands from help");
Check(!ClaudeCodeCli.SupportsAuthCommands("Options:\n  --auth-token token\nCommands:\n  setup-token Set up authentication"), "Claude CLI does not invent auth subcommands for older installations");
var syntheticConfig = Path.Combine(Path.GetTempPath(), "Claude config with spaces & symbols");
foreach (var modern in new[] { true, false })
    foreach (var action in new[] { ClaudeAccountAction.Login, ClaudeAccountAction.Logout })
    {
        var launch = ClaudeCodeCli.AccountStartInfo(new("C:/synthetic path/claude.exe", "test", modern), syntheticConfig, Path.GetTempPath(), action);
        Check(!launch.UseShellExecute && !launch.CreateNoWindow && !launch.RedirectStandardOutput && !launch.RedirectStandardInput, "Claude account action owns a visible interactive window: " + modern + " " + action);
        Check(launch.Environment["CLAUDE_CONFIG_DIR"] == Path.GetFullPath(syntheticConfig), "Claude account action and usage reader share configuration: " + modern + " " + action);
        Check(launch.ArgumentList.SequenceEqual(modern ? new[] { "auth", action == ClaudeAccountAction.Login ? "login" : "logout" } : new[] { action == ClaudeAccountAction.Login ? "/login" : "/logout" }), "Claude account arguments select supported commands without shell interpolation: " + modern + " " + action);
    }
var rejectedAction = false;
try { ClaudeCodeCli.AccountStartInfo(new("synthetic.exe", "test", true), syntheticConfig, Path.GetTempPath(), (ClaudeAccountAction)99); }
catch (ArgumentOutOfRangeException) { rejectedAction = true; }
Check(rejectedAction, "Claude account launcher rejects unsupported actions");
var fixtureCli = Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? "CodexUsage.Tests.exe" : "CodexUsage.Tests");
var inspectedFixture = await ClaudeCodeCli.InspectAsync(fixtureCli);
Check(inspectedFixture.SupportsAuthCommands && inspectedFixture.Version == "99.0.0 (Synthetic test CLI)", "Claude installation inspection probes help and version without model requests");
var fixtureStart = ClaudeCodeCli.AccountStartInfo(inspectedFixture, syntheticConfig, Path.GetTempPath(), ClaudeAccountAction.Login);
fixtureStart.CreateNoWindow = true;
using (var fixtureProcess = Process.Start(fixtureStart)!)
{
    fixtureProcess.Kill(true);
    await fixtureProcess.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
    Check(fixtureProcess.HasExited, "Cancelling an owned Claude account process terminates the synthetic login");
}
var credentialFile = Path.Combine(Path.GetTempPath(), "claude-widget-tests-" + Guid.NewGuid().ToString("N"));
try
{
    await File.WriteAllTextAsync(credentialFile, """{"claudeAiOauth":{"accessToken":"synthetic-test-token","subscriptionType":"pro"}}""");
    foreach (var code in new[] { System.Net.HttpStatusCode.OK, System.Net.HttpStatusCode.Unauthorized, System.Net.HttpStatusCode.Forbidden, System.Net.HttpStatusCode.TooManyRequests, System.Net.HttpStatusCode.InternalServerError })
    {
        var handler = new ClaudeHandler(code);
        using var http = new HttpClient(handler);
        await using var claudeMonitor = new ClaudeUsageMonitor(credentialFile, http);
        await claudeMonitor.PollAsync();
        Check(handler.Requests == 1 && handler.ValidRequest, "Claude sends authenticated usage GET only: " + code);
        Check(code == System.Net.HttpStatusCode.OK ? claudeMonitor.View.Snapshot?.Buckets[0].Windows[0].RemainingPercent == 68 : claudeMonitor.View.Snapshot is null, "Claude success or honest unavailable state: " + code);
        Check(code is not (System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden) || claudeMonitor.View.Connection == "Sign in required", "Claude authentication failures require CLI sign-in: " + code);
        await claudeMonitor.PollAsync();
        Check(handler.Requests == 1, "Claude repeated refresh respects minimum interval/cooldown: " + code);
        Check(!claudeMonitor.View.Detail.Contains("synthetic-test-token"), "Claude diagnostics exclude credentials: " + code);
    }
    using var missingHttp = new HttpClient(new ClaudeHandler(System.Net.HttpStatusCode.OK));
    await using var missingMonitor = new ClaudeUsageMonitor(credentialFile + ".missing", missingHttp);
    await missingMonitor.PollAsync();
    Check(missingMonitor.View.Connection == "Sign in required" && missingMonitor.View.Snapshot is null, "Missing Claude credentials request sign-in without fabricated quota");
    using var changingHttp = new HttpClient(new ClaudeHandler(System.Net.HttpStatusCode.OK));
    await using var changingMonitor = new ClaudeUsageMonitor(credentialFile, changingHttp);
    await changingMonitor.PollAsync();
    Check(changingMonitor.View.Snapshot is not null, "Claude account-change test starts with a valid snapshot");
    changingMonitor.AccountChanged(credentialFile + ".new-account");
    await changingMonitor.PollAsync();
    Check(changingMonitor.View.Snapshot is null && changingMonitor.View.Connection == "Sign in required", "Claude configuration/account change clears previous quota immediately and reloads credentials");
    Check((await File.ReadAllTextAsync(credentialFile)).Contains("synthetic-test-token"), "Claude credentials remain unchanged");
}
finally { File.Delete(credentialFile); }
var file = Path.Combine(Path.GetTempPath(), "codex-widget-tests-" + Guid.NewGuid().ToString("N"));
ProcessStartInfo FakeStart()
{
    var start = new ProcessStartInfo(Environment.ProcessPath!);
    if (Path.GetFileNameWithoutExtension(Environment.ProcessPath)!.Equals("dotnet", StringComparison.OrdinalIgnoreCase)) start.ArgumentList.Add(Assembly.GetExecutingAssembly().Location);
    start.ArgumentList.Add("--fake-server"); return start;
}
await using (var rpc = new AppServerClient())
{
    var notification = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
    rpc.Notification += (method, _) => { if (method == "account/rateLimits/updated") notification.TrySetResult(true); };
    await rpc.StartAsync(FakeStart(), default);
    var account = await rpc.RequestAsync("account/read"); Check(UsageAdapter.String(UsageAdapter.Get(account, "account"), "type") == "chatgpt", "Stdio initialize and initialized handshake");
    var limits = await rpc.RequestAsync("account/rateLimits/read"); Check(UsageAdapter.Parse(limits, DateTimeOffset.UtcNow).Buckets.Count == 2, "JSONL response correlation");
    Check(await notification.Task.WaitAsync(TimeSpan.FromSeconds(5)), "Rate-limit update notification dispatched");
    foreach (var blocked in new[] { "thread/start", "turn/start", "account/rateLimitResetCredit/consume", "account/sendAddCreditsNudgeEmail", "credits/purchase" })
    {
        var rejected = false; try { await rpc.RequestAsync(blocked); } catch (InvalidOperationException) { rejected = true; }
        Check(rejected, "Read-only method allowlist blocks " + blocked);
    }
    var keyRejected = false; try { await rpc.RequestAsync("account/login/start", new { type = "apiKey" }); } catch (InvalidOperationException) { keyRejected = true; }
    Check(keyRejected, "API-key login blocked");
}
// Actual monitor transport replacement after a pipe EOF, not merely a state mock.
var starts = 0;
await using (var monitor = new UsageMonitor(() => { Interlocked.Increment(ref starts); return FakeStart(); }, file))
{
    var connected = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
    monitor.Changed += value => { if (value.Connection == "Connected" && starts >= 2) connected.TrySetResult(true); };
    monitor.Start();
    Check(await connected.Task.WaitAsync(TimeSpan.FromSeconds(15)), "Monitor reconnects and reinitializes after server EOF");
    Check(monitor.View.Snapshot?.Buckets.Count == 2 && !monitor.View.Stale, "Reconnect fetches full snapshot and clears stale status");
}
try { File.Delete(file); } catch (IOException) { }
Console.WriteLine($"\n{passed} checks passed.");

static async Task FakeServer()
{
    var initialized = false; var reads = 0;
    while (await Console.In.ReadLineAsync() is { } line)
    {
        using var d = JsonDocument.Parse(line); var e = d.RootElement; var method = UsageAdapter.String(e, "method");
        if (method == "initialized") { initialized = true; continue; }
        var id = UsageAdapter.Get(e, "id").Clone();
        object result = new { };
        if (method != "initialize" && !initialized) { Console.WriteLine(JsonSerializer.Serialize(new { id, error = new { code = -32000, message = "Not initialized" } })); continue; }
        if (method == "account/read") result = new { account = new { type = "chatgpt", email = "synthetic@example.invalid", planType = "plus" } };
        if (method == "account/rateLimits/read")
        {
            result = new { rateLimitsByLimitId = new { codex = new { primary = new { usedPercent = 7.5, windowDurationMins = 300, resetsAt = 4102444800L } }, extra = new { secondary = new { usedPercent = 42, windowDurationMins = 60, resetsAt = 4102444800L } } } };
        }
        Console.WriteLine(JsonSerializer.Serialize(new { id, result }));
        if (method == "account/rateLimits/read")
        {
            Console.WriteLine("{\"method\":\"account/rateLimits/updated\",\"params\":{\"rateLimits\":{\"limitId\":\"codex\",\"primary\":{\"usedPercent\":8}}}}");
            if (++reads >= 2) return; // Notification asks for reconciliation, then exercise EOF.
        }
    }
}

sealed class ClaudeHandler(System.Net.HttpStatusCode code) : HttpMessageHandler
{
    public int Requests { get; private set; }
    public bool ValidRequest { get; private set; }
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests++;
        ValidRequest = request.Method == HttpMethod.Get && request.RequestUri?.AbsoluteUri == "https://api.anthropic.com/api/oauth/usage"
            && request.Headers.Authorization?.ToString() == "Bearer synthetic-test-token"
            && request.Headers.GetValues("anthropic-beta").Single() == "oauth-2025-04-20";
        return Task.FromResult(new HttpResponseMessage(code) { Content = new StringContent("""{"five_hour":{"utilization":32,"resets_at":"2026-12-11T18:20:00Z"}}""") });
    }
}
