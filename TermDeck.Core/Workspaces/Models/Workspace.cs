namespace TermDeck.Core.Workspaces.Models;

/// <summary>工作空间 = 一个项目目录，附带终端默认 shell 与启动命令。</summary>
public sealed class Workspace
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Path { get; set; } = "";
    /// <summary>父工作空间 Id；顶级工作空间为 null。</summary>
    public string? ParentId { get; set; }
    public string? Color { get; set; }
    public string? Icon { get; set; }
    public string? ShellId { get; set; }
    public string? StartupCommand { get; set; }
    public int Order { get; set; }
    public string? LastOpenedAt { get; set; }
}
