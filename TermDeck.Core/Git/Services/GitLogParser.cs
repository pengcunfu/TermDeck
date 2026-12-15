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

    /// <summary>解析 for-each-ref 的 NUL 分隔输出，每行一条分支。</summary>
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
                Date = parts.Length > 4 ? parts[4] : null,
            });
        }
        return result;
    }
}
