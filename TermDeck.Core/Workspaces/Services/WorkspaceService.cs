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
    private readonly string _iconDirectory;
    private readonly object _gate = new();
    private List<Workspace> _items = [];

    public WorkspaceService(string? storePath = null)
    {
        _storePath = storePath ?? AppPaths.WorkspacesFile;
        string? dir = Path.GetDirectoryName(Path.GetFullPath(_storePath));
        _iconDirectory = Path.Combine(string.IsNullOrEmpty(dir) ? "." : dir, "icons");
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
            string? oldIcon = item.Icon;
            if (!string.IsNullOrWhiteSpace(updated.Name))
                item.Name = updated.Name.Trim();
            if (!string.IsNullOrWhiteSpace(updated.Path))
            {
                string full = NormalizePath(updated.Path);
                if (string.IsNullOrWhiteSpace(full) || !Directory.Exists(full))
                    throw new InvalidOperationException("目录不存在：" + updated.Path);
                Workspace? duplicate = _items.FirstOrDefault(w => w.Id != item.Id && string.Equals(
                    Path.GetFullPath(w.Path).TrimEnd('\\', '/'),
                    full,
                    StringComparison.OrdinalIgnoreCase));
                if (duplicate is not null)
                    throw new InvalidOperationException("该目录已添加为工作空间「" + duplicate.Name + "」");
                item.Path = full;
            }
            item.Color = string.IsNullOrWhiteSpace(updated.Color) ? item.Color : updated.Color;
            item.Icon = WorkspaceIcon.Normalize(updated.Icon);
            item.ShellId = string.IsNullOrWhiteSpace(updated.ShellId) ? null : updated.ShellId;
            item.StartupCommand = string.IsNullOrWhiteSpace(updated.StartupCommand) ? null : updated.StartupCommand!.Trim();
            SaveLocked();
            if (!string.Equals(oldIcon, item.Icon, StringComparison.Ordinal))
                DeleteIconFileLocked(oldIcon);
            return Clone(item);
        }
    }

    /// <summary>把用户选择的图片复制到图标目录，返回可直接写入 Workspace.Icon 的引用。</summary>
    public string ImportIcon(string sourcePath)
    {
        string full = NormalizePath(sourcePath);
        if (string.IsNullOrWhiteSpace(full) || !File.Exists(full))
            throw new InvalidOperationException("图片文件不存在：" + sourcePath);
        string ext = Path.GetExtension(full).ToLowerInvariant();
        if (!WorkspaceIcon.AllowedImageExtensions.Contains(ext))
            throw new InvalidOperationException("图标仅支持 png、jpg、ico、svg 格式");
        var info = new FileInfo(full);
        if (info.Length <= 0)
            throw new InvalidOperationException("图标文件为空");
        if (info.Length > WorkspaceIcon.MaxImageBytes)
            throw new InvalidOperationException("图标文件不能超过 4 MB");

        Directory.CreateDirectory(_iconDirectory);
        string fileName = Guid.NewGuid().ToString("N") + ext;
        string target = Path.Combine(_iconDirectory, fileName);
        File.Copy(full, target, overwrite: false);
        return WorkspaceIcon.ImagePrefix + fileName;
    }

    /// <summary>删除图标目录中的图片文件（忽略非图片引用与已不存在的文件）。</summary>
    public void DeleteIconImage(string? icon)
    {
        lock (_gate)
            DeleteIconFileLocked(icon);
    }

    private void DeleteIconFileLocked(string? icon)
    {
        string? fileName = WorkspaceIcon.GetImageFileName(icon);
        if (fileName is null)
            return;
        try
        {
            string path = Path.Combine(_iconDirectory, fileName);
            if (File.Exists(path))
                File.Delete(path);
        }
        catch
        {
            // 文件被占用等情况下忽略，残留文件不影响功能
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
            Workspace? removed = _items.FirstOrDefault(w => w.Id == id);
            if (removed is null)
                return;
            _items.Remove(removed);
            for (int i = 0; i < _items.Count; i++)
                _items[i].Order = i;
            SaveLocked();
            DeleteIconFileLocked(removed.Icon);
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
