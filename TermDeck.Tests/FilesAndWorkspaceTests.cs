using System.Text;
using TermDeck.Core.Files.Models;
using TermDeck.Core.Files.Services;
using TermDeck.Core.Workspaces.Services;

namespace TermDeck.Tests;

public sealed class TempDir : IDisposable
{
    public string Path { get; }

    public TempDir()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "termdeck-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public void Dispose()
    {
        try { Directory.Delete(Path, recursive: true); } catch { }
    }
}

public class WorkspaceFileServiceTests
{
    [Theory]
    [InlineData("../secret.txt")]
    [InlineData("a/../../secret.txt")]
    [InlineData("..\\secret.txt")]
    public void ResolvePath_RejectsTraversal(string rel)
    {
        using var tmp = new TempDir();
        Assert.Throws<InvalidOperationException>(() => WorkspaceFileService.ResolvePath(tmp.Path, rel));
    }

    [Fact]
    public void ResolvePath_AllowsNestedPath()
    {
        using var tmp = new TempDir();
        string full = WorkspaceFileService.ResolvePath(tmp.Path, "src/a/b.cs");
        Assert.StartsWith(Path.GetFullPath(tmp.Path), full, StringComparison.OrdinalIgnoreCase);
        Assert.EndsWith(Path.Combine("src", "a", "b.cs"), full);
    }

    [Fact]
    public void List_SortsDirsFirstAndIgnoresHeavyDirs()
    {
        using var tmp = new TempDir();
        Directory.CreateDirectory(Path.Combine(tmp.Path, "src"));
        Directory.CreateDirectory(Path.Combine(tmp.Path, "node_modules"));
        Directory.CreateDirectory(Path.Combine(tmp.Path, ".git"));
        File.WriteAllText(Path.Combine(tmp.Path, "b.txt"), "b");
        File.WriteAllText(Path.Combine(tmp.Path, "A.cs"), "a");

        var service = new WorkspaceFileService();
        DirectoryListing listing = service.List(tmp.Path, "");
        Assert.Equal(["src", "A.cs", "b.txt"], listing.Entries.Select(e => e.Name).ToArray());
        Assert.True(listing.Entries[0].IsDir);
    }

    [Fact]
    public void ReadWrite_RoundTripsEncodingAndEol()
    {
        using var tmp = new TempDir();
        var service = new WorkspaceFileService();
        string file = Path.Combine(tmp.Path, "中文.txt");
        File.WriteAllBytes(file, EncodingService.Encode("第一行\r\n第二行\r\n", "utf-8-bom"));

        FileReadResult read = service.Read(tmp.Path, "中文.txt");
        Assert.Equal("utf-8-bom", read.Encoding);
        Assert.Equal("crlf", read.Eol);
        Assert.Equal("第一行\r\n第二行\r\n", read.Content);
        Assert.False(read.IsBinary);

        FileWriteResult write = service.Write(tmp.Path, "中文.txt", "改后\n第二行\n", "utf-8-bom", "crlf", read.MtimeMs);
        Assert.True(write.Ok);
        byte[] bytes = File.ReadAllBytes(file);
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bytes[..3]);
        Assert.Equal("改后\r\n第二行\r\n", Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3));
    }

    [Fact]
    public void Write_DetectsExternalConflict()
    {
        using var tmp = new TempDir();
        var service = new WorkspaceFileService();
        string file = Path.Combine(tmp.Path, "a.txt");
        File.WriteAllText(file, "one");
        FileReadResult read = service.Read(tmp.Path, "a.txt");
        File.WriteAllText(file, "changed externally");

        FileWriteResult write = service.Write(tmp.Path, "a.txt", "mine", read.Encoding!, read.Eol!, read.MtimeMs - 5000);
        Assert.False(write.Ok);
        Assert.True(write.Conflict);
    }

    [Fact]
    public void Read_BinaryDetected()
    {
        using var tmp = new TempDir();
        var service = new WorkspaceFileService();
        File.WriteAllBytes(Path.Combine(tmp.Path, "data.bin"), [0x00, 0x01, 0x02, 0x00, 0xFF]);
        FileReadResult read = service.Read(tmp.Path, "data.bin");
        Assert.True(read.IsBinary);
        Assert.Equal("binary", read.Kind);
    }

    [Fact]
    public void Read_Gb18030Decoded()
    {
        using var tmp = new TempDir();
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var service = new WorkspaceFileService();
        byte[] gbk = Encoding.GetEncoding("GB18030").GetBytes("中文内容");
        File.WriteAllBytes(Path.Combine(tmp.Path, "gbk.txt"), gbk);
        FileReadResult read = service.Read(tmp.Path, "gbk.txt");
        Assert.Equal("gb18030", read.Encoding);
        Assert.Equal("中文内容", read.Content);
    }
}

public class WorkspaceServiceTests
{
    [Fact]
    public void AddUpdateRemove_PersistsAcrossInstances()
    {
        using var tmp = new TempDir();
        string store = Path.Combine(tmp.Path, "workspaces.json");
        string project = Path.Combine(tmp.Path, "project-a");
        Directory.CreateDirectory(project);

        var service = new WorkspaceService(store);
        var added = service.Add(project);
        Assert.Equal("project-a", added.Name);
        Assert.NotNull(added.Color);

        var duplicate = service.Add(project);
        Assert.Equal(added.Id, duplicate.Id);
        Assert.Single(service.List());

        added.Name = "改名";
        added.StartupCommand = "claude";
        service.Update(added);

        var reloaded = new WorkspaceService(store);
        var item = Assert.Single(reloaded.List());
        Assert.Equal("改名", item.Name);
        Assert.Equal("claude", item.StartupCommand);

        reloaded.Remove(item.Id);
        Assert.Empty(new WorkspaceService(store).List());
    }

    [Fact]
    public void Add_RejectsMissingDirectory()
    {
        using var tmp = new TempDir();
        var service = new WorkspaceService(Path.Combine(tmp.Path, "w.json"));
        Assert.Throws<InvalidOperationException>(() => service.Add(Path.Combine(tmp.Path, "nope")));
    }
}
