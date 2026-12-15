using System.Diagnostics;
using System.Text.Json;
using TermDeck.Core.Terminal.Services;

namespace TermDeck.Tests;

public class ClaudeHookTests
{
    [Fact]
    public async Task EnsureInstalled_WritesSettingsAndHookScriptReportsStatus()
    {
        using var tmp = new TempDir();
        string? previousDataDir = Environment.GetEnvironmentVariable("TERMDECK_DATA_DIR");
        Environment.SetEnvironmentVariable("TERMDECK_DATA_DIR", tmp.Path);
        try
        {
            string settingsPath = ClaudeHookSetup.EnsureInstalled();
            Assert.True(File.Exists(settingsPath));
            Assert.True(File.Exists(ClaudeHookSetup.ScriptPath));

            using (JsonDocument document = JsonDocument.Parse(File.ReadAllText(settingsPath)))
            {
                JsonElement hooks = document.RootElement.GetProperty("hooks");
                Assert.True(hooks.TryGetProperty("UserPromptSubmit", out _));
                Assert.True(hooks.TryGetProperty("PermissionRequest", out _));
                Assert.True(hooks.TryGetProperty("Notification", out _));
                Assert.True(hooks.TryGetProperty("Stop", out _));
                Assert.True(hooks.TryGetProperty("SessionEnd", out _));

                JsonElement command = hooks.GetProperty("PermissionRequest")[0].GetProperty("hooks")[0];
                Assert.Equal("command", command.GetProperty("type").GetString());
                Assert.True(command.GetProperty("async").GetBoolean());
                Assert.Equal(ClaudeHookSetup.ScriptPath, command.GetProperty("args")[5].GetString());
                Assert.Equal("permission", command.GetProperty("args")[7].GetString());
            }

            using var watcher = new ClaudeEventWatcher();
            var received = new TaskCompletionSource<ClaudeStatusEvent>(TaskCreationOptions.RunContinuationsAsynchronously);
            watcher.StatusChanged += status => received.TrySetResult(status);

            var startInfo = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };
            startInfo.ArgumentList.Add("-NoProfile");
            startInfo.ArgumentList.Add("-NonInteractive");
            startInfo.ArgumentList.Add("-ExecutionPolicy");
            startInfo.ArgumentList.Add("Bypass");
            startInfo.ArgumentList.Add("-File");
            startInfo.ArgumentList.Add(ClaudeHookSetup.ScriptPath);
            startInfo.ArgumentList.Add("-State");
            startInfo.ArgumentList.Add("notification");
            startInfo.ArgumentList.Add("-EventDir");
            startInfo.ArgumentList.Add(ClaudeHookSetup.EventsDirectory);
            startInfo.Environment["TERMDECK_SESSION_ID"] = "test-session-1";

            using Process process = Process.Start(startInfo)!;
            await process.StandardInput.WriteAsync(
                """{"notification_type":"permission_prompt","message":"Claude needs your permission to use Bash"}""");
            process.StandardInput.Close();
            await process.WaitForExitAsync();

            Task completed = await Task.WhenAny(received.Task, Task.Delay(TimeSpan.FromSeconds(10)));
            Assert.True(completed == received.Task, "hook 未在 10 秒内上报事件");
            ClaudeStatusEvent status = await received.Task;
            Assert.Equal("test-session-1", status.SessionId);
            Assert.Equal("attention", status.State);
            Assert.Equal("permission_prompt", status.NotificationType);
            Assert.Contains("permission", status.Message);
            Assert.True(status.Timestamp > 0);
        }
        finally
        {
            Environment.SetEnvironmentVariable("TERMDECK_DATA_DIR", previousDataDir);
        }
    }
}
