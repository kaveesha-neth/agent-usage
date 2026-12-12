using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using CodexUsage.Core;
using Microsoft.Win32;

namespace CodexUsage.Widget;

internal sealed partial class WidgetWindow
{
    private bool ClaudeAccountBusy => claudeAccountStarting || claudeAccountProcess is not null;

    private StackPanel BuildClaudeSettings()
    {
        var panel = new StackPanel { Margin = new Thickness(20) };
        panel.Children.Add(new TextBlock { Text = "Claude Code account", FontSize = 18, FontWeight = FontWeights.SemiBold, Foreground = ColorBrush("#D97757") });
        claudeDiagnostics = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 12) };
        panel.Children.Add(claudeDiagnostics);
        Button Add(string label, Func<Task> action)
        {
            var button = new Button { Content = label, IsEnabled = !mock, Margin = new Thickness(0, 5, 0, 0), Padding = new Thickness(8, 5, 8, 5) };
            button.Click += async (_, _) => await GuardClaude(action); panel.Children.Add(button); return button;
        }
        claudeAccountButtons.Clear();
        claudeAccountButtons.Add(Add("Sign in to Claude Code", () => RunClaudeAccountAsync(ClaudeAccountAction.Login)));
        claudeAccountButtons.Add(Add("Sign out of shared Claude Code account", () => RunClaudeAccountAsync(ClaudeAccountAction.Logout)));
        claudeCancelButton = Add("Cancel Claude account action", CancelClaudeAccountAsync);
        Add("Refresh Claude usage", () => { claudeMonitor.Refresh(); return Task.CompletedTask; });
        Add("Check Claude Code installation", InspectClaudeAsync);
        Add("Open Claude usage dashboard", () => { OpenUrl("https://claude.ai/settings/usage"); return Task.CompletedTask; });
        panel.Children.Add(new TextBlock
        {
            Text = "Sign-in opens Claude Code in its own terminal. Complete the browser login and choose your Claude subscription. Older versions may ask you to enter /login or /logout at the prompt. Close the terminal when finished, or click Refresh Claude usage. Sign-out affects other clients using this Claude Code account. Cancel closes only the account process opened by this widget; it does not undo a completed login or logout.",
            TextWrapping = TextWrapping.Wrap, FontSize = 11, Margin = new Thickness(0, 12, 0, 12)
        });
        panel.Children.Add(new TextBlock { Text = "Native Claude executable (blank for automatic detection)", Margin = new Thickness(0, 8, 0, 5) });
        var executable = new TextBox { Text = prefs.ClaudePath ?? "" }; panel.Children.Add(executable);
        Add("Browse for claude.exe", () =>
        {
            var dialog = new OpenFileDialog { Filter = "Claude native executable (*.exe)|*.exe" };
            if (dialog.ShowDialog() == true) executable.Text = dialog.FileName;
            return Task.CompletedTask;
        });
        panel.Children.Add(new TextBlock { Text = "Claude configuration folder (blank for the CLI default)", Margin = new Thickness(0, 12, 0, 5) });
        var folder = new TextBox { Text = prefs.ClaudeConfigDirectory ?? "" }; panel.Children.Add(folder);
        Add("Browse for Claude configuration folder", () =>
        {
            var dialog = new OpenFolderDialog { Title = "Choose the folder containing Claude Code's .credentials.json" };
            if (dialog.ShowDialog() == true) folder.Text = dialog.FolderName;
            return Task.CompletedTask;
        });
        Add("Save Claude paths and reconnect", async () =>
        {
            if (ClaudeAccountBusy) throw new InvalidOperationException("Finish or cancel the Claude account action before changing paths.");
            var cli = string.IsNullOrWhiteSpace(executable.Text) ? null : ClaudeCodeCli.FindExecutable(executable.Text.Trim());
            var config = string.IsNullOrWhiteSpace(folder.Text) ? null : ClaudeCodeCli.ConfigDirectory(folder.Text.Trim());
            // Validate both inputs before changing preferences.
            _ = ClaudeCodeCli.ConfigDirectory(config);
            prefs.ClaudePath = cli; prefs.ClaudeConfigDirectory = config; prefs.Save();
            claudeInstallation = null;
            claudeAccountStatus = "Paths saved. Reconnecting to Claude Code usage.";
            claudeMonitor.AccountChanged(Path.Combine(prefs.ClaudeFolder, ".credentials.json"));
            await InspectClaudeAsync();
        });
        Add("Open Claude configuration folder", () =>
        {
            if (!Directory.Exists(prefs.ClaudeFolder)) throw new IOException("The Claude configuration folder does not exist yet. Sign in to Claude Code first.");
            Process.Start(new ProcessStartInfo(prefs.ClaudeFolder) { UseShellExecute = true }); return Task.CompletedTask;
        });
        Add("Claude Code installation help", () => { OpenUrl("https://code.claude.com/docs/en/setup"); return Task.CompletedTask; });
        panel.Children.Add(new TextBlock
        {
            Text = "The widget and account commands use the same configuration folder. Blank uses CLAUDE_CONFIG_DIR when set, otherwise your user .claude folder. Only native .exe installations are supported. API keys and Console billing do not expose Claude subscription limits. The widget never stores your password or authorization code; Claude Code manages the credentials.",
            TextWrapping = TextWrapping.Wrap, FontSize = 11, Margin = new Thickness(0, 12, 0, 0)
        });
        UpdateClaudeDiagnostics();
        return panel;
    }

    private async Task InspectClaudeAsync()
    {
        if (mock || claudeInspectRunning) return;
        claudeInspectRunning = true; UpdateClaudeDiagnostics();
        try
        {
            claudeInstallation = await ClaudeCodeCli.InspectAsync(ClaudeCodeCli.FindExecutable(prefs.ClaudePath));
            claudeCliStatus = claudeInstallation.Version + (claudeInstallation.SupportsAuthCommands ? " - auth commands" : " - interactive /login and /logout");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or TimeoutException or System.ComponentModel.Win32Exception or ArgumentException)
        {
            claudeInstallation = null;
            claudeCliStatus = "Not available. Install Claude Code or select its native claude.exe below.";
        }
        finally { claudeInspectRunning = false; UpdateClaudeDiagnostics(); }
    }

    private void UpdateClaudeDiagnostics()
    {
        if (claudeDiagnostics is not null)
        {
            var freshness = claudeView.Stale || claudeView.Snapshot is { } snapshot && DateTimeOffset.UtcNow - snapshot.FetchedAt > TimeSpan.FromMinutes(6) ? " (stale)" : "";
            claudeDiagnostics.Text = mock ? "DEMO - synthetic Claude usage. Account actions are disabled." :
                $"{claudeView.Connection}{freshness}\n{claudeView.Detail}\nPlan: {claudeView.Plan ?? "Unavailable"}\nLast refresh: {claudeView.Snapshot?.FetchedAt.ToLocalTime().ToString("g") ?? "No successful refresh"}\nCLI: {(claudeInspectRunning ? "Checking..." : claudeCliStatus)}\nExecutable: {claudeInstallation?.Executable ?? prefs.ClaudePath ?? "Automatic detection"}\nConfiguration: {prefs.ClaudeFolder}\nCredentials: {(File.Exists(Path.Combine(prefs.ClaudeFolder, ".credentials.json")) ? "Found (managed by Claude Code)" : "Not found - sign in below")}\n{claudeAccountStatus}";
        }
        foreach (var button in claudeAccountButtons) button.IsEnabled = !mock && !ClaudeAccountBusy && !claudeInspectRunning;
        if (claudeCancelButton is not null) claudeCancelButton.IsEnabled = !mock && claudeAccountProcess is { HasExited: false };
    }

    private async Task RunClaudeAccountAsync(ClaudeAccountAction action)
    {
        if (mock || ClaudeAccountBusy) return;
        claudeAccountStarting = true; claudeAccountCancelled = false;
        claudeAccountStatus = "Preparing Claude Code account window..."; UpdateClaudeDiagnostics();
        try
        {
            // Probe the selected executable each time: an update may add/remove auth subcommands.
            var installation = await ClaudeCodeCli.InspectAsync(ClaudeCodeCli.FindExecutable(prefs.ClaudePath));
            claudeInstallation = installation;
            claudeCliStatus = installation.Version + (installation.SupportsAuthCommands ? " - auth commands" : " - interactive /login and /logout");
            Directory.CreateDirectory(Preferences.Folder);
            using var process = new Process { StartInfo = ClaudeCodeCli.AccountStartInfo(installation, prefs.ClaudeFolder, Preferences.Folder, action) };
            process.Start(); claudeAccountProcess = process; claudeAccountStarting = false;
            claudeAccountStatus = action == ClaudeAccountAction.Login ? "Complete sign-in in the Claude Code window. Close it when finished." : "Complete sign-out in the Claude Code window. Close it when finished.";
            UpdateClaudeDiagnostics();
            await process.WaitForExitAsync();
            if (exiting) return;
            claudeAccountStatus = claudeAccountCancelled ? "Claude account action cancelled. Rechecking the shared sign-in." : process.ExitCode == 0 ? "Claude Code window closed. Rechecking the shared sign-in." : "Claude Code exited before completion. Check your sign-in or try again.";
            claudeMonitor.AccountChanged();
        }
        finally { claudeAccountStarting = false; claudeAccountProcess = null; UpdateClaudeDiagnostics(); }
    }

    private Task CancelClaudeAccountAsync()
    {
        if (claudeAccountProcess is { HasExited: false } process) { claudeAccountCancelled = true; process.Kill(true); }
        return Task.CompletedTask;
    }

    private async Task GuardClaude(Func<Task> action)
    {
        try { await action(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or TimeoutException or System.ComponentModel.Win32Exception or ArgumentException)
        {
            claudeAccountStatus = "Claude action could not complete. Check the selected executable, configuration folder, and sign-in.";
            UpdateClaudeDiagnostics();
            MessageBox.Show(claudeAccountStatus + "\n" + e.Message, "Claude Code settings");
        }
    }
}
