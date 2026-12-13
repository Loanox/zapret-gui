using System.Collections.ObjectModel;
using System.Windows.Threading;
using ZapretGui.Core.Logging;

namespace ZapretGui.App.Infrastructure;

public sealed record LogLine(DateTime Time, LogLevel Level, string Text)
{
    public override string ToString() => LogFormat.Line(Time, Level, Text);
}

/// <summary>Her iş parçacığından yazılabilen, sırayı koruyan Kayıt paneli kaynağı. En çok <see cref="MaxLines"/> satır tutar.</summary>
public sealed class LogSink(Dispatcher dispatcher) : ILog
{
    public const int MaxLines = 5000;

    public ObservableCollection<LogLine> Lines { get; } = [];

    public void Write(LogLevel level, string text)
    {
        var now = DateTime.Now;
        var lines = LogFormat.SplitLines(text).Select(l => new LogLine(now, level, l)).ToList();
        if (lines.Count == 0) return;
        if (dispatcher.CheckAccess()) Add(lines);
        else dispatcher.BeginInvoke(() => Add(lines));
    }

    /// <summary>Kısa yol: seviye verilmezse BİLGİ.</summary>
    public void Write(string text, LogLevel level = LogLevel.Info) => Write(level, text);

    public IProgress<string> Progress() => new SinkProgress(this);

    private void Add(List<LogLine> lines)
    {
        foreach (var l in lines) Lines.Add(l);
        while (Lines.Count > MaxLines) Lines.RemoveAt(0);
    }

    private sealed class SinkProgress(LogSink sink) : IProgress<string>
    {
        public void Report(string value) => sink.Write(LogLevel.Info, value);
    }
}
