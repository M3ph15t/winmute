// Zugriff auf Windows-Audiogeräte über die Core-Audio-COM-Schnittstellen (MMDevice-API).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using static AutoMute.Kern.Sprachen;

namespace AutoMute.Kern
{
    public enum Fluss { Wiedergabe = 0, Aufnahme = 1 }

    public sealed class AudioGeraet
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public Fluss Fluss { get; set; }
        public int Status { get; set; }           // 1 aktiv, 2 deaktiviert, 4 nicht vorhanden, 8 ausgesteckt
        public bool Aktiv => Status == Audio.StatusAktiv;
        public bool IstStandard { get; set; }
        public bool? Stumm { get; set; }
        public int? Lautstaerke { get; set; }      // 0..100
        /// <summary>Bauform laut Treiber: 1 Lautsprecher, 3 Kopfhörer, 5 Headset, 9 Bildschirm (HDMI/DP) …</summary>
        public int? Bauform { get; set; }
        public bool IstKopfhoerer => Bauform is 3 or 5;
        /// <summary>„Bluetooth“, „USB“ oder null (eingebaut, HDMI …) – aus den Treiberangaben des Geräts.</summary>
        public string Anschluss { get; set; }

        public string StatusText => Status switch
        {
            1 => T("Verbunden"),
            2 => T("Deaktiviert"),
            4 => T("Nicht vorhanden"),
            8 => T("Getrennt"),
            _ => T("Unbekannt")
        };
    }

    /// <summary>Schnittstelle, damit die Regelauswertung ohne echte Geräte testbar ist.</summary>
    public interface IAudioZugriff
    {
        List<AudioGeraet> Geraete(bool nurAktive);
        string StandardId(Fluss fluss);
        string Name(string id);
        Fluss? FlussVon(string id);
        bool SetzeStumm(string id, bool stumm);
        bool SetzeLautstaerke(string id, float wert01);
        /// <summary>Stummschaltung eines verbundenen Geräts; null, wenn nicht lesbar.</summary>
        bool? IstStumm(string id);
    }

    public sealed class Audio : IAudioZugriff
    {
        public const int StatusAktiv = 1;
        const int StatusAlle = 0xF;
        const int ClsctxAll = 23;
        static readonly PropertyKey PkeyFriendlyName = new PropertyKey(new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), 14);
        static readonly PropertyKey PkeyBauform = new PropertyKey(new Guid("1da5d803-d492-4edd-8c23-e0c0ffee7f0e"), 0);
        // Treiberangaben, an denen Bluetooth (BTHENUM, „AMD Bluetooth …“) bzw. USB zu erkennen ist
        static readonly PropertyKey[] PkeysAnschluss =
        {
            new PropertyKey(new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), 24), // Enumerator
            new PropertyKey(new Guid("b3f8fa53-0004-438e-9003-51a46e139bfc"), 2),
            new PropertyKey(new Guid("b3f8fa53-0004-438e-9003-51a46e139bfc"), 6),
            new PropertyKey(new Guid("b3f8fa53-0004-438e-9003-51a46e139bfc"), 39),
        };

        static IMMDeviceEnumerator NeuerEnumerator() => (IMMDeviceEnumerator)new MMDeviceEnumeratorKlasse();

        public List<AudioGeraet> Geraete(bool nurAktive)
        {
            var liste = new List<AudioGeraet>();
            var en = NeuerEnumerator();
            try
            {
                string stdW = StandardIdIntern(en, Fluss.Wiedergabe), stdA = StandardIdIntern(en, Fluss.Aufnahme);
                foreach (var fluss in new[] { Fluss.Wiedergabe, Fluss.Aufnahme })
                {
                    if (en.EnumAudioEndpoints((int)fluss, nurAktive ? StatusAktiv : StatusAlle, out var coll) != 0 || coll == null) continue;
                    try
                    {
                        coll.GetCount(out int n);
                        for (int i = 0; i < n; i++)
                        {
                            if (coll.Item(i, out var dev) != 0 || dev == null) continue;
                            try
                            {
                                var g = new AudioGeraet { Fluss = fluss };
                                dev.GetId(out string id); g.Id = id ?? "";
                                dev.GetState(out int st); g.Status = st;
                                g.Name = NameVon(dev) ?? g.Id;
                                g.Bauform = BauformVon(dev);
                                g.Anschluss = AnschlussVon(dev);
                                g.IstStandard = g.Id == (fluss == Fluss.Wiedergabe ? stdW : stdA);
                                if (g.Aktiv)
                                {
                                    var vol = Lautstaerkeregler(dev);
                                    if (vol != null)
                                    {
                                        try
                                        {
                                            if (vol.GetMute(out bool m) == 0) g.Stumm = m;
                                            if (vol.GetMasterVolumeLevelScalar(out float l) == 0) g.Lautstaerke = (int)Math.Round(l * 100);
                                        }
                                        finally { Marshal.ReleaseComObject(vol); }
                                    }
                                }
                                liste.Add(g);
                            }
                            finally { Marshal.ReleaseComObject(dev); }
                        }
                    }
                    finally { Marshal.ReleaseComObject(coll); }
                }
            }
            finally { Marshal.ReleaseComObject(en); }
            return liste;
        }

        public string StandardId(Fluss fluss)
        {
            var en = NeuerEnumerator();
            try { return StandardIdIntern(en, fluss); }
            finally { Marshal.ReleaseComObject(en); }
        }

        static string StandardIdIntern(IMMDeviceEnumerator en, Fluss fluss)
        {
            // Rolle 0 = eConsole (das, was Windows als „Standardgerät“ zeigt)
            if (en.GetDefaultAudioEndpoint((int)fluss, 0, out var dev) != 0 || dev == null) return null;
            try { dev.GetId(out string id); return id; }
            finally { Marshal.ReleaseComObject(dev); }
        }

        public string Name(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            return MitGeraet(id, dev => NameVon(dev));
        }

        public Fluss? FlussVon(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            return MitGeraet<Fluss?>(id, dev =>
            {
                if (dev is IMMEndpoint ep && ep.GetDataFlow(out int f) == 0) return (Fluss)f;
                return null;
            });
        }

        /// <summary>Kennung, mit der AutoMute schaltet – so lassen sich eigene von fremden Änderungen unterscheiden.</summary>
        public static readonly Guid AutoMuteKontext = new("3f0a9c1e-6b7d-4e2a-9c51-a0d7e4b2c813");

        /// <summary>
        /// Kennung des Realtek-Audiodienstes (RtkAudUService64.exe). Er gleicht die Stummschaltung der eingebauten
        /// Lautsprecher mit anderen Wiedergabegeräten ab – das ist nie eine Entscheidung des Benutzers.
        /// </summary>
        public static readonly Guid RealtekKontext = new("1d214c76-748d-4a8f-9c4e-f67ab91c6891");

        /// <summary>Schalten durch AutoMute (Regeln, Freigabe).</summary>
        public bool SetzeStumm(string id, bool stumm) => SetzeStumm(id, stumm, false);

        /// <summary>vonHand = true: zählt als Einstellung des Benutzers (Geräteseite der Oberfläche).</summary>
        public bool SetzeStumm(string id, bool stumm, bool vonHand)
        {
            Guid ctx = vonHand ? Guid.Empty : AutoMuteKontext;
            return MitRegler(id, vol => vol.SetMute(stumm, ref ctx) >= 0);
        }

        public bool? IstStumm(string id) => MitGeraet<bool?>(id, dev =>
        {
            var vol = Lautstaerkeregler(dev);
            if (vol == null) return null;
            try { return vol.GetMute(out bool m) == 0 ? m : null; }
            finally { Marshal.ReleaseComObject(vol); }
        });

        public bool SetzeLautstaerke(string id, float wert01)
        {
            Guid ctx = Guid.Empty;
            wert01 = Math.Clamp(wert01, 0f, 1f);
            return MitRegler(id, vol => vol.SetMasterVolumeLevelScalar(wert01, ref ctx) >= 0);
        }

        // ---------- Hilfen ----------

        static T MitGeraet<T>(string id, Func<IMMDevice, T> f)
        {
            var en = NeuerEnumerator();
            try
            {
                if (en.GetDevice(id, out var dev) != 0 || dev == null) return default;
                try { return f(dev); }
                finally { Marshal.ReleaseComObject(dev); }
            }
            catch { return default; }
            finally { Marshal.ReleaseComObject(en); }
        }

        static bool MitRegler(string id, Func<IAudioEndpointVolume, bool> f)
        {
            return MitGeraet(id, dev =>
            {
                var vol = Lautstaerkeregler(dev);
                if (vol == null) return false;
                try { return f(vol); }
                finally { Marshal.ReleaseComObject(vol); }
            });
        }

        static IAudioEndpointVolume Lautstaerkeregler(IMMDevice dev)
        {
            Guid iid = typeof(IAudioEndpointVolume).GUID;
            if (dev.Activate(ref iid, ClsctxAll, IntPtr.Zero, out object o) != 0 || o == null) return null;
            return o as IAudioEndpointVolume;
        }

        static string NameVon(IMMDevice dev)
        {
            if (dev.OpenPropertyStore(0 /* STGM_READ */, out var store) != 0 || store == null) return null;
            try
            {
                var key = PkeyFriendlyName;
                if (store.GetValue(ref key, out var pv) != 0) return null;
                try { return pv.vt == 31 /* VT_LPWSTR */ ? Marshal.PtrToStringUni(pv.p) : null; }
                finally { PropVariantClear(ref pv); }
            }
            finally { Marshal.ReleaseComObject(store); }
        }

        static string AnschlussVon(IMMDevice dev)
        {
            if (dev.OpenPropertyStore(0, out var store) != 0 || store == null) return null;
            try
            {
                bool usb = false;
                foreach (var k in PkeysAnschluss)
                {
                    var key = k;
                    if (store.GetValue(ref key, out var pv) != 0) continue;
                    try
                    {
                        string s = pv.vt == 31 ? Marshal.PtrToStringUni(pv.p) : null;
                        if (s == null) continue;
                        if (s.Contains("BTH", StringComparison.OrdinalIgnoreCase) || s.Contains("Bluetooth", StringComparison.OrdinalIgnoreCase)) return "Bluetooth";
                        if (s.StartsWith("USB", StringComparison.OrdinalIgnoreCase) || s.Contains(".USB\\", StringComparison.OrdinalIgnoreCase)) usb = true;
                    }
                    finally { PropVariantClear(ref pv); }
                }
                return usb ? "USB" : null;
            }
            catch { return null; }
            finally { Marshal.ReleaseComObject(store); }
        }

        static int? BauformVon(IMMDevice dev)
        {
            if (dev.OpenPropertyStore(0, out var store) != 0 || store == null) return null;
            try
            {
                var key = PkeyBauform;
                if (store.GetValue(ref key, out var pv) != 0) return null;
                try { return pv.vt == 19 /* VT_UI4 */ ? (int)(pv.p.ToInt64() & 0xFFFFFFFF) : null; }
                finally { PropVariantClear(ref pv); }
            }
            catch { return null; }
            finally { Marshal.ReleaseComObject(store); }
        }

        [DllImport("ole32.dll")] static extern int PropVariantClear(ref PropVariant pv);

        // ---------- Benachrichtigungen ----------

        /// <summary>Meldet Geräteänderungen. Die Rückrufe kommen auf COM-Threads – dort nichts Blockierendes tun.</summary>
        public sealed class Beobachter : IDisposable
        {
            readonly IMMDeviceEnumerator _en;
            readonly Client _client;

            public event Action<string, int> StatusGeaendert;          // id, neuer Status
            public event Action<Fluss, string> StandardGeaendert;       // Fluss, neue id (kann null sein)

            public Beobachter()
            {
                _en = NeuerEnumerator();
                _client = new Client(this);
                int hr = _en.RegisterEndpointNotificationCallback(_client);
                if (hr != 0) throw new COMException(T("RegisterEndpointNotificationCallback fehlgeschlagen"), hr);
            }

            public void Dispose()
            {
                try { _en.UnregisterEndpointNotificationCallback(_client); } catch { }
                try { Marshal.ReleaseComObject(_en); } catch { }
            }

            [ComVisible(true)]
            sealed class Client : IMMNotificationClient
            {
                readonly Beobachter _b;
                public Client(Beobachter b) { _b = b; }
                public int OnDeviceStateChanged(string id, int state) { try { _b.StatusGeaendert?.Invoke(id, state); } catch { } return 0; }
                public int OnDeviceAdded(string id) => 0;
                public int OnDeviceRemoved(string id) => 0;
                public int OnDefaultDeviceChanged(int flow, int role, string id)
                {
                    if (role == 0 && (flow == 0 || flow == 1))
                        try { _b.StandardGeaendert?.Invoke((Fluss)flow, id); } catch { }
                    return 0;
                }
                public int OnPropertyValueChanged(string id, PropertyKey key) => 0;
            }
        }

        /// <summary>
        /// Meldet Änderungen der Stummschaltung einzelner Geräte samt Urheber (AutoMute oder jemand anders:
        /// Benutzer, Lautstärkemischer, Tastatur, Programme). Rückrufe kommen auf COM-Threads.
        /// </summary>
        public sealed class StummBeobachter : IDisposable
        {
            readonly object _sperre = new();
            readonly Dictionary<string, (IAudioEndpointVolume Vol, Rueckruf Cb)> _reg = new();

            /// <summary>id, jetzt stumm, Ereignis-Kontext (Audio.AutoMuteKontext = AutoMute selbst)</summary>
            public event Action<string, bool, Guid> StummGeaendert;

            public bool Beobachte(string id)
            {
                lock (_sperre)
                {
                    if (string.IsNullOrEmpty(id) || _reg.ContainsKey(id)) return false;
                    var vol = MitGeraet(id, dev => Lautstaerkeregler(dev));
                    if (vol == null) return false;
                    bool? m = vol.GetMute(out bool x) == 0 ? x : null;
                    var cb = new Rueckruf(this, id, m);
                    if (vol.RegisterControlChangeNotify(cb) != 0) { Marshal.ReleaseComObject(vol); return false; }
                    _reg[id] = (vol, cb);
                    return true;
                }
            }

            public void Vergiss(string id)
            {
                lock (_sperre)
                {
                    if (id == null || !_reg.Remove(id, out var r)) return;
                    try { r.Vol.UnregisterControlChangeNotify(r.Cb); } catch { }
                    try { Marshal.ReleaseComObject(r.Vol); } catch { }
                }
            }

            public void Dispose()
            {
                lock (_sperre) foreach (var id in _reg.Keys.ToList()) Vergiss(id);
            }

            [ComVisible(true)]
            sealed class Rueckruf : IAudioEndpointVolumeCallback
            {
                readonly StummBeobachter _b; readonly string _id; bool? _letzt;
                public Rueckruf(StummBeobachter b, string id, bool? stumm) { _b = b; _id = id; _letzt = stumm; }
                public int OnNotify(IntPtr daten)
                {
                    try
                    {
                        // AUDIO_VOLUME_NOTIFICATION_DATA: GUID guidEventContext; BOOL bMuted; …
                        var kontext = Marshal.PtrToStructure<Guid>(daten);
                        bool stumm = Marshal.ReadInt32(daten, 16) != 0;
                        if (_letzt == stumm) return 0; // nur Lautstärke geändert
                        _letzt = stumm;
                        _b.StummGeaendert?.Invoke(_id, stumm, kontext);
                    }
                    catch { }
                    return 0;
                }
            }
        }

        // ---------- COM-Deklarationen ----------

        [StructLayout(LayoutKind.Sequential)]
        public struct PropertyKey
        {
            public Guid fmtid; public int pid;
            public PropertyKey(Guid f, int p) { fmtid = f; pid = p; }
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct PropVariant
        {
            public ushort vt; public ushort r1, r2, r3;
            public IntPtr p; public IntPtr p2;
        }

        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumeratorKlasse { }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IMMDeviceEnumerator
        {
            [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IMMDeviceCollection devices);
            [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
            [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
            [PreserveSig] int RegisterEndpointNotificationCallback(IMMNotificationClient client);
            [PreserveSig] int UnregisterEndpointNotificationCallback(IMMNotificationClient client);
        }

        [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IMMDeviceCollection
        {
            [PreserveSig] int GetCount(out int count);
            [PreserveSig] int Item(int index, out IMMDevice device);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IMMDevice
        {
            [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object iface);
            [PreserveSig] int OpenPropertyStore(int access, out IPropertyStore store);
            [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
            [PreserveSig] int GetState(out int state);
        }

        [ComImport, Guid("1BE09788-6894-4089-8586-9A2A6C265AC5"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IMMEndpoint
        {
            [PreserveSig] int GetDataFlow(out int flow);
        }

        [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IPropertyStore
        {
            [PreserveSig] int GetCount(out int count);
            [PreserveSig] int GetAt(int i, out PropertyKey key);
            [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant value);
            [PreserveSig] int SetValue(ref PropertyKey key, ref PropVariant value);
            [PreserveSig] int Commit();
        }

        [ComImport, Guid("7991EEC9-7E89-4D85-8390-6C703CEC60C0"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IMMNotificationClient
        {
            [PreserveSig] int OnDeviceStateChanged([MarshalAs(UnmanagedType.LPWStr)] string id, int newState);
            [PreserveSig] int OnDeviceAdded([MarshalAs(UnmanagedType.LPWStr)] string id);
            [PreserveSig] int OnDeviceRemoved([MarshalAs(UnmanagedType.LPWStr)] string id);
            [PreserveSig] int OnDefaultDeviceChanged(int flow, int role, [MarshalAs(UnmanagedType.LPWStr)] string id);
            [PreserveSig] int OnPropertyValueChanged([MarshalAs(UnmanagedType.LPWStr)] string id, PropertyKey key);
        }

        [ComImport, Guid("657804FA-D6AD-4496-8A60-352752AF4F89"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IAudioEndpointVolumeCallback
        {
            [PreserveSig] int OnNotify(IntPtr notifyData);
        }

        [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IAudioEndpointVolume
        {
            [PreserveSig] int RegisterControlChangeNotify(IAudioEndpointVolumeCallback cb);
            [PreserveSig] int UnregisterControlChangeNotify(IAudioEndpointVolumeCallback cb);
            [PreserveSig] int GetChannelCount(out int c);
            [PreserveSig] int SetMasterVolumeLevel(float l, ref Guid g);
            [PreserveSig] int SetMasterVolumeLevelScalar(float l, ref Guid g);
            [PreserveSig] int GetMasterVolumeLevel(out float l);
            [PreserveSig] int GetMasterVolumeLevelScalar(out float l);
            [PreserveSig] int SetChannelVolumeLevel(int ch, float l, ref Guid g);
            [PreserveSig] int SetChannelVolumeLevelScalar(int ch, float l, ref Guid g);
            [PreserveSig] int GetChannelVolumeLevel(int ch, out float l);
            [PreserveSig] int GetChannelVolumeLevelScalar(int ch, out float l);
            [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid g);
            [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
        }
    }
}
