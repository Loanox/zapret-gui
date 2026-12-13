using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace ZapretGui.Core.Probe;

public sealed class WinwsRunner(Paths p) : IStrategyRunner
{
    public IDisposable Start(IReadOnlyList<string> args)
    {
        var psi = new ProcessStartInfo(p.WinwsExe)
        {
            WorkingDirectory = p.Engine,
            CreateNoWindow = true,
            UseShellExecute = false
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        Process? proc;
        try { proc = Process.Start(psi); }
        catch (Win32Exception e) { throw new InvalidOperationException("winws başlatılamadı: " + e.Message, e); }
        if (proc is null) throw new InvalidOperationException("winws başlatılamadı (çıkış kodu -1)");
        // Uygulama çökse ya da öldürülse de winws arkada kalmasın.
        KillOnCloseJob.Assign(proc);
        Thread.Sleep(1500);
        if (proc.HasExited)
        {
            var code = proc.ExitCode;
            proc.Dispose();
            throw new InvalidOperationException($"winws başlatılamadı (çıkış kodu {code})");
        }
        return new Handle(proc);
    }

    private sealed class Handle(Process proc) : IRunningProcess
    {
        public bool HasExited
        {
            get { try { return proc.HasExited; } catch (InvalidOperationException) { return true; } }
        }

        public void Dispose()
        {
            try { if (!proc.HasExited) { proc.Kill(entireProcessTree: true); proc.WaitForExit(); } }
            catch (InvalidOperationException) { }
            proc.Dispose();
        }
    }
}

/// <summary>Bu süreç kapanınca (çökme dahil) içindeki süreçleri Windows'un öldürmesini sağlayan iş nesnesi.</summary>
internal static class KillOnCloseJob
{
    private const uint KillOnJobClose = 0x2000;
    private const int ExtendedLimitInformation = 9;

    // Tanıtıcı bilerek kapatılmaz: uygulama sonlanınca işletim sistemi kapatır ve winws öldürülür.
    private static readonly Lazy<IntPtr> Job = new(Create);

    public static void Assign(Process proc)
    {
        try
        {
            var job = Job.Value;
            if (job != IntPtr.Zero) AssignProcessToJobObject(job, proc.Handle);
        }
        catch (Exception e) when (e is InvalidOperationException or Win32Exception) { }
    }

    private static IntPtr Create()
    {
        var job = CreateJobObject(IntPtr.Zero, null);
        if (job == IntPtr.Zero) return IntPtr.Zero;
        var info = new ExtendedLimits { Basic = { LimitFlags = KillOnJobClose } };
        var size = Marshal.SizeOf<ExtendedLimits>();
        var ptr = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(info, ptr, false);
            if (SetInformationJobObject(job, ExtendedLimitInformation, ptr, (uint)size)) return job;
            CloseHandle(job);
            return IntPtr.Zero;
        }
        finally { Marshal.FreeHGlobal(ptr); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BasicLimits
    {
        public long PerProcessUserTimeLimit, PerJobUserTimeLimit;
        public uint LimitFlags;
        public UIntPtr MinimumWorkingSetSize, MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public UIntPtr Affinity;
        public uint PriorityClass, SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IoCounters
    {
        public ulong ReadOps, WriteOps, OtherOps, ReadBytes, WriteBytes, OtherBytes;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ExtendedLimits
    {
        public BasicLimits Basic;
        public IoCounters Io;
        public UIntPtr ProcessMemoryLimit, JobMemoryLimit, PeakProcessMemoryUsed, PeakJobMemoryUsed;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateJobObject(IntPtr attrs, string? name);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetInformationJobObject(IntPtr job, int infoClass, IntPtr info, uint size);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);
}
