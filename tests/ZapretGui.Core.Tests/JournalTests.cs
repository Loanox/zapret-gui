using ZapretGui.Core.Journal;
using ZapretGui.Core.Tests.Fakes;

namespace ZapretGui.Core.Tests;

public class JournalTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "zgj-" + Guid.NewGuid().ToString("N"));
    private string JournalPath => Path.Combine(_dir, "degisiklikler.json");

    public JournalTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private static DnsChanged Dns(int idx, bool dhcp = true) =>
        new("{guid" + idx + "}", idx, dhcp, new[] { "1.1.1.1" }, Array.Empty<string>());

    [Fact]
    public void Undo_runs_in_reverse_order()
    {
        var j = new ChangeJournal(JournalPath);
        j.Record(new DefenderExclusionAdded(@"C:\Z"));
        j.Record(new FilesCreated(@"C:\Z"));
        j.Record(new ServiceCreated("zapretgui"));
        var ops = new FakeSystemOps();

        var report = j.UndoAll(ops);

        Assert.Equal(new[]
        {
            "DeleteService:zapretgui",
            @"DeleteFolderOrScheduleOnReboot:C:\Z",
            @"RemoveDefenderExclusion:C:\Z",
        }, ops.Calls);
        Assert.Contains("Servis silindi: zapretgui", report.Done);
        Assert.Empty(report.Failed);
    }

    [Fact]
    public void Undo_continues_after_failed_step()
    {
        var j = new ChangeJournal(JournalPath);
        j.Record(new DefenderExclusionAdded(@"C:\Z"));
        j.Record(new ServiceCreated("zapretgui"));
        j.Record(new DnsChanged("{g}", 7, true, Array.Empty<string>(), Array.Empty<string>()));
        var ops = new FakeSystemOps();
        ops.ThrowOn.Add("DeleteService:zapretgui");

        var report = j.UndoAll(ops);

        Assert.Contains("RemoveDefenderExclusion:C:\\Z", ops.Calls);
        Assert.Contains("RestoreDns:7", ops.Calls);
        var failed = Assert.Single(report.Failed);
        Assert.StartsWith("Başarısız: ", failed);
        Assert.Contains("fake hata", failed);
        Assert.Equal(2, report.Done.Count);
        var left = Assert.Single(j.Entries);
        Assert.Equal(new ServiceCreated("zapretgui"), left);
    }

    [Fact]
    public void Journal_persists_after_each_record()
    {
        var j = new ChangeJournal(JournalPath);
        var all = new Change[]
        {
            new DefenderExclusionAdded(@"C:\Program Files\ZapretGUI"),
            new ServiceCreated("zapretgui"),
            new WinDivertUsed(),
            new DnsChanged("{g}", 3, false, new[] { "8.8.8.8", "8.8.4.4" }, new[] { "2001:4860:4860::8888" }),
            new FilesCreated(@"C:\Program Files\ZapretGUI"),
        };
        foreach (var c in all)
        {
            j.Record(c);
            Assert.True(File.Exists(JournalPath));
        }
        Assert.False(File.Exists(JournalPath + ".tmp"));

        var j2 = new ChangeJournal(JournalPath);
        Assert.Equal(all.Length, j2.Entries.Count);
        Assert.Equal(all[0], j2.Entries[0]);
        Assert.Equal(all[2], j2.Entries[2]);
        var dns = Assert.IsType<DnsChanged>(j2.Entries[3]);
        Assert.False(dns.WasDhcp);
        Assert.Equal(new[] { "8.8.8.8", "8.8.4.4" }, dns.PreviousV4);
        Assert.Equal(new[] { "2001:4860:4860::8888" }, dns.PreviousV6);
        Assert.Contains("\"kind\"", File.ReadAllText(JournalPath));
    }

    [Fact]
    public void Missing_file_is_empty_journal()
    {
        Assert.Empty(new ChangeJournal(JournalPath).Entries);
    }

    [Fact]
    public void Successful_entries_removed_after_undo()
    {
        var j = new ChangeJournal(JournalPath);
        j.Record(new ServiceCreated("zapretgui"));
        j.Record(new FilesCreated(@"C:\Z"));
        j.UndoAll(new FakeSystemOps());

        Assert.Empty(j.Entries);
        Assert.Empty(new ChangeJournal(JournalPath).Entries);
    }

    [Fact]
    public void WinDivertUsed_undo_deletes_both_services()
    {
        var j = new ChangeJournal(JournalPath);
        j.Record(new WinDivertUsed());
        var ops = new FakeSystemOps();
        j.UndoAll(ops);
        Assert.Equal(new[] { "DeleteService:WinDivert", "DeleteService:WinDivert14" }, ops.Calls);
    }

    [Fact]
    public void Undo_with_filter_only_touches_matching()
    {
        var j = new ChangeJournal(JournalPath);
        j.Record(new ServiceCreated("zapretgui"));
        j.Record(Dns(5));
        j.Record(new FilesCreated(@"C:\Z"));
        var ops = new FakeSystemOps();

        var report = j.Undo(c => c is DnsChanged, ops);

        Assert.Equal(new[] { "RestoreDns:5" }, ops.Calls);
        Assert.Single(report.Done);
        Assert.Equal(2, j.Entries.Count);
        Assert.DoesNotContain(j.Entries, c => c is DnsChanged);
        Assert.Equal(2, new ChangeJournal(JournalPath).Entries.Count);
    }

    [Fact]
    public void UndoAll_leaves_no_folder_or_journal_file_behind()
    {
        var root = Path.Combine(_dir, "root");
        var path = Path.Combine(root, "degisiklikler.json");
        var j = new ChangeJournal(path);
        j.Record(new FilesCreated(root));
        var ops = new FakeSystemOps { OnDeleteFolder = p => Directory.Delete(p, true) };

        j.UndoAll(ops);

        Assert.False(Directory.Exists(root));
        Assert.Empty(j.Entries);
    }

    [Theory]
    [InlineData("{ bozuk")]
    [InlineData("")]
    [InlineData("[{\"kind\":\"bilinmeyen\"}]")]
    [InlineData("[null]")]
    [InlineData("null")]
    public void Corrupt_journal_is_reported_and_left_untouched(string content)
    {
        File.WriteAllText(JournalPath, content);

        var e = Assert.Throws<JournalCorruptException>(() => new ChangeJournal(JournalPath));

        Assert.Equal(JournalPath, e.Path);
        Assert.Contains(JournalPath, e.Message);
        Assert.Equal(content, File.ReadAllText(JournalPath));
    }

    [Fact]
    public void Failed_dns_restore_keeps_resolver_and_files()
    {
        var j = new ChangeJournal(JournalPath);
        j.Record(new FilesCreated(@"C:\Z"));
        j.Record(new DefenderExclusionAdded(@"C:\Z"));
        j.Record(new ServiceCreated("dnscrypt-proxy"));
        j.Record(new DnsChanged("{g}", 7, true, Array.Empty<string>(), Array.Empty<string>()));
        var ops = new FakeSystemOps();
        ops.ThrowOn.Add("RestoreDns:7");

        var report = j.UndoAll(ops);

        Assert.DoesNotContain("DeleteService:dnscrypt-proxy", ops.Calls);
        Assert.DoesNotContain(ops.Calls, c => c.StartsWith("DeleteFolderOrScheduleOnReboot"));
        Assert.Contains("RemoveDefenderExclusion:C:\\Z", ops.Calls);
        Assert.Equal(3, report.Failed.Count);
        Assert.Contains(report.Failed, f => f.StartsWith("Atlandı:") && f.Contains("dnscrypt-proxy"));
        Assert.Equal(new Change[] { new FilesCreated(@"C:\Z"), new ServiceCreated("dnscrypt-proxy"), new DnsChanged("{g}", 7, true, Array.Empty<string>(), Array.Empty<string>()) },
            j.Entries.ToArray());

        // Yeniden deneme: bu sefer DNS geri yüklenir ve geri kalan her şey silinir.
        ops.ThrowOn.Clear();
        var retry = j.UndoAll(ops);
        Assert.Empty(retry.Failed);
        Assert.Empty(j.Entries);
    }
}
