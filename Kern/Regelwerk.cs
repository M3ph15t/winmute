// Wertet Ereignisse gegen die Regeln aus und führt die Aktionen aus.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace AutoMute.Kern
{
    public sealed class Ereignis
    {
        public AusloeserTyp Typ { get; init; }
        public Fluss? Fluss { get; init; }
        public string GeraetId { get; init; }
        public string GeraetName { get; init; }
        public string VorherId { get; init; }
        public string VorherName { get; init; }
        public string Text { get; init; }

        public string Beschreibung
        {
            get
            {
                string fl = Fluss == Kern.Fluss.Aufnahme ? "Mikrofon" : "Wiedergabe";
                return Typ switch
                {
                    AusloeserTyp.Gesperrt => "Gesperrt",
                    AusloeserTyp.Entsperrt => "Entsperrt",
                    AusloeserTyp.Standby => "Standby/Ruhezustand",
                    AusloeserTyp.Aufgewacht => "Aufgewacht",
                    AusloeserTyp.StandardGeaendert => $"Standard-{fl}: {VorherName ?? "–"} → {GeraetName ?? "kein Gerät"}",
                    AusloeserTyp.GeraetGetrennt => $"getrennt: {GeraetName}",
                    AusloeserTyp.GeraetVerbunden => $"verbunden: {GeraetName}",
                    AusloeserTyp.AufAkku => "Netzteil getrennt",
                    AusloeserTyp.AufNetz => "Netzteil angeschlossen",
                    AusloeserTyp.WaechterStart => "Hintergrunddienst gestartet",
                    AusloeserTyp.Aufruf => $"Aufruf „{Text}“",
                    _ => Typ.ToString()
                };
            }
        }
    }

    public interface ISystemZustand
    {
        bool Gesperrt { get; }
        bool? AmAkku { get; }
        bool ProgrammLaeuft(string name);
        DateTime Jetzt { get; }
    }

    public sealed class EchterSystemZustand : ISystemZustand
    {
        /// <summary>Vom Hintergrunddienst gesetzt; ohne Dienst gilt LogonUI.exe als Zeichen für „gesperrt“.</summary>
        public bool? GesperrtBekannt { get; set; }
        public bool Gesperrt => GesperrtBekannt ?? ProgrammLaeuft("LogonUI");
        public DateTime Jetzt => DateTime.Now;

        public bool? AmAkku
        {
            get
            {
                if (!GetSystemPowerStatus(out var s)) return null;
                return s.ACLineStatus switch { 0 => true, 1 => false, _ => null };
            }
        }

        public bool ProgrammLaeuft(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return false;
            foreach (var teil in name.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var n = teil.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? teil[..^4] : teil;
                var p = Process.GetProcessesByName(n);
                bool da = p.Length > 0;
                foreach (var x in p) x.Dispose();
                if (da) return true;
            }
            return false;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct SystemPowerStatus { public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag; public int BatteryLifeTime, BatteryFullLifeTime; }
        [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out SystemPowerStatus s);
    }

    public sealed class Regelwerk
    {
        readonly IAudioZugriff _audio;
        readonly ISystemZustand _sys;
        readonly object _sperre = new();
        readonly Dictionary<string, DateTime> _zuletzt = new();
        Konfiguration _konf = new();

        public Action<string> Log { get; set; } = Protokoll.Schreibe;
        /// <summary>Gleiche Regel + gleicher Auslöser + gleiche Richtung innerhalb dieser Zeit wird nur einmal ausgeführt.</summary>
        public TimeSpan Sperrzeit { get; set; } = TimeSpan.FromMilliseconds(1500);

        public Regelwerk(IAudioZugriff audio, ISystemZustand sys) { _audio = audio; _sys = sys; }

        public Konfiguration Konfiguration
        {
            get { lock (_sperre) return _konf; }
            set { lock (_sperre) _konf = value ?? new Konfiguration(); }
        }

        /// <summary>Verarbeitet ein Ereignis. Liefert die Aufgaben verzögerter Regeln (zum Abwarten im Einmal-Modus).</summary>
        public List<Task> Verarbeite(Ereignis e)
        {
            var verzoegert = new List<Task>();
            List<Regel> regeln;
            lock (_sperre) regeln = _konf.Regeln.ToList();

            foreach (var r in regeln)
            {
                if (!r.Aktiv || !r.Ausloeser.Any(a => AusloeserPasst(a, e))) continue;
                if (!BedingungenErfuellt(r, e, out string grund)) { Log($"{r.Name}: {e.Beschreibung} -> übersprungen ({grund})"); continue; }

                string schluessel = r.Name + "|" + e.Typ + "|" + e.Fluss;
                var jetzt = DateTime.UtcNow;
                lock (_sperre)
                {
                    if (_zuletzt.TryGetValue(schluessel, out var t) && jetzt - t < Sperrzeit) continue;
                    _zuletzt[schluessel] = jetzt;
                }

                if (r.VerzoegerungMs > 0)
                {
                    var regel = r;
                    verzoegert.Add(Task.Run(async () =>
                    {
                        await Task.Delay(TimeSpan.FromMilliseconds(regel.VerzoegerungMs));
                        if (!BedingungenErfuellt(regel, e, out string g2)) { Log($"{regel.Name}: {e.Beschreibung} -> nach Verzögerung übersprungen ({g2})"); return; }
                        Log($"{regel.Name}: {e.Beschreibung} -> {FuehreAus(regel, e)}");
                    }));
                }
                else Log($"{r.Name}: {e.Beschreibung} -> {FuehreAus(r, e)}");
            }
            return verzoegert;
        }

        public static bool NamePasst(string name, string filter)
        {
            if (string.IsNullOrWhiteSpace(filter)) return true;
            if (string.IsNullOrEmpty(name)) return false;
            return filter.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                         .Any(f => name.Contains(f, StringComparison.OrdinalIgnoreCase));
        }

        static bool RichtungPasst(Richtung r, Fluss? f) =>
            r == Richtung.Beide || f == null || (r == Richtung.Wiedergabe && f == Fluss.Wiedergabe) || (r == Richtung.Aufnahme && f == Fluss.Aufnahme);

        public static bool AusloeserPasst(Ausloeser a, Ereignis e)
        {
            if (a.Typ != e.Typ) return false;
            switch (a.Typ)
            {
                case AusloeserTyp.StandardGeaendert:
                    return RichtungPasst(a.Richtung, e.Fluss);
                case AusloeserTyp.GeraetGetrennt:
                case AusloeserTyp.GeraetVerbunden:
                    return RichtungPasst(a.Richtung, e.Fluss) && NamePasst(e.GeraetName, a.Geraet);
                case AusloeserTyp.Aufruf:
                    return string.IsNullOrWhiteSpace(a.Text) || string.Equals(a.Text.Trim(), e.Text, StringComparison.OrdinalIgnoreCase);
                default:
                    return true;
            }
        }

        IEnumerable<Fluss> Fluesse(Richtung r) => r switch
        {
            Richtung.Wiedergabe => new[] { Fluss.Wiedergabe },
            Richtung.Aufnahme => new[] { Fluss.Aufnahme },
            _ => new[] { Fluss.Wiedergabe, Fluss.Aufnahme }
        };

        public bool BedingungenErfuellt(Regel r, Ereignis e, out string grund)
        {
            foreach (var b in r.Bedingungen)
            {
                if (!BedingungErfuellt(b, e)) { grund = "Bedingung nicht erfüllt: " + b.Beschreibung(); return false; }
            }
            grund = null;
            return true;
        }

        bool BedingungErfuellt(Bedingung b, Ereignis e)
        {
            switch (b.Typ)
            {
                case BedingungTyp.StandardIst:
                    return Fluesse(b.Richtung).Any(f => NamePasst(_audio.Name(_audio.StandardId(f)), b.Geraet));
                case BedingungTyp.StandardIstNicht:
                    return !Fluesse(b.Richtung).Any(f => NamePasst(_audio.Name(_audio.StandardId(f)), b.Geraet));
                case BedingungTyp.VorherigesStandardWar:
                    return e.Typ == AusloeserTyp.StandardGeaendert && RichtungPasst(b.Richtung, e.Fluss) && NamePasst(e.VorherName, b.Geraet);
                case BedingungTyp.EreignisGeraetIst:
                    return NamePasst(e.GeraetName, b.Geraet);
                case BedingungTyp.GeraetVerbunden:
                case BedingungTyp.GeraetNichtVerbunden:
                {
                    var fl = Fluesse(b.Richtung).ToHashSet();
                    bool da = _audio.Geraete(true).Any(g => fl.Contains(g.Fluss) && NamePasst(g.Name, b.Geraet));
                    return b.Typ == BedingungTyp.GeraetVerbunden ? da : !da;
                }
                case BedingungTyp.Uhrzeit:
                {
                    if (!Uhrzeit(b.Von, out var von) || !Uhrzeit(b.Bis, out var bis)) return false;
                    var t = _sys.Jetzt.TimeOfDay;
                    return von <= bis ? t >= von && t < bis : t >= von || t < bis;
                }
                case BedingungTyp.AmAkku: return _sys.AmAkku == true;
                case BedingungTyp.AmNetz: return _sys.AmAkku == false;
                case BedingungTyp.ProgrammLaeuft: return _sys.ProgrammLaeuft(b.Programm);
                case BedingungTyp.ProgrammLaeuftNicht: return !_sys.ProgrammLaeuft(b.Programm);
                case BedingungTyp.SitzungGesperrt: return _sys.Gesperrt;
                case BedingungTyp.SitzungEntsperrt: return !_sys.Gesperrt;
                default: return false;
            }
        }

        public static bool Uhrzeit(string s, out TimeSpan t) =>
            TimeSpan.TryParseExact((s ?? "").Trim(), new[] { @"h\:mm", @"hh\:mm" }, CultureInfo.InvariantCulture, out t);

        List<string> Ziele(Aktion a, Ereignis e)
        {
            switch (a.Ziel)
            {
                case Ziel.StandardWiedergabe: { var id = _audio.StandardId(Fluss.Wiedergabe); return id == null ? new() : new() { id }; }
                case Ziel.StandardAufnahme: { var id = _audio.StandardId(Fluss.Aufnahme); return id == null ? new() : new() { id }; }
                case Ziel.EreignisGeraet: return e?.GeraetId == null ? new() : new() { e.GeraetId };
            }
            var alle = _audio.Geraete(true);
            return a.Ziel switch
            {
                Ziel.AlleWiedergabe => alle.Where(g => g.Fluss == Fluss.Wiedergabe).Select(g => g.Id).ToList(),
                Ziel.AlleAufnahme => alle.Where(g => g.Fluss == Fluss.Aufnahme).Select(g => g.Id).ToList(),
                Ziel.GeraetMitName => string.IsNullOrWhiteSpace(a.Geraet) ? new() : alle.Where(g => NamePasst(g.Name, a.Geraet)).Select(g => g.Id).ToList(),
                _ => alle.Select(g => g.Id).ToList(),
            };
        }

        /// <summary>Führt die Aktionen einer Regel aus und liefert einen kurzen Bericht.</summary>
        public string FuehreAus(Regel r, Ereignis e)
        {
            var teile = new List<string>();
            foreach (var a in r.Aktionen)
            {
                try
                {
                    switch (a.Typ)
                    {
                        case AktionTyp.Warten:
                            System.Threading.Thread.Sleep(TimeSpan.FromMilliseconds(Math.Clamp(a.Wert, 0, 60_000)));
                            teile.Add($"{a.Wert:0} ms gewartet");
                            break;
                        case AktionTyp.Stumm:
                        case AktionTyp.StummAufheben:
                        {
                            var ids = Ziele(a, e);
                            int n = ids.Count(id => _audio.SetzeStumm(id, a.Typ == AktionTyp.Stumm));
                            teile.Add(a.Typ == AktionTyp.Stumm ? $"{n} Gerät(e) stummgeschaltet" : $"Stummschaltung bei {n} Gerät(en) aufgehoben");
                            break;
                        }
                        case AktionTyp.Lautstaerke:
                        {
                            var ids = Ziele(a, e);
                            int n = ids.Count(id => _audio.SetzeLautstaerke(id, (float)(Math.Clamp(a.Wert, 0, 100) / 100.0)));
                            teile.Add($"Lautstärke {a.Wert:0} % bei {n} Gerät(en)");
                            break;
                        }
                    }
                }
                catch (Exception ex) { teile.Add($"Fehler bei „{a.Beschreibung()}“: {ex.Message}"); }
            }
            return teile.Count == 0 ? "keine Aktion" : string.Join("; ", teile);
        }
    }
}
