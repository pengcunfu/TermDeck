using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace TermDeck.Core.Terminal.Services;

/// <summary>
/// 生成 Claude Code hooks 配置与 PowerShell 脚本。
/// TermDeck 启动 Claude 时通过 --settings 注入，hook 读取 stdin 里的 Claude 事件，
/// 把状态写入事件目录；宿主监听该目录并转发给前端。
/// </summary>
public static class ClaudeHookSetup
{
    public const string SessionIdEnv = "TERMDECK_SESSION_ID";

    public static string HookDirectory => Path.Combine(AppPaths.UserDataDirectory, "claude-hooks");
    public static string ScriptPath => Path.Combine(HookDirectory, "hook.ps1");
    public static string SettingsPath => Path.Combine(HookDirectory, "settings.json");
    public static string EventsDirectory => Path.Combine(AppPaths.LocalDataDirectory, "claude-events");

    // 纯 ASCII，避免 Windows PowerShell 5.1 的编码问题
    private const string HookScript = """
param(
    [Parameter(Mandatory = $true)][string]$State,
    [Parameter(Mandatory = $true)][string]$EventDir
)
$ErrorActionPreference = 'SilentlyContinue'
try {
    $raw = [Console]::In.ReadToEnd()
    $payload = $null
    if (-not [string]::IsNullOrWhiteSpace($raw)) {
        try { $payload = $raw | ConvertFrom-Json } catch { }
    }
    $sessionId = $env:TERMDECK_SESSION_ID
    if ([string]::IsNullOrWhiteSpace($sessionId)) { exit 0 }

    $notificationType = ''
    $message = ''
    $toolName = ''
    if ($null -ne $payload) {
        $notificationType = [string]$payload.notification_type
        $message = [string]$payload.message
        $toolName = [string]$payload.tool_name
    }

    $finalState = $State
    if ($State -eq 'permission') {
        $finalState = 'attention'
        $notificationType = 'permission_request'
        if ([string]::IsNullOrWhiteSpace($message)) {
            $message = $toolName
        }
    }
    elseif ($State -eq 'notification') {
        if ($notificationType -eq 'permission_prompt' -or $notificationType -eq 'elicitation_dialog') {
            $finalState = 'attention'
        }
        elseif ($notificationType -eq 'idle_prompt' -or $notificationType -eq 'auth_success') {
            exit 0
        }
        else {
            $finalState = 'attention'
        }
    }
    if ([string]::IsNullOrWhiteSpace($finalState)) { exit 0 }

    if (-not (Test-Path -LiteralPath $EventDir)) {
        New-Item -ItemType Directory -Path $EventDir -Force | Out-Null
    }
    $safe = ($sessionId -replace '[^A-Za-z0-9_-]', '_')
    $name = '{0}-{1}-{2}.json' -f $safe, $finalState, [DateTime]::UtcNow.Ticks
    $body = @{
        sessionId = $sessionId
        state = $finalState
        notificationType = $notificationType
        message = $message
        timestamp = [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds()
    } | ConvertTo-Json -Compress
    $tmp = Join-Path $EventDir ($name + '.tmp')
    $dest = Join-Path $EventDir $name
    $encoding = New-Object System.Text.UTF8Encoding -ArgumentList $false
    [System.IO.File]::WriteAllText($tmp, $body, $encoding)
    Move-Item -LiteralPath $tmp -Destination $dest -Force
} catch { }
exit 0
""";

    /// <summary>写入（或更新）hook 脚本与 settings.json，返回 settings.json 路径。</summary>
    public static string EnsureInstalled()
    {
        Directory.CreateDirectory(HookDirectory);
        Directory.CreateDirectory(EventsDirectory);
        WriteIfChanged(ScriptPath, HookScript);
        WriteIfChanged(SettingsPath, BuildSettingsJson());
        return SettingsPath;
    }

    private static string BuildSettingsJson()
    {
        var settings = new
        {
            hooks = new Dictionary<string, object>
            {
                ["UserPromptSubmit"] = new[] { HookEntry("running") },
                ["PermissionRequest"] = new[] { HookEntry("permission") },
                ["Notification"] = new[] { HookEntry("notification") },
                ["Stop"] = new[] { HookEntry("done") },
                ["SessionEnd"] = new[] { HookEntry("clear") },
            },
        };

        return JsonSerializer.Serialize(settings, new JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        });
    }

    private static string PowershellPath()
    {
        string path = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.System),
            "WindowsPowerShell",
            "v1.0",
            "powershell.exe");
        return File.Exists(path) ? path : "powershell.exe";
    }

    // 使用 exec 形式（command + args）避免经过 shell 解析引号；async 让 hook 后台执行不拖慢 Claude
    private static object HookEntry(string state) => new
    {
        hooks = new[]
        {
            new
            {
                type = "command",
                command = PowershellPath(),
                args = new[]
                {
                    "-NoProfile",
                    "-NonInteractive",
                    "-ExecutionPolicy",
                    "Bypass",
                    "-File",
                    ScriptPath,
                    "-State",
                    state,
                    "-EventDir",
                    EventsDirectory,
                },
                timeout = 30,
                @async = true,
            },
        },
    };

    private static void WriteIfChanged(string path, string content)
    {
        try
        {
            if (File.Exists(path) && string.Equals(File.ReadAllText(path, Encoding.UTF8), content, StringComparison.Ordinal))
                return;
        }
        catch
        {
            // 读取失败时直接重写
        }
        File.WriteAllText(path, content, new UTF8Encoding(false));
    }
}

public sealed record ClaudeStatusEvent(string SessionId, string State, string? Message, string? NotificationType, long Timestamp);

/// <summary>监听 hook 写入的事件文件，解析后抛给宿主。</summary>
public sealed class ClaudeEventWatcher : IDisposable
{
    private readonly string _directory;
    private readonly FileSystemWatcher _watcher;
    private bool _disposed;

    public event Action<ClaudeStatusEvent>? StatusChanged;

    public ClaudeEventWatcher(string? directory = null)
    {
        _directory = directory ?? ClaudeHookSetup.EventsDirectory;
        Directory.CreateDirectory(_directory);
        CleanupStaleFiles();

        _watcher = new FileSystemWatcher(_directory, "*.json")
        {
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.CreationTime,
            IncludeSubdirectories = false,
            EnableRaisingEvents = true,
        };
        _watcher.Created += OnFileChanged;
        _watcher.Changed += OnFileChanged;
        _watcher.Renamed += OnRenamed;
    }

    private void CleanupStaleFiles()
    {
        try
        {
            foreach (string pattern in new[] { "*.json", "*.tmp" })
            {
                foreach (string file in Directory.EnumerateFiles(_directory, pattern))
                {
                    try { File.Delete(file); } catch { }
                }
            }
        }
        catch
        {
            // ignore
        }
    }

    private void OnFileChanged(object sender, FileSystemEventArgs e) => TryProcess(e.FullPath);

    private void OnRenamed(object sender, RenamedEventArgs e) => TryProcess(e.FullPath);

    private void TryProcess(string path)
    {
        if (_disposed || !File.Exists(path))
            return;

        string? text = null;
        for (int attempt = 0; attempt < 3 && text is null; attempt++)
        {
            try
            {
                text = File.ReadAllText(path, Encoding.UTF8);
            }
            catch
            {
                Thread.Sleep(15);
            }
        }
        try { File.Delete(path); } catch { }
        if (string.IsNullOrWhiteSpace(text))
            return;

        try
        {
            using JsonDocument document = JsonDocument.Parse(text);
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return;
            string? sessionId = GetString(root, "sessionId");
            string? state = GetString(root, "state");
            if (string.IsNullOrWhiteSpace(sessionId) || string.IsNullOrWhiteSpace(state))
                return;
            var status = new ClaudeStatusEvent(
                sessionId!,
                state!.ToLowerInvariant(),
                GetString(root, "message"),
                GetString(root, "notificationType"),
                GetLong(root, "timestamp"));
            StatusChanged?.Invoke(status);
        }
        catch
        {
            // 损坏的事件文件忽略
        }
    }

    private static string? GetString(JsonElement root, string name)
    {
        if (root.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String)
            return value.GetString();
        return null;
    }

    private static long GetLong(JsonElement root, string name)
    {
        if (root.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out long number))
            return number;
        return 0;
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        try
        {
            _watcher.EnableRaisingEvents = false;
            _watcher.Dispose();
        }
        catch
        {
            // ignore
        }
    }
}
