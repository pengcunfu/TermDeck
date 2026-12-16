using TermDeck.Core.Files.Services;
using TermDeck.Core.Git.Models;

namespace TermDeck.Core.Git.Services;

/// <summary>Git 面板后端：状态、差异、暂存/提交、分支与历史。所有方法返回结构化结果，不向宿主抛异常。</summary>
public sealed class GitService
{
    private const int DiffMaxBytes = 512 * 1024;

    public async Task<GitStatus> GetStatusAsync(string workspaceRoot)
    {
        try
        {
            if (!Directory.Exists(workspaceRoot))
                return new GitStatus { IsRepo = false, Error = "目录不存在" };

            GitCliResult inside = await GitCli.RunAsync(workspaceRoot, ["rev-parse", "--is-inside-work-tree"], timeoutMs: 8000);
            if (!inside.Success || inside.StdOut.Trim() != "true")
                return new GitStatus { IsRepo = false };

            GitCliResult top = await GitCli.RunAsync(workspaceRoot, ["rev-parse", "--show-toplevel"], timeoutMs: 8000);
            string repoRoot = workspaceRoot;
            if (top.Success && !string.IsNullOrWhiteSpace(top.StdOut))
            {
                try { repoRoot = Path.GetFullPath(top.StdOut.Trim()); }
                catch { repoRoot = workspaceRoot; }
            }

            GitCliResult status = await GitCli.RunAsync(
                repoRoot,
                ["status", "--porcelain=v2", "--branch", "-z", "--untracked-files=all"],
                timeoutMs: 15000);
            if (!status.Success)
                return new GitStatus { IsRepo = true, RepoRoot = repoRoot, Error = CleanMessage(status) };

            GitStatus parsed = GitStatusParser.Parse(status.StdOut);
            parsed.RepoRoot = repoRoot;
            return parsed;
        }
        catch (Exception ex)
        {
            return new GitStatus { IsRepo = false, Error = ex.Message };
        }
    }

    public async Task<GitDiffResult> GetDiffAsync(string repoRoot, string path, string? origPath, bool staged, bool untracked)
    {
        var result = new GitDiffResult { Language = FileTypeDetector.DetectLanguage(path) };
        try
        {
            if (untracked)
            {
                (string text, bool binary, bool truncated) = ReadWorkingFile(repoRoot, path);
                result.Modified = text;
                result.IsBinary = binary;
                result.Truncated = truncated;
                return result;
            }

            string oldSpec;
            string newSpec;
            if (staged)
            {
                oldSpec = $"HEAD:{(string.IsNullOrEmpty(origPath) ? path : origPath)}";
                newSpec = $":{path}";
            }
            else
            {
                oldSpec = $":{path}";
                newSpec = "";
            }

            (string oldText, bool oldBinary, bool oldTruncated, bool oldExists) = await ShowAsync(repoRoot, oldSpec);
            if (!staged && !oldExists)
            {
                (oldText, oldBinary, oldTruncated, _) = await ShowAsync(repoRoot, $"HEAD:{path}");
            }

            string newText;
            bool newBinary = false;
            bool newTruncated = false;
            if (staged)
            {
                (newText, newBinary, newTruncated, _) = await ShowAsync(repoRoot, newSpec);
            }
            else
            {
                (newText, newBinary, newTruncated) = ReadWorkingFile(repoRoot, path);
            }

            result.Original = oldText;
            result.Modified = newText;
            result.IsBinary = oldBinary || newBinary;
            result.Truncated = oldTruncated || newTruncated;
            if (!result.IsBinary && !result.Truncated && string.IsNullOrEmpty(origPath))
                result.Hunks = await GetHunksAsync(repoRoot, path, staged).ConfigureAwait(false);
            return result;
        }
        catch (Exception ex)
        {
            result.IsBinary = false;
            result.Modified = "";
            result.Original = "";
            throw new InvalidOperationException(ex.Message);
        }
    }

    public async Task<GitOperationResult> StageAsync(string repoRoot, IReadOnlyList<string> paths)
    {
        if (paths.Count == 0)
            return Ok();
        var args = new List<string> { "add", "-A", "--" };
        args.AddRange(paths);
        return ToResult(await GitCli.RunAsync(repoRoot, args));
    }

    public async Task<GitOperationResult> UnstageAsync(string repoRoot, IReadOnlyList<string> paths)
    {
        if (paths.Count == 0)
            return Ok();
        GitCliResult head = await GitCli.RunAsync(repoRoot, ["rev-parse", "--verify", "-q", "HEAD"], timeoutMs: 8000);
        var args = new List<string>();
        if (head.Success)
        {
            args.AddRange(["reset", "-q", "HEAD", "--"]);
        }
        else
        {
            args.AddRange(["rm", "--cached", "-r", "-q", "--"]);
        }
        args.AddRange(paths);
        return ToResult(await GitCli.RunAsync(repoRoot, args));
    }

    public async Task<GitOperationResult> DiscardAsync(string repoRoot, IReadOnlyList<string> paths)
    {
        if (paths.Count == 0)
            return Ok();
        var args = new List<string> { "checkout", "--" };
        args.AddRange(paths);
        return ToResult(await GitCli.RunAsync(repoRoot, args));
    }

    public GitOperationResult DeleteUntracked(string repoRoot, IReadOnlyList<string> paths)
    {
        try
        {
            foreach (string path in paths)
            {
                string full = WorkspaceFileService.ResolvePath(repoRoot, path);
                if (Directory.Exists(full))
                    Directory.Delete(full, recursive: true);
                else if (File.Exists(full))
                {
                    File.SetAttributes(full, FileAttributes.Normal);
                    File.Delete(full);
                }
            }
            return Ok();
        }
        catch (Exception ex)
        {
            return new GitOperationResult { Ok = false, Message = ex.Message };
        }
    }

    /// <summary>按 hunk 序号暂存未暂存差异中的一处更改。</summary>
    public Task<GitOperationResult> StageHunkAsync(string repoRoot, string path, int hunkIndex) =>
        ApplyHunkAsync(repoRoot, path, stagedDiff: false, hunkIndex, cached: true, reverse: false);

    /// <summary>按 hunk 序号取消暂存已暂存差异中的一处更改。</summary>
    public Task<GitOperationResult> UnstageHunkAsync(string repoRoot, string path, int hunkIndex) =>
        ApplyHunkAsync(repoRoot, path, stagedDiff: true, hunkIndex, cached: true, reverse: true);

    /// <summary>按 hunk 序号放弃工作区中的一处更改（反向应用到工作树）。</summary>
    public Task<GitOperationResult> DiscardHunkAsync(string repoRoot, string path, int hunkIndex) =>
        ApplyHunkAsync(repoRoot, path, stagedDiff: false, hunkIndex, cached: false, reverse: true);

    /// <summary>按行选区暂存未暂存差异中的部分更改（old 选区为索引区行号，new 选区为工作区行号）。</summary>
    public Task<GitOperationResult> StageLinesAsync(string repoRoot, string path, int oldStart, int oldEnd, int newStart, int newEnd) =>
        ApplyLinesAsync(repoRoot, path, stagedDiff: false, oldStart, oldEnd, newStart, newEnd, cached: true, reverse: false);

    /// <summary>按行选区取消暂存已暂存差异中的部分更改。</summary>
    public Task<GitOperationResult> UnstageLinesAsync(string repoRoot, string path, int oldStart, int oldEnd, int newStart, int newEnd) =>
        ApplyLinesAsync(repoRoot, path, stagedDiff: true, oldStart, oldEnd, newStart, newEnd, cached: true, reverse: true);

    /// <summary>按行选区放弃工作区中的部分更改。</summary>
    public Task<GitOperationResult> DiscardLinesAsync(string repoRoot, string path, int oldStart, int oldEnd, int newStart, int newEnd) =>
        ApplyLinesAsync(repoRoot, path, stagedDiff: false, oldStart, oldEnd, newStart, newEnd, cached: false, reverse: true);

    private static async Task<GitOperationResult> ApplyLinesAsync(
        string repoRoot, string path, bool stagedDiff,
        int oldStart, int oldEnd, int newStart, int newEnd,
        bool cached, bool reverse)
    {
        if (string.IsNullOrWhiteSpace(path))
            return new GitOperationResult { Ok = false, Message = "文件路径为空" };

        GitCliResult diff = await RunFileDiffAsync(repoRoot, path, stagedDiff).ConfigureAwait(false);
        if (!diff.Success)
            return new GitOperationResult { Ok = false, Message = CleanMessage(diff) };

        ParsedGitDiff parsed = GitDiffParser.Parse(diff.StdOut);
        string? patch = GitDiffParser.BuildSelectionPatch(parsed, oldStart, oldEnd, newStart, newEnd);
        if (patch is null)
            return new GitOperationResult { Ok = false, Message = "未选中任何可操作的更改行，请先在差异视图中选择行" };

        var args = new List<string> { "apply" };
        if (cached)
            args.Add("--cached");
        if (reverse)
            args.Add("--reverse");
        args.Add("--whitespace=nowarn");
        GitCliResult result = await GitCli.RunAsync(repoRoot, args, stdin: patch, timeoutMs: 15000).ConfigureAwait(false);
        if (result.TimedOut)
            return new GitOperationResult { Ok = false, Message = "git apply 超时" };
        return ToResult(result);
    }

    private static async Task<GitOperationResult> ApplyHunkAsync(
        string repoRoot, string path, bool stagedDiff, int hunkIndex, bool cached, bool reverse)
    {
        if (string.IsNullOrWhiteSpace(path))
            return new GitOperationResult { Ok = false, Message = "文件路径为空" };

        GitCliResult diff = await RunFileDiffAsync(repoRoot, path, stagedDiff).ConfigureAwait(false);
        if (!diff.Success)
            return new GitOperationResult { Ok = false, Message = CleanMessage(diff) };

        ParsedGitDiff parsed = GitDiffParser.Parse(diff.StdOut);
        if (hunkIndex < 0 || hunkIndex >= parsed.Hunks.Count)
            return new GitOperationResult { Ok = false, Message = "差异已变化，请刷新后重试" };

        var args = new List<string> { "apply" };
        if (cached)
            args.Add("--cached");
        if (reverse)
            args.Add("--reverse");
        args.Add("--whitespace=nowarn");
        string patch = GitDiffParser.BuildPatch(parsed, hunkIndex);
        GitCliResult result = await GitCli.RunAsync(repoRoot, args, stdin: patch, timeoutMs: 15000).ConfigureAwait(false);
        if (result.TimedOut)
            return new GitOperationResult { Ok = false, Message = "git apply 超时" };
        return ToResult(result);
    }

    private static async Task<List<GitHunk>> GetHunksAsync(string repoRoot, string path, bool staged)
    {
        GitCliResult diff = await RunFileDiffAsync(repoRoot, path, staged).ConfigureAwait(false);
        if (!diff.Success)
            return [];
        ParsedGitDiff parsed = GitDiffParser.Parse(diff.StdOut);
        return parsed.Hunks.Select(h => h.Info).ToList();
    }

    private static Task<GitCliResult> RunFileDiffAsync(string repoRoot, string path, bool staged)
    {
        var args = new List<string> { "diff", "--no-color", "--no-ext-diff", "--no-textconv", "--unified=3" };
        if (staged)
            args.Add("--cached");
        args.Add("--");
        args.Add(path);
        return GitCli.RunAsync(repoRoot, args, timeoutMs: 15000);
    }

    public async Task<GitOperationResult> CommitAsync(string repoRoot, string message, bool amend = false)
    {
        if (string.IsNullOrWhiteSpace(message))
            return new GitOperationResult { Ok = false, Message = "提交信息不能为空" };
        var args = new List<string> { "commit" };
        if (amend)
            args.Add("--amend");
        args.Add("-F");
        args.Add("-");
        GitCliResult result = await GitCli.RunAsync(repoRoot, args, stdin: message, timeoutMs: 30000);
        if (result.TimedOut)
            return new GitOperationResult { Ok = false, Message = "git commit 超时" };
        string text = CleanMessage(result);
        return new GitOperationResult { Ok = result.Success, Message = text };
    }

    /// <summary>读取 HEAD 提交的完整提交信息，用于 Amend 时预填。</summary>
    public async Task<string> GetHeadMessageAsync(string repoRoot)
    {
        GitCliResult result = await GitCli.RunAsync(repoRoot, ["log", "-1", "--format=%B"], timeoutMs: 8000);
        if (!result.Success)
            return "";
        return result.StdOut.TrimEnd('\r', '\n');
    }

    public async Task<GitOperationResult> FetchAsync(string repoRoot)
    {
        GitCliResult result = await GitCli.RunAsync(repoRoot, ["fetch", "--prune"], timeoutMs: 60000);
        if (result.TimedOut)
            return new GitOperationResult { Ok = false, Message = "git fetch 超时" };
        return ToResult(result);
    }

    public async Task<GitOperationResult> PullAsync(string repoRoot)
    {
        GitCliResult result = await GitCli.RunAsync(repoRoot, ["pull", "--no-edit"], timeoutMs: 120000);
        if (result.TimedOut)
            return new GitOperationResult { Ok = false, Message = "git pull 超时" };
        return ToResult(result);
    }

    /// <summary>同步：先拉取再推送；任一步失败即返回对应错误。</summary>
    public async Task<GitOperationResult> SyncAsync(string repoRoot)
    {
        GitOperationResult pull = await PullAsync(repoRoot);
        if (!pull.Ok)
            return new GitOperationResult { Ok = false, Message = "拉取失败：" + pull.Message };
        GitOperationResult push = await PushAsync(repoRoot);
        if (!push.Ok)
            return new GitOperationResult { Ok = false, Message = "推送失败：" + push.Message };
        return new GitOperationResult { Ok = true, Message = "" };
    }

    public async Task<GitOperationResult> PushAsync(string repoRoot)
    {
        // 无上游分支时用 -u origin HEAD 一并建立关联；有上游则普通推送
        GitCliResult upstream = await GitCli.RunAsync(
            repoRoot, ["rev-parse", "--abbrev-ref", "--symbolic-full-name", "@{u}"], timeoutMs: 8000);
        string[] args = upstream.Success ? ["push"] : ["push", "-u", "origin", "HEAD"];
        GitCliResult result = await GitCli.RunAsync(repoRoot, args, timeoutMs: 120000);
        if (result.TimedOut)
            return new GitOperationResult { Ok = false, Message = "git push 超时" };
        return ToResult(result);
    }

    /// <summary>返回当前分支尚未推送到上游的提交 SHA；无上游分支时全部本地提交都视为未推送。</summary>
    public async Task<List<string>> GetUnpushedShasAsync(string repoRoot)
    {
        GitCliResult result = await GitCli.RunAsync(
            repoRoot, ["log", "--format=%H", "@{u}..HEAD"], timeoutMs: 15000);
        if (!result.Success)
            result = await GitCli.RunAsync(repoRoot, ["log", "--format=%H"], timeoutMs: 15000);
        if (!result.Success)
            return [];
        return result.StdOut
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();
    }

    public async Task<List<GitBranch>> GetBranchesAsync(string repoRoot)
    {
        GitCliResult local = await GitCli.RunAsync(
            repoRoot,
            [
                "for-each-ref",
                "--format=%(refname:short)%00%(HEAD)%00%(objectname:short)%00%(subject)%00%(committerdate:iso-strict)%00%(upstream:short)%00%(upstream:track,nobracket)",
                "refs/heads",
            ]);
        GitCliResult remote = await GitCli.RunAsync(
            repoRoot,
            [
                "for-each-ref",
                "--format=%(refname:short)%00%(objectname:short)%00%(subject)%00%(committerdate:iso-strict)",
                "refs/remotes",
            ]);
        var result = new List<GitBranch>();
        if (local.Success)
            result.AddRange(GitLogParser.ParseBranches(local.StdOut));
        if (remote.Success)
            result.AddRange(GitLogParser.ParseRemoteBranches(remote.StdOut));
        return result;
    }

    public async Task<List<GitTag>> GetTagsAsync(string repoRoot)
    {
        GitCliResult result = await GitCli.RunAsync(
            repoRoot,
            ["for-each-ref", "--format=%(refname:short)%00%(objectname:short)%00%(subject)%00%(creatordate:iso-strict)", "refs/tags"]);
        return result.Success ? GitLogParser.ParseTags(result.StdOut) : [];
    }

    public async Task<GitOperationResult> CreateTagAsync(string repoRoot, string name)
    {
        if (!IsSafeRefName(name))
            return new GitOperationResult { Ok = false, Message = "标签名不合法" };
        return ToResult(await GitCli.RunAsync(repoRoot, ["tag", name]));
    }

    public async Task<GitOperationResult> DeleteTagAsync(string repoRoot, string name)
    {
        if (!IsSafeRefName(name))
            return new GitOperationResult { Ok = false, Message = "标签名不合法" };
        return ToResult(await GitCli.RunAsync(repoRoot, ["tag", "-d", name]));
    }

    public async Task<List<GitStash>> GetStashesAsync(string repoRoot)
    {
        GitCliResult result = await GitCli.RunAsync(
            repoRoot, ["stash", "list", "--format=%gd%x1f%gs%x1f%cI"], timeoutMs: 10000);
        return result.Success ? GitLogParser.ParseStashes(result.StdOut) : [];
    }

    public async Task<GitOperationResult> SaveStashAsync(string repoRoot, string? message, bool includeUntracked)
    {
        var args = new List<string> { "stash", "push" };
        if (includeUntracked)
            args.Add("--include-untracked");
        if (!string.IsNullOrWhiteSpace(message))
        {
            args.Add("-m");
            args.Add(message.Trim());
        }
        GitCliResult result = await GitCli.RunAsync(repoRoot, args, timeoutMs: 30000);
        if (result.TimedOut)
            return new GitOperationResult { Ok = false, Message = "git stash 超时" };
        if (result.Success && result.StdOut.Contains("No local changes to save", StringComparison.Ordinal))
            return new GitOperationResult { Ok = false, Message = "没有可储藏的本地更改" };
        return ToResult(result);
    }

    public Task<GitOperationResult> ApplyStashAsync(string repoRoot, string stashRef) =>
        RunStashCommandAsync(repoRoot, ["stash", "apply", ValidateStashRef(stashRef) ?? ""], stashRef);

    public Task<GitOperationResult> PopStashAsync(string repoRoot, string stashRef) =>
        RunStashCommandAsync(repoRoot, ["stash", "pop", ValidateStashRef(stashRef) ?? ""], stashRef);

    public Task<GitOperationResult> DropStashAsync(string repoRoot, string stashRef) =>
        RunStashCommandAsync(repoRoot, ["stash", "drop", ValidateStashRef(stashRef) ?? ""], stashRef);

    private static async Task<GitOperationResult> RunStashCommandAsync(string repoRoot, string[] args, string stashRef)
    {
        if (ValidateStashRef(stashRef) is null)
            return new GitOperationResult { Ok = false, Message = "储藏引用不合法" };
        GitCliResult result = await GitCli.RunAsync(repoRoot, args, timeoutMs: 30000);
        if (result.TimedOut)
            return new GitOperationResult { Ok = false, Message = "git stash 超时" };
        return ToResult(result);
    }

    private static string? ValidateStashRef(string stashRef)
    {
        if (string.IsNullOrWhiteSpace(stashRef))
            return null;
        string trimmed = stashRef.Trim();
        if (trimmed != stashRef || trimmed.StartsWith('-'))
            return null;
        if (!trimmed.StartsWith("stash@{", StringComparison.Ordinal) || !trimmed.EndsWith('}'))
            return null;
        string inner = trimmed[7..^1];
        return inner.All(char.IsDigit) && inner.Length > 0 ? trimmed : null;
    }

    /// <summary>读取带父提交与装饰引用的提交列表，用于历史图谱。</summary>
    public async Task<List<GitCommit>> GetGraphAsync(string repoRoot, int limit = 200)
    {
        limit = Math.Clamp(limit, 1, 500);
        GitCliResult result = await GitCli.RunAsync(
            repoRoot,
            ["log", "--branches", "--remotes", "--tags", "HEAD", "--date-order", "-n", limit.ToString(), "--format=%H%x1f%P%x1f%an%x1f%ae%x1f%aI%x1f%s%x1f%D%x1e"],
            timeoutMs: 20000);
        return result.Success ? GitLogParser.ParseGraph(result.StdOut) : [];
    }

    public async Task<GitOperationResult> DeleteBranchAsync(string repoRoot, string name, bool force)
    {
        if (!IsSafeRefName(name))
            return new GitOperationResult { Ok = false, Message = "分支名不合法" };
        return ToResult(await GitCli.RunAsync(repoRoot, ["branch", force ? "-D" : "-d", name]));
    }

    public async Task<GitOperationResult> RenameBranchAsync(string repoRoot, string oldName, string newName)
    {
        if (!IsSafeRefName(oldName) || !IsSafeRefName(newName))
            return new GitOperationResult { Ok = false, Message = "分支名不合法" };
        return ToResult(await GitCli.RunAsync(repoRoot, ["branch", "-m", oldName, newName]));
    }

    public async Task<GitOperationResult> MergeBranchAsync(string repoRoot, string name)
    {
        if (!IsSafeRefName(name))
            return new GitOperationResult { Ok = false, Message = "分支名不合法" };
        GitCliResult result = await GitCli.RunAsync(repoRoot, ["merge", "--no-edit", name], timeoutMs: 60000);
        if (result.TimedOut)
            return new GitOperationResult { Ok = false, Message = "git merge 超时" };
        return ToResult(result);
    }

    public async Task<GitOperationResult> RebaseAsync(string repoRoot, string name)
    {
        if (!IsSafeRefName(name))
            return new GitOperationResult { Ok = false, Message = "分支名不合法" };
        GitCliResult result = await GitCli.RunAsync(repoRoot, ["rebase", name], timeoutMs: 60000);
        if (result.TimedOut)
            return new GitOperationResult { Ok = false, Message = "git rebase 超时" };
        return ToResult(result);
    }

    public async Task<GitOperationResult> CheckoutRemoteAsync(string repoRoot, string remoteName, string localName)
    {
        if (!IsSafeRefName(remoteName))
            return new GitOperationResult { Ok = false, Message = "远端分支名不合法" };
        string target = string.IsNullOrWhiteSpace(localName) ? remoteName[(remoteName.IndexOf('/') + 1)..] : localName;
        if (!IsSafeRefName(target))
            return new GitOperationResult { Ok = false, Message = "本地分支名不合法" };
        return ToResult(await GitCli.RunAsync(repoRoot, ["switch", "-c", target, "--track", remoteName]));
    }

    public async Task<GitOperationResult> RevertCommitAsync(string repoRoot, string sha)
    {
        if (!IsSafeSha(sha))
            return new GitOperationResult { Ok = false, Message = "提交标识不合法" };
        GitCliResult result = await GitCli.RunAsync(repoRoot, ["revert", "--no-edit", sha], timeoutMs: 60000);
        if (result.TimedOut)
            return new GitOperationResult { Ok = false, Message = "git revert 超时" };
        return ToResult(result);
    }

    public async Task<GitOperationResult> CherryPickAsync(string repoRoot, string sha)
    {
        if (!IsSafeSha(sha))
            return new GitOperationResult { Ok = false, Message = "提交标识不合法" };
        GitCliResult result = await GitCli.RunAsync(repoRoot, ["cherry-pick", sha], timeoutMs: 60000);
        if (result.TimedOut)
            return new GitOperationResult { Ok = false, Message = "git cherry-pick 超时" };
        return ToResult(result);
    }

    public async Task<GitOperationResult> ResetAsync(string repoRoot, string sha, string mode)
    {
        if (!IsSafeSha(sha))
            return new GitOperationResult { Ok = false, Message = "提交标识不合法" };
        string flag = mode switch
        {
            "soft" => "--soft",
            "mixed" => "--mixed",
            "hard" => "--hard",
            _ => "",
        };
        if (flag.Length == 0)
            return new GitOperationResult { Ok = false, Message = "重置模式不合法" };
        GitCliResult result = await GitCli.RunAsync(repoRoot, ["reset", flag, sha], timeoutMs: 30000);
        if (result.TimedOut)
            return new GitOperationResult { Ok = false, Message = "git reset 超时" };
        return ToResult(result);
    }

    public async Task<GitOperationResult> CheckoutAsync(string repoRoot, string name)
    {
        if (!IsSafeRefName(name))
            return new GitOperationResult { Ok = false, Message = "分支名不合法" };
        return ToResult(await GitCli.RunAsync(repoRoot, ["switch", name]));
    }

    public async Task<GitOperationResult> CreateBranchAsync(string repoRoot, string name)
    {
        if (!IsSafeRefName(name))
            return new GitOperationResult { Ok = false, Message = "分支名不合法" };
        return ToResult(await GitCli.RunAsync(repoRoot, ["switch", "-c", name]));
    }

    public async Task<List<GitCommit>> GetLogAsync(string repoRoot, int limit = 100)
    {
        limit = Math.Clamp(limit, 1, 500);
        GitCliResult result = await GitCli.RunAsync(
            repoRoot,
            ["log", "-n", limit.ToString(), "--format=%H%x1f%an%x1f%ae%x1f%aI%x1f%s%x1e"]);
        if (!result.Success)
            return [];
        return GitLogParser.Parse(result.StdOut);
    }

    public async Task<GitCommitDetail> GetCommitDetailAsync(string repoRoot, string sha)
    {
        var detail = new GitCommitDetail();
        GitCliResult info = await GitCli.RunAsync(
            repoRoot, ["show", "-s", "--format=%H%x1f%P%x1f%an%x1f%ae%x1f%aI%x1f%s%x1f%b", sha]);
        if (info.Success)
        {
            string[] fields = info.StdOut.TrimEnd('\r', '\n').Split('\x1f');
            if (fields.Length >= 6)
            {
                detail.Commit = new GitCommit
                {
                    Sha = fields[0],
                    Parents = fields[1].Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList(),
                    Author = fields[2],
                    Email = fields[3],
                    Date = fields[4],
                    Subject = fields[5],
                    Body = fields.Length > 6 ? string.Join('\x1f', fields[6..]).TrimEnd('\r', '\n') : "",
                };
            }
        }
        GitCliResult files = await GitCli.RunAsync(
            repoRoot, ["show", "--pretty=format:", "--name-status", "-z", sha]);
        if (files.Success)
            detail.Files = GitLogParser.ParseNameStatus(files.StdOut);
        return detail;
    }

    public async Task<GitDiffResult> GetCommitFileDiffAsync(
        string repoRoot, string sha, string path, string? origPath, string status)
    {
        var result = new GitDiffResult { Language = FileTypeDetector.DetectLanguage(path) };
        string oldPath = string.IsNullOrEmpty(origPath) ? path : origPath;
        (string oldText, bool oldBinary, bool oldTruncated, _) = await ShowAsync(repoRoot, $"{sha}^:{oldPath}");
        (string newText, bool newBinary, bool newTruncated, _) = await ShowAsync(repoRoot, $"{sha}:{path}");
        result.Original = oldText;
        result.Modified = newText;
        result.IsBinary = oldBinary || newBinary;
        result.Truncated = oldTruncated || newTruncated;
        return result;
    }

    private static async Task<(string Text, bool Binary, bool Truncated, bool Exists)> ShowAsync(string repoRoot, string spec)
    {
        GitCliResult result = await GitCli.RunAsync(repoRoot, ["show", spec]);
        if (!result.Success)
            return ("", false, false, false);
        byte[] bytes = result.StdOutBytes;
        bool truncated = bytes.Length > DiffMaxBytes;
        if (truncated)
            Array.Resize(ref bytes, DiffMaxBytes);
        if (Array.IndexOf(bytes, (byte)0) >= 0)
            return ("", true, truncated, true);
        (string text, _) = EncodingService.Decode(bytes);
        if (truncated)
            text = text.TrimEnd('�');
        return (text, false, truncated, true);
    }

    private static (string Text, bool Binary, bool Truncated) ReadWorkingFile(string repoRoot, string relPath)
    {
        string full = WorkspaceFileService.ResolvePath(repoRoot, relPath);
        if (!File.Exists(full))
            return ("", false, false);
        using var fs = new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        int len = (int)Math.Min(fs.Length, DiffMaxBytes);
        byte[] data = new byte[len];
        int read = fs.ReadAtLeast(data, len, throwOnEndOfStream: false);
        if (read < len)
            Array.Resize(ref data, read);
        if (EncodingService.LooksBinary(data))
            return ("", true, false);
        (string text, _) = EncodingService.Decode(data);
        bool truncated = fs.Length > DiffMaxBytes;
        if (truncated)
            text = text.TrimEnd('�');
        return (text, false, truncated);
    }

    /// <summary>
    /// 解决单个冲突文件：ours 取当前分支版本，theirs 取传入版本，both 取工作区冲突标记中的双方内容拼接。
    /// 解决后自动 git add 标记为已解决。
    /// </summary>
    public async Task<GitOperationResult> ResolveConflictAsync(string repoRoot, string path, string resolution)
    {
        if (string.IsNullOrWhiteSpace(path))
            return new GitOperationResult { Ok = false, Message = "文件路径为空" };
        if (resolution is not ("ours" or "theirs" or "both"))
            return new GitOperationResult { Ok = false, Message = "冲突解决方式不合法" };

        string fullPath;
        try { fullPath = WorkspaceFileService.ResolvePath(repoRoot, path); }
        catch (Exception ex) { return new GitOperationResult { Ok = false, Message = ex.Message }; }

        if (resolution is "ours" or "theirs")
        {
            GitCliResult checkout = await GitCli.RunAsync(repoRoot, ["checkout", $"--{resolution}", "--", path]);
            if (!checkout.Success)
                return ToResult(checkout);
        }
        else
        {
            try
            {
                byte[] bytes = await File.ReadAllBytesAsync(fullPath);
                (string text, string encoding) = EncodingService.Decode(bytes);
                string? merged = MergeBothConflictSides(text);
                if (merged is null)
                    return new GitOperationResult { Ok = false, Message = "文件中未找到冲突标记" };
                await File.WriteAllBytesAsync(fullPath, EncodingService.Encode(merged, encoding));
            }
            catch (Exception ex)
            {
                return new GitOperationResult { Ok = false, Message = ex.Message };
            }
        }

        GitCliResult add = await GitCli.RunAsync(repoRoot, ["add", "--", path]);
        return ToResult(add);
    }

    /// <summary>读取冲突文件的三方内容（base / ours / theirs）与当前工作区内容，供合并编辑器使用。</summary>
    public async Task<GitConflictFile> GetConflictFileAsync(string repoRoot, string path)
    {
        var result = new GitConflictFile { Path = path };
        if (string.IsNullOrWhiteSpace(path))
            return result;
        try
        {
            _ = WorkspaceFileService.ResolvePath(repoRoot, path);
        }
        catch
        {
            return result;
        }

        (string baseText, bool baseBinary, _, bool baseExists) = await ShowAsync(repoRoot, $":1:{path}");
        (string oursText, bool oursBinary, _, bool oursExists) = await ShowAsync(repoRoot, $":2:{path}");
        (string theirsText, bool theirsBinary, _, bool theirsExists) = await ShowAsync(repoRoot, $":3:{path}");
        (string workingText, bool workingBinary, _) = ReadWorkingFile(repoRoot, path);

        result.Base = baseText;
        result.Ours = oursText;
        result.Theirs = theirsText;
        result.Working = workingText;
        result.HasBase = baseExists;
        result.HasOurs = oursExists;
        result.HasTheirs = theirsExists;
        result.IsBinary = baseBinary || oursBinary || theirsBinary || workingBinary;
        return result;
    }

    /// <summary>写入合并结果并 git add 标记冲突已解决，保留原文件的编码与换行风格。</summary>
    public async Task<GitOperationResult> SaveConflictResolutionAsync(string repoRoot, string path, string content)
    {
        if (string.IsNullOrWhiteSpace(path))
            return new GitOperationResult { Ok = false, Message = "文件路径为空" };
        string fullPath;
        try
        {
            fullPath = WorkspaceFileService.ResolvePath(repoRoot, path);
        }
        catch (Exception ex)
        {
            return new GitOperationResult { Ok = false, Message = ex.Message };
        }

        try
        {
            string encoding = "utf-8";
            string eol = "lf";
            if (File.Exists(fullPath))
            {
                byte[] existing = await File.ReadAllBytesAsync(fullPath);
                (string existingText, string detected) = EncodingService.Decode(existing);
                encoding = detected;
                eol = EncodingService.DetectEol(existingText);
            }
            string normalized = EncodingService.NormalizeEol(content ?? "", eol);
            string? dir = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);
            await File.WriteAllBytesAsync(fullPath, EncodingService.Encode(normalized, encoding));
        }
        catch (Exception ex)
        {
            return new GitOperationResult { Ok = false, Message = ex.Message };
        }

        GitCliResult add = await GitCli.RunAsync(repoRoot, ["add", "--", path]);
        return ToResult(add);
    }

    private static string? MergeBothConflictSides(string text)
    {
        string[] lines = text.Split('\n');
        var output = new List<string>();
        bool found = false;
        for (int i = 0; i < lines.Length; i++)
        {
            string trimmed = lines[i].TrimEnd('\r');
            if (!trimmed.StartsWith("<<<<<<<", StringComparison.Ordinal))
            {
                output.Add(lines[i]);
                continue;
            }
            var ours = new List<string>();
            var theirs = new List<string>();
            i++;
            while (i < lines.Length)
            {
                string current = lines[i].TrimEnd('\r');
                if (current.StartsWith("=======", StringComparison.Ordinal) ||
                    current.StartsWith("|||||||", StringComparison.Ordinal))
                    break;
                ours.Add(lines[i]);
                i++;
            }
            if (i < lines.Length && lines[i].TrimEnd('\r').StartsWith("|||||||", StringComparison.Ordinal))
            {
                // diff3 风格的 base 段直接跳过
                i++;
                while (i < lines.Length && !lines[i].TrimEnd('\r').StartsWith("=======", StringComparison.Ordinal))
                    i++;
            }
            if (i >= lines.Length)
                return null;
            i++;
            while (i < lines.Length && !lines[i].TrimEnd('\r').StartsWith(">>>>>>>", StringComparison.Ordinal))
            {
                theirs.Add(lines[i]);
                i++;
            }
            if (i >= lines.Length)
                return null;
            output.AddRange(ours);
            output.AddRange(theirs);
            found = true;
        }
        return found ? string.Join('\n', output) : null;
    }

    /// <summary>读取指定行号的 blame 信息（作者、时间、提交摘要）。</summary>
    public async Task<GitBlameLine> GetBlameLineAsync(string repoRoot, string path, int line)
    {
        if (string.IsNullOrWhiteSpace(path) || line < 1)
            return new GitBlameLine();
        GitCliResult result = await GitCli.RunAsync(
            repoRoot, ["blame", "-L", $"{line},{line}", "--porcelain", "--", path], timeoutMs: 10000);
        if (!result.Success)
            return new GitBlameLine();
        var blame = new GitBlameLine();
        string[] lines = result.StdOut.Split('\n');
        if (lines.Length == 0)
            return blame;
        string header = lines[0].TrimEnd('\r');
        int space = header.IndexOf(' ');
        blame.Sha = space > 0 ? header[..space] : header;
        long time = 0;
        foreach (string raw in lines.Skip(1))
        {
            string current = raw.TrimEnd('\r');
            if (current.StartsWith('\t'))
                break;
            if (current.StartsWith("author ", StringComparison.Ordinal))
                blame.Author = current[7..];
            else if (current.StartsWith("author-time ", StringComparison.Ordinal) && long.TryParse(current[12..], out long seconds))
                time = seconds;
            else if (current.StartsWith("summary ", StringComparison.Ordinal))
                blame.Summary = current[8..];
        }
        if (time > 0)
            blame.Date = DateTimeOffset.FromUnixTimeSeconds(time).ToLocalTime().ToString("o");
        return blame;
    }

    private static bool IsSafeRefName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return false;
        string trimmed = name.Trim();
        return trimmed == name && !trimmed.StartsWith('-') && !trimmed.Contains('\0') && !trimmed.Contains('\n');
    }

    private static bool IsSafeSha(string sha)
    {
        if (string.IsNullOrWhiteSpace(sha) || sha.Length > 40)
            return false;
        return sha.All(c => char.IsAsciiHexDigit(c));
    }

    private static string CleanMessage(GitCliResult result)
    {
        if (result.TimedOut)
            return "git 执行超时";
        string text = (result.StdErr + "\n" + result.StdOut).Trim();
        return string.IsNullOrWhiteSpace(text) ? (result.Success ? "" : "git 执行失败") : text;
    }

    private static GitOperationResult ToResult(GitCliResult result)
    {
        if (result.Success)
            return Ok();
        return new GitOperationResult { Ok = false, Message = CleanMessage(result) };
    }

    private static GitOperationResult Ok() => new() { Ok = true, Message = "" };
}
