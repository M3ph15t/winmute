// Echttest für den Auslöser „Standard-Audiogerät wechselt“:
// schaltet das Standard-Mikrofon (alle drei Rollen) kurz auf ein anderes aktives Mikrofon und stellt danach
// den ursprünglichen Zustand je Rolle wieder her. Nutzt die undokumentierte IPolicyConfig-Schnittstelle von Windows.
//   dotnet run -- [Sekunden=3]
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

static class Wechsel
{
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumerator { }
    [ComImport, Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")] class PolicyConfigClient { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int flow, int mask, out IMMDeviceCollection c);
        [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice d);
    }
    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceCollection { [PreserveSig] int GetCount(out int n); [PreserveSig] int Item(int i, out IMMDevice d); }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o);
        [PreserveSig] int OpenPropertyStore(int a, out IntPtr s);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    }
    [ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPolicyConfig
    {
        [PreserveSig] int GetMixFormat(string id, IntPtr f);
        [PreserveSig] int GetDeviceFormat(string id, int d, IntPtr f);
        [PreserveSig] int ResetDeviceFormat(string id);
        [PreserveSig] int SetDeviceFormat(string id, IntPtr a, IntPtr b);
        [PreserveSig] int GetProcessingPeriod(string id, int d, IntPtr a, IntPtr b);
        [PreserveSig] int SetProcessingPeriod(string id, IntPtr p);
        [PreserveSig] int GetShareMode(string id, IntPtr m);
        [PreserveSig] int SetShareMode(string id, IntPtr m);
        [PreserveSig] int GetPropertyValue(string id, IntPtr k, IntPtr v);
        [PreserveSig] int SetPropertyValue(string id, IntPtr k, IntPtr v);
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
        [PreserveSig] int SetEndpointVisibility(string id, int v);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioEndpointVolume
    {
        int A(); int B(); int C(); int D(); int E(); int F(); int G(); int H(); int I(); int J(); int K();
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool m, ref Guid g);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool m);
    }

    static IAudioEndpointVolume Regler(IMMDeviceEnumerator en, string id)
    {
        en.EnumAudioEndpoints(1, 1, out var c); c.GetCount(out int n);
        for (int i = 0; i < n; i++)
        {
            c.Item(i, out var d); d.GetId(out var x);
            if (x != id) continue;
            var iid = typeof(IAudioEndpointVolume).GUID;
            d.Activate(ref iid, 23, IntPtr.Zero, out var o);
            return (IAudioEndpointVolume)o;
        }
        return null;
    }

    static int Main(string[] args)
    {
        // Ablauf: Zielgerät kurz laut schalten -> zum Standard machen -> AutoMute muss es wieder stummschalten
        int sek = args.Length > 0 ? int.Parse(args[0]) : 3;
        var en = (IMMDeviceEnumerator)new MMDeviceEnumerator();
        var vorher = new string[3];
        for (int r = 0; r < 3; r++) { en.GetDefaultAudioEndpoint(1, r, out var d); d.GetId(out vorher[r]); }
        en.EnumAudioEndpoints(1, 1, out var coll); coll.GetCount(out int n);
        string anderes = null;
        for (int i = 0; i < n; i++) { coll.Item(i, out var d); d.GetId(out var id); if (id != vorher[0]) { anderes = id; break; } }
        if (anderes == null) { Console.WriteLine("Kein zweites aktives Mikrofon – Test nicht möglich."); return 2; }

        var vol = Regler(en, anderes);
        var ctx = Guid.Empty;
        vol.SetMute(false, ref ctx);
        vol.GetMute(out bool stummVorher);
        Console.WriteLine($"{DateTime.Now:HH:mm:ss} Zielgerät vor dem Wechsel stumm: {stummVorher}");
        var pc = (IPolicyConfig)new PolicyConfigClient();
        Console.WriteLine($"{DateTime.Now:HH:mm:ss} Standard-Mikrofon -> {anderes}");
        for (int r = 0; r < 3; r++) pc.SetDefaultEndpoint(anderes, r);
        Thread.Sleep(sek * 1000);
        vol.GetMute(out bool stummNachWechsel);
        Console.WriteLine($"{DateTime.Now:HH:mm:ss} Zielgerät {sek} s nach dem Wechsel stumm: {stummNachWechsel}");
        if (!stummNachWechsel) vol.SetMute(true, ref ctx); // Sicherheitsnetz: nie laut zurücklassen
        Console.WriteLine($"{DateTime.Now:HH:mm:ss} zurück -> {vorher[0]} (Kommunikation: {vorher[2]})");
        for (int r = 0; r < 3; r++) pc.SetDefaultEndpoint(vorher[r], r);
        Thread.Sleep(500);
        var nachher = new string[3];
        for (int r = 0; r < 3; r++) { en.GetDefaultAudioEndpoint(1, r, out var d); d.GetId(out nachher[r]); }
        bool gleich = nachher[0] == vorher[0] && nachher[1] == vorher[1] && nachher[2] == vorher[2];
        Console.WriteLine(gleich ? "Ursprünglicher Zustand wiederhergestellt." : "WARNUNG: Zustand weicht ab!");
        return gleich && stummNachWechsel ? 0 : 1;
    }
}
