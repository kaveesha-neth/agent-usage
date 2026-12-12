using System.Diagnostics;
using System.Text.RegularExpressions;

namespace CodexUsage.Core;

public sealed record ClaudeInstallation(string Executable, string Version, bool SupportsAuthCommands);
public enum ClaudeAccountAction { Login, Logout }

public static class ClaudeCodeCli
{
    public static string ConfigDirectory(string? configured = null) => Path.GetFullPath(
        !string.IsNullOrWhiteSpace(configured) ? configured :
        Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR") is { Length: > 0 } folder ? folder :
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude"));

    public static string FindExecutable(string? configured = null)
    {
        if (!string.IsNullOrWhiteSpace(configured))
        {
            if (File.Exists(configured) && Path.GetExtension(configured).Equals(".exe", StringComparison.OrdinalIgnoreCase)) return Path.GetFullPath(configured);
            throw new IOException("Select a native claude.exe in Claude Code settings.");
        }
        var directories = new[] { Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "bin") }
            .Concat((Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator));
        foreach (var dir in directories)
        {
            if (string.IsNullOrWhiteSpace(dir)) continue;
            var path = Path.Combine(dir.Trim('"'), "claude.exe");
            if (File.Exists(path)) return Path.GetFullPath(path);
        }
        throw new IOException("Claude Code was not found. Install the native Windows CLI or choose claude.exe in Settings.");
    }

    public static bool SupportsAuthCommands(string help) => Regex.IsMatch(help, @"^\s+auth(?:\s|$)", RegexOptions.Multiline);

    public static async Task<ClaudeInstallation> InspectAsync(string executable, CancellationToken ct = default)
    {
        var version = (await ReadAsync(executable, "--version", ct)).Trim();
        if (!Regex.IsMatch(version, @"^\d+\.\d+\.\d+[^\r\n]*$")) version = "Version unavailable";
        return new(executable, version, SupportsAuthCommands(await ReadAsync(executable, "--help", ct)));
    }

    private static async Task<string> ReadAsync(string executable, string argument, CancellationToken ct)
    {
        using var process = new Process { StartInfo = new ProcessStartInfo(executable) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true } };
        process.StartInfo.ArgumentList.Add(argument);
        process.Start();
        var output = process.StandardOutput.ReadToEndAsync(ct);
        var error = process.StandardError.ReadToEndAsync(ct);
        try { await process.WaitForExitAsync(ct).WaitAsync(TimeSpan.FromSeconds(10), ct); }
        catch { if (!process.HasExited) process.Kill(true); throw; }
        await error;
        if (process.ExitCode != 0) throw new IOException("Could not inspect the Claude Code executable.");
        return await output;
    }

    public static ProcessStartInfo AccountStartInfo(ClaudeInstallation installation, string configDirectory, string workingDirectory, ClaudeAccountAction action)
    {
        if (action is not (ClaudeAccountAction.Login or ClaudeAccountAction.Logout)) throw new ArgumentOutOfRangeException(nameof(action));
        var start = new ProcessStartInfo(installation.Executable)
        {
            // A visible, interactive CLI window owns the browser flow and any pasted authorization code.
            UseShellExecute = false, CreateNoWindow = false, WorkingDirectory = workingDirectory
        };
        start.Environment["CLAUDE_CONFIG_DIR"] = ConfigDirectory(configDirectory);
        if (installation.SupportsAuthCommands)
        {
            start.ArgumentList.Add("auth");
            start.ArgumentList.Add(action == ClaudeAccountAction.Login ? "login" : "logout");
        }
        else start.ArgumentList.Add(action == ClaudeAccountAction.Login ? "/login" : "/logout");
        return start;
    }
}
