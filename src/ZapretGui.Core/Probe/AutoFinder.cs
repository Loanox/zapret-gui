using ZapretGui.Core.Settings;
using ZapretGui.Core.Sites;
using ZapretGui.Core.Strategy;

namespace ZapretGui.Core.Probe;

public record AutoFindResult(string PresetId, int Passed, int Total, IReadOnlyList<(string PresetId, int Passed)> All);

public class AutoFinder(IStrategyRunner runner, IProbe probe)
{
    public async Task<AutoFindResult> FindAsync(AppSettings s, Paths p, IProgress<string> progress, CancellationToken ct)
    {
        var all = new List<(string PresetId, int Passed)>();
        var targets = s.Groups.OrderBy(g => g)
            .SelectMany(SiteGroups.ProbeTargets).Distinct().Select(t => new Uri(t)).ToList();

        progress.Report("Engelsiz durum ölçülüyor...");
        var baseline = await Task.WhenAll(targets.Select(t => probe.CheckAsync(t, ct)));
        var blocked = targets.Where((_, i) => !baseline[i]).ToList();
        if (blocked.Count == 0)
            return new AutoFindResult(s.PresetId, 0, 0, []);

        var presets = PresetCatalog.All;
        string bestId = presets[0].Id;
        int best = -1;
        for (int i = 0; i < presets.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var preset = presets[i];
            progress.Report($"Deneniyor: {preset.Name} ({i + 1}/{presets.Count})");
            int passed = 0;
            IDisposable? handle = null;
            try
            {
                try { handle = runner.Start(ArgumentBuilder.Build(s, preset, p)); }
                catch (InvalidOperationException) { handle = null; }

                if (handle is not null)
                {
                    var results = await Task.WhenAll(blocked.Select(t => probe.CheckAsync(t, ct)));
                    passed = results.Count(r => r);
                }
            }
            finally { handle?.Dispose(); }

            all.Add((preset.Id, passed));
            progress.Report($"{preset.Name}: {passed}/{blocked.Count} site açıldı");
            if (passed > best) { best = passed; bestId = preset.Id; }
            if (passed == blocked.Count) break;
        }
        return new AutoFindResult(bestId, best, blocked.Count, all);
    }
}
