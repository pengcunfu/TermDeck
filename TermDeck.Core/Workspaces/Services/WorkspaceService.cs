using System.Text.Json;
using System.Text.Encodings.Web;
using TermDeck.Core.Workspaces.Models;

namespace TermDeck.Core.Workspaces.Services;

/// <summary>工作空间持久化（workspaces.json）。线程安全，所有修改立即原子落盘。</summary>
public sealed class WorkspaceService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        WriteIndented = true,
    };

    private static readonly string[] Palette =
    [
        "#4c8dff", "#3fb950", "#d29922", "#a371f7",
        "#f778ba", "#39c5cf", "#f85149", "#e3853a",
    ];

    private readonly string _storePath;
    private readonly object _gate = new();
    private List<Workspace> _items = [];

    public WorkspaceService(string? storePath = null)
    {
        _storePath = storePath ?? AppPaths.WorkspacesFile;
        Load();
    }

    private void Load()
    {
        try
        {
            if (!File.Exists(_storePath))
                return;
            string json = File.ReadAllText(_storePath);
            List<Workspace>? loaded = JsonSerializer.Deserialize<List<Workspace>>(json, JsonOptions);
            if (loaded is null)
                return;
            _items = loaded.Where(w => !string.IsNullOrWhiteSpace(w.Id) && !string.IsNullOrWhiteSpace(w.Path)).ToList();
            for (int i = 0; i < _items.Count; i++)
                _items[i].Order = i;
        }
        catch
        {
            // 配置损坏时从空列表开始，不阻塞启动；旧文件保留不动
            _items = [];
        }
    }

    private void SaveLocked()
    {
        try
        {
            AtomicFile.WriteAllText(_storePath, JsonSerializer.Serialize(_items, JsonOptions));
        }
        catch
        {
            // 磁盘只读等极端情况下不影响当前会话使用
        }
    }

    public List<Workspace> List()
    {
        lock (_gate)
            return _items.OrderBy(w => w.Order).Select(Clone).ToList();
    }

    public Workspace? Get(string id)
    {
        lock (_gate)
        {
            Workspace? item = _items.FirstOrDefault(w => string.Equals(w.Id, id, StringComparison.Ordinal));
            return item is null ? null : Clone(item);
        }
    }

    /// <summary>登记目录；已登记过同一目录时直接返回已有项。</summary>
    public Workspace Add(string path, string? name = null)
    {
        string full = NormalizePath(path);
        if (string.IsNullOrWhiteSpace(full) || !Directory.Exists(full))
            throw new InvalidOperationException("目录不存在：" + path);

        lock (_gate)
        {
            Workspace? existing = _items.FirstOrDefault(
                w => string.Equals(Path.GetFullPath(w.Path).TrimEnd('\\', '/'), full.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase));
            if (existing is not null)
                return Clone(existing);

            string dirName = new DirectoryInfo(full).Name;
            if (string.IsNullOrWhiteSpace(dirName))
                dirName = full;
            var workspace = new Workspace
            {
                Id = Guid.NewGuid().ToString("N"),
                Name = string.IsNullOrWhiteSpace(name) ? dirName : name!.Trim(),
                Path = full,
                Color = Palette[_items.Count % Palette.Length],
                Order = _items.Count,
                LastOpenedAt = DateTimeOffset.Now.ToString("O"),
            };
            _items.Add(workspace);
            SaveLocked();
            return Clone(workspace);
        }
    }

    public Workspace Update(Workspace updated)
    {
        lock (_gate)
        {
            Workspace? item = _items.FirstOrDefault(w => w.Id == updated.Id)
                ?? throw new InvalidOperationException("工作空间不存在");
            if (!string.IsNullOrWhiteSpace(updated.Name))
                item.Name = updated.Name.Trim();
            item.Color = string.IsNullOrWhiteSpace(updated.Color) ? item.Color : updated.Color;
            item.Icon = string.IsNullOrWhiteSpace(updated.Icon) ? null : TruncateIcon(updated.Icon);
            item.ShellId = string.IsNullOrWhiteSpace(updated.ShellId) ? null : updated.ShellId;
            item.StartupCommand = string.IsNullOrWhiteSpace(updated.StartupCommand) ? null : updated.StartupCommand!.Trim();
            SaveLocked();
            return Clone(item);
        }
    }

    public void Touch(string id)
    {
        lock (_gate)
        {
            Workspace? item = _items.FirstOrDefault(w => w.Id == id);
            if (item is null)
                return;
            item.LastOpenedAt = DateTimeOffset.Now.ToString("O");
            SaveLocked();
        }
    }

    public void Remove(string id)
    {
        lock (_gate)
        {
            if (_items.RemoveAll(w => w.Id == id) == 0)
                return;
            for (int i = 0; i < _items.Count; i++)
                _items[i].Order = i;
            SaveLocked();
        }
    }

    public List<Workspace> Reorder(IReadOnlyList<string> ids)
    {
        lock (_gate)
        {
            var map = _items.ToDictionary(w => w.Id, StringComparer.Ordinal);
            var ordered = new List<Workspace>();
            foreach (string id in ids)
            {
                if (map.Remove(id, out Workspace? item))
                    ordered.Add(item);
            }
            foreach (Workspace rest in _items)
            {
                if (map.ContainsKey(rest.Id))
                    ordered.Add(rest);
            }
            _items = ordered;
            for (int i = 0; i < _items.Count; i++)
                _items[i].Order = i;
            SaveLocked();
            return _items.Select(Clone).ToList();
        }
    }

    private static string NormalizePath(string path)
    {
        string trimmed = (path ?? "").Trim().Trim('"');
        if (string.IsNullOrWhiteSpace(trimmed))
            return "";
        try
        {
            return Path.GetFullPath(trimmed).TrimEnd('\\', '/');
        }
        catch
        {
            return "";
        }
    }

    /// <summary>图标允许是单个 emoji 或短文本（含 ZWJ 组合序列），限制长度避免脏数据。</summary>
    private static string TruncateIcon(string icon)
    {
        string trimmed = icon.Trim();
        return trimmed.Length <= 32 ? trimmed : trimmed[..32];
    }

    private static Workspace Clone(Workspace w) => new()
    {
        Id = w.Id,
        Name = w.Name,
        Path = w.Path,
        Color = w.Color,
        Icon = w.Icon,
        ShellId = w.ShellId,
        StartupCommand = w.StartupCommand,
        Order = w.Order,
        LastOpenedAt = w.LastOpenedAt,
    };
}
