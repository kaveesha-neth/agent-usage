using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CodexUsage.Core;

public static class ClaudeUsageAdapter
{
    public static UsageSnapshot Parse(JsonElement root, DateTimeOffset now)
    {
        if (root.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Unexpected Claude usage shape");
        var buckets = new List<QuotaBucket>();
        foreach (var field in root.EnumerateObject())
        {
            if (field.Name != "five_hour" && !field.Name.StartsWith("seven_day", StringComparison.Ordinal)) continue;
            if (field.Value.ValueKind is JsonValueKind.Null) continue;
            if (field.Name != "five_hour" && field.Name != "seven_day" && UsageAdapter.Get(field.Value, "utilization").ValueKind == JsonValueKind.Undefined && UsageAdapter.Get(field.Value, "resets_at").ValueKind == JsonValueKind.Undefined) continue;
            var value = UsageAdapter.Get(field.Value, "utilization");
            double? used = value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var number) && double.IsFinite(number) && number >= 0 ? number : null;
            var reset = UsageAdapter.String(field.Value, "resets_at");
            long? seconds = DateTimeOffset.TryParse(reset, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var date) ? date.ToUnixTimeSeconds() : null;
            var name = field.Name == "five_hour" ? "Claude session" : field.Name == "seven_day" ? "Claude weekly (all models)" : "Claude weekly - " + UsageAdapter.Readable(field.Name["seven_day".Length..].TrimStart('_'));
            buckets.Add(new(field.Name, name, new[] { new QuotaWindow(field.Name, used, field.Name == "five_hour" ? 300 : 10080, seconds) }));
        }
        return new(now, buckets);
    }
}

// Read-only integration. Claude Code owns login and token renewal; secrets are never cached or logged.
public sealed class ClaudeUsageMonitor : IAsyncDisposable
{
    private readonly HttpClient http;
    private readonly bool ownsHttp;
    private string credentialsPath;
    private string? pendingCredentialsPath;
    private int accountChanged;
    private readonly CancellationTokenSource stop = new();
    private readonly SemaphoreSlim wake = new(0, 1);
    private Task? loop;
    private string? accountKey;
    private DateTimeOffset nextRead;
    private int failures;
    public MonitorView View { get; private set; } = new(null, "Connecting", false, "Reading Claude Code sign-in...", null);
    public event Action<MonitorView>? Changed;
    public ClaudeUsageMonitor(string? credentialsPath = null, HttpClient? http = null)
    {
        this.credentialsPath = credentialsPath ?? Path.Combine(Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR") is { Length: > 0 } folder ? folder : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude"), ".credentials.json");
        this.http = http ?? new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(20) };
        ownsHttp = http is null;
    }
    public void Start() => loop ??= RunAsync();
    public void Refresh() { try { wake.Release(); } catch (SemaphoreFullException) { } }
    public void AccountChanged(string? path = null)
    {
        if (path is not null) Interlocked.Exchange(ref pendingCredentialsPath, path);
        Interlocked.Exchange(ref accountChanged, 1);
        Refresh();
    }
    private void Publish(MonitorView value) { View = value; Changed?.Invoke(value); }
    private void Clear(string status, string detail) { accountKey = null; Publish(new(null, status, false, detail, null)); }
    public async Task PollAsync(CancellationToken ct = default)
    {
        if (Interlocked.Exchange(ref accountChanged, 0) != 0)
        {
            credentialsPath = Interlocked.Exchange(ref pendingCredentialsPath, null) ?? credentialsPath;
            nextRead = DateTimeOffset.MinValue; failures = 0;
            Clear("Checking account", "Reloading Claude Code sign-in...");
        }
        if (DateTimeOffset.UtcNow < nextRead) return;
        nextRead = DateTimeOffset.UtcNow.AddSeconds(30);
        try
        {
            if (!File.Exists(credentialsPath)) { Clear("Sign in required", "Choose Sign in to Claude Code in Settings, then complete the login window."); return; }
            using var credentials = JsonDocument.Parse(await File.ReadAllTextAsync(credentialsPath, ct));
            var oauth = UsageAdapter.Get(credentials.RootElement, "claudeAiOauth");
            var token = UsageAdapter.String(oauth, "accessToken");
            if (token is null) { Clear("Sign in required", "Claude subscription sign-in is required. API keys do not expose plan limits."); return; }
            var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
            if (accountKey != key) { Publish(new(null, "Connecting", false, "Claude Code sign-in changed; fetching usage...", null)); accountKey = key; }
            var plan = UsageAdapter.String(oauth, "subscriptionType");
            using var request = new HttpRequestMessage(HttpMethod.Get, "https://api.anthropic.com/api/oauth/usage");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            request.Headers.Add("anthropic-beta", "oauth-2025-04-20");
            request.Headers.UserAgent.ParseAdd("CodexUsageWidget/1.0");
            using var response = await http.SendAsync(request, ct);
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                Clear("Sign in required", "Claude usage access was denied. Open Claude Code to renew sign-in, then refresh."); return;
            }
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                var retry = response.Headers.RetryAfter;
                var delay = retry?.Delta ?? (retry?.Date is { } until ? until - DateTimeOffset.UtcNow : TimeSpan.FromMinutes(5));
                nextRead = DateTimeOffset.UtcNow.Add(delay < TimeSpan.FromMinutes(5) ? TimeSpan.FromMinutes(5) : delay);
                Publish(View with { Connection = "Rate limited", Stale = View.Snapshot is not null, Detail = "Claude usage service requested a cooldown. Retrying automatically." }); return;
            }
            response.EnsureSuccessStatusCode();
            using var data = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            var snapshot = ClaudeUsageAdapter.Parse(data.RootElement, DateTimeOffset.UtcNow);
            failures = 0;
            Publish(new(snapshot, "Connected", false, "Read-only Claude subscription usage. " + (snapshot.Buckets.Count == 0 ? "No quota windows returned." : "Credentials managed by Claude Code."), plan));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or HttpRequestException or InvalidDataException || e is OperationCanceledException && !ct.IsCancellationRequested)
        {
            nextRead = DateTimeOffset.UtcNow.AddMinutes(Math.Min(15, 3 * Math.Pow(2, Math.Min(failures++, 3))));
            Publish(View with { Connection = "Unavailable", Stale = View.Snapshot is not null, Detail = "Could not read Claude usage. Check Claude Code sign-in and network access. Retrying automatically." });
        }
    }
    private async Task RunAsync()
    {
        try
        {
            while (!stop.IsCancellationRequested)
            {
                await PollAsync(stop.Token);
                var delay = nextRead - DateTimeOffset.UtcNow;
                if (delay < TimeSpan.FromMinutes(3)) delay = TimeSpan.FromMinutes(3);
                await wake.WaitAsync(delay, stop.Token);
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
    }
    public async ValueTask DisposeAsync()
    {
        await stop.CancelAsync();
        if (loop is not null) await loop;
        if (ownsHttp) http.Dispose();
        stop.Dispose(); wake.Dispose();
    }
}
