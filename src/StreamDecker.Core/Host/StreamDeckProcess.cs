using System.Diagnostics;
using Microsoft.Win32;
using StreamDecker.Core.Devices;

namespace StreamDecker.Core.Host;

/// <summary>Control over the Stream Deck app, which must be closed while profiles are written.</summary>
public interface IStreamDeckHost
{
    bool IsRunning { get; }

    /// <summary>Asks the app to exit and waits for it. Returns false if it is still running after the timeout.</summary>
    bool Quit(TimeSpan timeout);

    /// <summary>Starts the app minimised to the tray.</summary>
    bool Start();
}

/// <summary>The installed Stream Deck app on this machine.</summary>
public sealed class StreamDeckProcess : IStreamDeckHost
{
    const string ProcessName = "StreamDeck";
    const string DefaultExePath = @"C:\Program Files\Elgato\StreamDeck\StreamDeck.exe";

    public bool IsRunning
    {
        get
        {
            var processes = Process.GetProcessesByName(ProcessName);
            foreach (var process in processes)
                process.Dispose();
            return processes.Length > 0;
        }
    }

    public static string? FindExecutable()
    {
        using var key = Registry.CurrentUser.OpenSubKey(DeviceRegistry.KeyPath);
        if (key?.GetValue("InstallDir") is string installDir)
        {
            var candidate = Path.Combine(installDir, "StreamDeck.exe");
            if (File.Exists(candidate))
                return candidate;
        }
        return File.Exists(DefaultExePath) ? DefaultExePath : null;
    }

    public bool Quit(TimeSpan timeout)
    {
        if (!IsRunning)
            return true;
        if (FindExecutable() is not { } exe)
            return false;

        // A second instance forwards the request to the running one and exits; the app then quits
        // without rewriting profiles.
        using (Process.Start(new ProcessStartInfo(exe, "--quit") { UseShellExecute = false, CreateNoWindow = true }))
        {
        }

        var deadline = DateTime.UtcNow + timeout;
        while (IsRunning && DateTime.UtcNow < deadline)
            Thread.Sleep(250);
        return !IsRunning;
    }

    public bool Start()
    {
        if (FindExecutable() is not { } exe)
            return false;
        using (Process.Start(new ProcessStartInfo(exe, "--runinbk") { UseShellExecute = true }))
        {
        }
        return true;
    }
}
