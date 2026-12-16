using System.Text;
using TermDeck.Core.Git.Models;

namespace TermDeck.Core.Git.Services;

/// <summary>解析 git log --format=%H%x1f%an%x1f%ae%x1f%aI%x1f%s%x1e 的输出。</summary>
public static class GitLogParser
{
    public static List<GitCommit> Parse(string stdout)
    {
        var result = new List<GitCommit>();
        if (string.IsNullOrWhiteSpace(stdout))
            return result;

        foreach (string record in stdout.Split('\x1e'))
        {
            string trimmed = record.Trim('\r', '\n');
            if (trimmed.Length == 0)
                continue;
            string[] fields = trimmed.Split('\x1f');
            if (fields.Length < 5)
                continue;
            result.Add(new GitCommit
            {
                Sha = fields[0].Trim(),
                Author = fields[1],
                Email = fields[2],
                Date = fields[3],
                Subject = fields[4],
            });
        }
        return result;
    }

    /// <summary>解析 --name-status -z 的令牌流：普通文件 status\0path\0，重命名 status\0old\0new\0。</summary>
    public static List<GitCommitFile> ParseNameStatus(string raw)
    {
        var files = new List<GitCommitFile>();
        if (string.IsNullOrEmpty(raw))
            return files;
        string[] tokens = raw.Split('\0');
        int i = 0;
        while (i < tokens.Length)
        {
            string status = tokens[i++].TrimStart('\r', '\n');
            if (status.Length == 0)
                continue;
            if (status[0] is 'R' or 'C')
            {
                if (i + 1 >= tokens.Length)
                    break;
                string oldPath = tokens[i++];
                string newPath = tokens[i++];
                files.Add(new GitCommitFile { Status = status, OrigPath = oldPath, Path = newPath });
            }
            else
            {
                if (i >= tokens.Length)
                    break;
                string path = tokens[i++];
                if (path.Length == 0)
                    continue;
                files.Add(new GitCommitFile { Status = status, Path = path });
            }
        }
        return files;
    }

    /// <summary>解析 git log --format=%H%x1f%P%x1f%an%x1f%ae%x1f%aI%x1f%s%x1f%D%x1e 的图谱输出。</summary>
    public static List<GitCommit> ParseGraph(string stdout)
    {
        var result = new List<GitCommit>();
        if (string.IsNullOrWhiteSpace(stdout))
            return result;
        foreach (string record in stdout.Split('\x1e'))
        {
            string trimmed = record.Trim('\r', '\n');
            if (trimmed.Length == 0)
                continue;
            string[] fields = trimmed.Split('\x1f');
            if (fields.Length < 6)
                continue;
            var commit = new GitCommit
            {
                Sha = fields[0].Trim(),
                Parents = fields[1].Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList(),
                Author = fields[2],
                Email = fields[3],
                Date = fields[4],
                Subject = fields[5],
            };
            if (fields.Length > 6 && fields[6].Length > 0)
            {
                commit.Refs = fields[6]
                    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .ToList();
            }
            result.Add(commit);
        }
        return result;
    }

    /// <summary>解析 for-each-ref 的 NUL 分隔输出，每行一条分支；可选追加远端、上游、跟踪状态字段。</summary>
    public static List<GitBranch> ParseBranches(string stdout)
    {
        var result = new List<GitBranch>();
        if (string.IsNullOrWhiteSpace(stdout))
            return result;
        foreach (string line in stdout.Split('\n'))
        {
            string trimmed = line.TrimEnd('\r');
            if (trimmed.Length == 0)
                continue;
            string[] parts = trimmed.Split('\0');
            if (parts.Length < 3)
                continue;
            result.Add(new GitBranch
            {
                Name = parts[0],
                Current = parts[1] == "*",
                Sha = parts[2],
                Subject = parts.Length > 3 ? parts[3] : "",
                Date = parts.Length > 4 && parts[4].Length > 0 ? parts[4] : null,
                Upstream = parts.Length > 5 && parts[5].Length > 0 ? parts[5] : null,
                Track = parts.Length > 6 && parts[6].Length > 0 ? parts[6] : null,
            });
        }
        return result;
    }

    /// <summary>解析 refs/remotes 的 for-each-ref 输出：name\0sha\0subject\0date，跳过 */HEAD。</summary>
    public static List<GitBranch> ParseRemoteBranches(string stdout)
    {
        var result = new List<GitBranch>();
        if (string.IsNullOrWhiteSpace(stdout))
            return result;
        foreach (string line in stdout.Split('\n'))
        {
            string trimmed = line.TrimEnd('\r');
            if (trimmed.Length == 0)
                continue;
            string[] parts = trimmed.Split('\0');
            if (parts.Length < 2)
                continue;
            string name = parts[0];
            if (name.EndsWith("/HEAD", StringComparison.Ordinal) || name == "HEAD")
                continue;
            result.Add(new GitBranch
            {
                Name = name,
                Remote = true,
                Sha = parts[1],
                Subject = parts.Length > 2 ? parts[2] : "",
                Date = parts.Length > 3 && parts[3].Length > 0 ? parts[3] : null,
            });
        }
        return result;
    }

    /// <summary>解析 git stash list 的 ref\x1fmessage\x1fdate 输出。</summary>
    public static List<GitStash> ParseStashes(string stdout)
    {
        var result = new List<GitStash>();
        if (string.IsNullOrWhiteSpace(stdout))
            return result;
        foreach (string line in stdout.Split('\n'))
        {
            string trimmed = line.TrimEnd('\r');
            if (trimmed.Length == 0)
                continue;
            string[] parts = trimmed.Split('\x1f');
            if (parts.Length < 2)
                continue;
            result.Add(new GitStash
            {
                Ref = parts[0],
                Message = parts[1],
                Date = parts.Length > 2 ? parts[2] : "",
            });
        }
        return result;
    }

    /// <summary>解析标签的 for-each-ref 输出：name\0sha\0subject\0date。</summary>
    public static List<GitTag> ParseTags(string stdout)
    {
        var result = new List<GitTag>();
        if (string.IsNullOrWhiteSpace(stdout))
            return result;
        foreach (string line in stdout.Split('\n'))
        {
            string trimmed = line.TrimEnd('\r');
            if (trimmed.Length == 0)
                continue;
            string[] parts = trimmed.Split('\0');
            if (parts.Length < 2)
                continue;
            result.Add(new GitTag
            {
                Name = parts[0],
                Sha = parts[1],
                Subject = parts.Length > 2 ? parts[2] : "",
                Date = parts.Length > 3 && parts[3].Length > 0 ? parts[3] : null,
            });
        }
        return result;
    }
}
