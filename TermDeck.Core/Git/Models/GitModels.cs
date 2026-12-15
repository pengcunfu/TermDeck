namespace TermDeck.Core.Git.Models;

public sealed class GitFileChange
{
    public string Path { get; set; } = "";
    public string? OrigPath { get; set; }
    /// <summary>暂存区状态字符（X），'.' 表示无变化。</summary>
    public string Index { get; set; } = ".";
    /// <summary>工作区状态字符（Y），'.' 表示无变化。</summary>
    public string Worktree { get; set; } = ".";
    public bool Staged { get; set; }
    public bool Unstaged { get; set; }
    public bool Untracked { get; set; }
    public bool Conflicted { get; set; }
}

public sealed class GitStatus
{
    public bool IsRepo { get; set; }
    public string? RepoRoot { get; set; }
    public string? Error { get; set; }
    public string Branch { get; set; } = "";
    public bool Detached { get; set; }
    public string? Oid { get; set; }
    public bool HasHead { get; set; }
    public string? Upstream { get; set; }
    public int Ahead { get; set; }
    public int Behind { get; set; }
    public List<GitFileChange> Files { get; set; } = [];
}

public sealed class GitDiffResult
{
    public string Original { get; set; } = "";
    public string Modified { get; set; } = "";
    public string Language { get; set; } = "plaintext";
    public bool IsBinary { get; set; }
    public bool Truncated { get; set; }
}

public sealed class GitBranch
{
    public string Name { get; set; } = "";
    public bool Current { get; set; }
    public string Sha { get; set; } = "";
    public string Subject { get; set; } = "";
    public string? Date { get; set; }
}

public sealed class GitCommit
{
    public string Sha { get; set; } = "";
    public string Author { get; set; } = "";
    public string Email { get; set; } = "";
    public string Date { get; set; } = "";
    public string Subject { get; set; } = "";
}

public sealed class GitCommitFile
{
    public string Path { get; set; } = "";
    public string Status { get; set; } = "";
    public string? OrigPath { get; set; }
}

public sealed class GitCommitDetail
{
    public GitCommit Commit { get; set; } = new();
    public List<GitCommitFile> Files { get; set; } = [];
}

public sealed class GitOperationResult
{
    public bool Ok { get; set; }
    public string Message { get; set; } = "";
}

public sealed class GitCliResult
{
    public int ExitCode { get; set; }
    public string StdOut { get; set; } = "";
    public string StdErr { get; set; } = "";
    public byte[] StdOutBytes { get; set; } = [];
    public bool TimedOut { get; set; }
    public bool Success => ExitCode == 0 && !TimedOut;
}
