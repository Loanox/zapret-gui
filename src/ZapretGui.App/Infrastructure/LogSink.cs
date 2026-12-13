using System.Collections.ObjectModel;
using System.Windows.Threading;

namespace ZapretGui.App.Infrastructure;

public enum LogKind { Info, DryRun, Success, Error }

public sealed record LogLine(string Time, string Text, LogKind Kind);

/// <summary>Her iş parçacığından yazılabilen, sırayı koruyan Kayıt paneli kaynağı.</summary>
public sealed class LogSink(Dispatcher dispatcher)
{
    private const int MaxLines = 2000;

    public ObservableCollection<LogLine> Lines { get; } = [];

    public void Write(string text, LogKind kind = LogKind.Info)
    {
        var line = new LogLine(DateTime.Now.ToString("HH:mm:ss"), text, kind);
        if (dispatcher.CheckAccess()) Add(line);
        else dispatcher.BeginInvoke(() => Add(line));
    }

    public IProgress<string> Progress() => new SinkProgress(this);

    private void Add(LogLine line)
    {
        Lines.Add(line);
        while (Lines.Count > MaxLines) Lines.RemoveAt(0);
    }

    private sealed class SinkProgress(LogSink sink) : IProgress<string>
    {
        public void Report(string value) => sink.Write(value);
    }
}
