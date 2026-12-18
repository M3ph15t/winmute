// AutoMute: schaltet alle aktiven Lautsprecher und Mikrofone stumm,
// wenn der Rechner gesperrt wird oder in Standby/Ruhezustand geht.
// Hebt die Stummschaltung NIE auf.
//   AutoMute.exe          -> einmal stummschalten und beenden
//   AutoMute.exe --watch  -> im Hintergrund auf Sperren/Standby warten
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumerator {}

[ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IMMDeviceEnumerator {
    [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IMMDeviceCollection devices);
}

[ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IMMDeviceCollection {
    [PreserveSig] int GetCount(out int count);
    [PreserveSig] int Item(int index, out IMMDevice device);
}

[ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IMMDevice {
    [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object iface);
}

[ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IAudioEndpointVolume {
    int RegisterControlChangeNotify(IntPtr p);
    int UnregisterControlChangeNotify(IntPtr p);
    int GetChannelCount(out int c);
    int SetMasterVolumeLevel(float l, ref Guid g);
    int SetMasterVolumeLevelScalar(float l, ref Guid g);
    int GetMasterVolumeLevel(out float l);
    int GetMasterVolumeLevelScalar(out float l);
    int SetChannelVolumeLevel(int ch, float l, ref Guid g);
    int SetChannelVolumeLevelScalar(int ch, float l, ref Guid g);
    int GetChannelVolumeLevel(int ch, out float l);
    int GetChannelVolumeLevelScalar(int ch, out float l);
    [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid g);
    [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
}

static class AutoMute {
    static readonly string LogFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AutoMute", "automute.log");

    static void Log(string msg) {
        try {
            if (File.Exists(LogFile) && new FileInfo(LogFile).Length > 200000) File.Delete(LogFile);
            File.AppendAllText(LogFile, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + msg + Environment.NewLine);
        } catch {}
    }

    static int MuteAll() {
        int muted = 0;
        var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
        IMMDeviceCollection coll;
        // dataFlow 2 = eAll (Wiedergabe + Aufnahme), stateMask 1 = DEVICE_STATE_ACTIVE
        if (enumerator.EnumAudioEndpoints(2, 1, out coll) != 0) return 0;
        int count; coll.GetCount(out count);
        Guid iid = typeof(IAudioEndpointVolume).GUID;
        Guid ctx = Guid.Empty;
        for (int i = 0; i < count; i++) {
            try {
                IMMDevice dev; coll.Item(i, out dev);
                object o; dev.Activate(ref iid, 23, IntPtr.Zero, out o);
                var vol = (IAudioEndpointVolume)o;
                if (vol.SetMute(true, ref ctx) >= 0) muted++;
                Marshal.ReleaseComObject(vol);
                Marshal.ReleaseComObject(dev);
            } catch (Exception ex) { Log("Fehler bei Geraet " + i + ": " + ex.Message); }
        }
        Marshal.ReleaseComObject(coll);
        Marshal.ReleaseComObject(enumerator);
        return muted;
    }

    static void DoMute(string reason) {
        try { Log(reason + " -> " + MuteAll() + " Geraet(e) stummgeschaltet"); }
        catch (Exception ex) { Log(reason + " -> Fehler: " + ex.Message); }
    }

    [STAThread]
    static void Main(string[] args) {
        bool watch = args.Length > 0 && args[0].Equals("--watch", StringComparison.OrdinalIgnoreCase);
        if (!watch) { DoMute(args.Length > 0 ? args[0] : "Manuell"); return; }

        bool created;
        using (var mutex = new Mutex(true, @"Local\AutoMuteWatcher", out created)) {
            if (!created) return; // laeuft schon
            SystemEvents.SessionSwitch += (s, e) => {
                if (e.Reason == SessionSwitchReason.SessionLock) DoMute("Gesperrt");
            };
            SystemEvents.PowerModeChanged += (s, e) => {
                if (e.Mode == PowerModes.Suspend) DoMute("Standby/Ruhezustand");
            };
            Log("Watcher gestartet");
            Application.Run(new ApplicationContext());
        }
    }
}
