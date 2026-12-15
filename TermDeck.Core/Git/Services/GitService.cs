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

    public async Task<GitOperationResult> CommitAsync(string repoRoot, string message)
    {
        if (string.IsNullOrWhiteSpace(message))
            return new GitOperationResult { Ok = false, Message = "提交信息不能为空" };
        GitCliResult result = await GitCli.RunAsync(repoRoot, ["commit", "-F", "-"], stdin: message, timeoutMs: 30000);
        if (result.TimedOut)
            return new GitOperationResult { Ok = false, Message = "git commit 超时" };
        string text = CleanMessage(result);
        return new GitOperationResult { Ok = result.Success, Message = text };
    }

    public async Task<GitOperationResult> FetchAsync(string repoRoot)
    {
        GitCliResult result = await GitCli.RunAsync(repoRoot, ["fetch", "--prune"], timeoutMs: 60000);
        if (result.TimedOut)
            return new GitOperationResult { Ok = false, Message = "git fetch 超时" };
        return ToResult(result);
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
        GitCliResult result = await GitCli.RunAsync(
            repoRoot,
            ["for-each-ref", "--format=%(refname:short)%00%(HEAD)%00%(objectname:short)%00%(subject)%00%(committerdate:iso-strict)", "refs/heads"]);
        if (!result.Success)
            return [];
        return GitLogParser.ParseBranches(result.StdOut);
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
            repoRoot, ["show", "-s", "--format=%H%x1f%an%x1f%ae%x1f%aI%x1f%s", sha]);
        if (info.Success)
        {
            string[] fields = info.StdOut.Trim('\r', '\n').Split('\x1f');
            if (fields.Length >= 5)
            {
                detail.Commit = new GitCommit
                {
                    Sha = fields[0],
                    Author = fields[1],
                    Email = fields[2],
                    Date = fields[3],
                    Subject = fields[4],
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

    private static bool IsSafeRefName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return false;
        string trimmed = name.Trim();
        return trimmed == name && !trimmed.StartsWith('-') && !trimmed.Contains('\0') && !trimmed.Contains('\n');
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
