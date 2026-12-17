using TermDeck.Core.Claude.Services;
using TermDeck.Core.Codex.Services;
using TermDeck.Core.Files.Services;
using TermDeck.Core.Git.Services;
using TermDeck.Core.Makefiles.Services;
using TermDeck.Core.Session;
using TermDeck.Core.Terminal.Services;
using TermDeck.Core.Workspaces.Services;

namespace TermDeck.Core.Services;

/// <summary>进程内服务定位器（与 DevEnv 相同风格，无 DI 容器）。</summary>
public static class CoreServices
{
    public static WorkspaceService Workspaces { get; private set; } = null!;
    public static TerminalManager Terminals { get; private set; } = null!;
    public static WorkspaceFileService Files { get; private set; } = null!;
    public static FileWatcherService Watchers { get; private set; } = null!;
    public static GitService Git { get; private set; } = null!;
    public static SessionStore Session { get; private set; } = null!;
    public static WindowStateStore WindowStates { get; private set; } = null!;
    public static ClaudeSessionService ClaudeSessions { get; private set; } = null!;
    public static CodexSessionService CodexSessions { get; private set; } = null!;
    public static ClaudeSkillService ClaudeSkills { get; private set; } = null!;
    public static MakefileService Makefiles { get; private set; } = null!;

    public static void Initialize()
    {
        AppPaths.EnsureDirectories();
        ClaudeHookSetup.EnsureInstalled();
        CodexHookSetup.EnsureInstalled();
        Workspaces = new WorkspaceService();
        Terminals = new TerminalManager();
        Files = new WorkspaceFileService();
        Watchers = new FileWatcherService();
        Git = new GitService();
        Session = new SessionStore();
        WindowStates = new WindowStateStore();
        ClaudeSessions = new ClaudeSessionService();
        CodexSessions = new CodexSessionService();
        ClaudeSkills = new ClaudeSkillService();
        Makefiles = new MakefileService();
    }

    public static void Shutdown()
    {
        try { ClaudeSkills?.Dispose(); } catch { }
        try { Watchers?.Dispose(); } catch { }
        try { Terminals?.Dispose(); } catch { }
    }
}
