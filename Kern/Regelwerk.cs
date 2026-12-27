// Wertet Ereignisse gegen die Regeln aus und führt die Aktionen aus.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using static AutoMute.Kern.Sprachen;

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
                return Typ switch
                {
                    AusloeserTyp.Gesperrt => T("Gesperrt"),
                    AusloeserTyp.Entsperrt => T("Entsperrt"),
                    AusloeserTyp.Standby => T("Standby/Ruhezustand"),
                    AusloeserTyp.Aufgewacht => T("Aufgewacht"),
                    AusloeserTyp.StandardGeaendert => T(Fluss == Kern.Fluss.Aufnahme ? "Standard-Mikrofon: {0} → {1}" : "Standard-Wiedergabe: {0} → {1}", VorherName ?? "–", GeraetName ?? T("kein Gerät")),
                    AusloeserTyp.GeraetGetrennt => T("getrennt: {0}", GeraetName),
                    AusloeserTyp.GeraetVerbunden => T("verbunden: {0}", GeraetName),
                    AusloeserTyp.AufAkku => T("Netzteil getrennt"),
                    AusloeserTyp.AufNetz => T("Netzteil angeschlossen"),
                    AusloeserTyp.WaechterStart => T("Hintergrunddienst gestartet"),
                    AusloeserTyp.Aufruf => T("Aufruf „{0}“", Text),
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
        public IStummMerker Merker { get; set; } = new DateiMerker();
        /// <summary>Letzter vom Benutzer gewählter Zustand je freigegebenem Kopfhörer.</summary>
        public IStatusSpeicher Status { get; set; } = new DateiStatus();
        /// <summary>Bittet den Dienst, Nachkontrolle(id, name) nach so vielen Millisekunden aufzurufen.</summary>
        public Action<string, string, int> Spaeter { get; set; } = (_, _, _) => { };

        /// <summary>So oft wird sofort korrigiert; danach nur noch mit wachsendem Abstand (kein Endlos-Wettstreit).</summary>
        public const int SofortVersuche = 3;
        public static readonly int[] PausenMs = { 700, 1500, 3000, 6000, 12000 };
        /// <summary>Nach so langer Ruhe beginnt die Zählung von vorn.</summary>
        static readonly TimeSpan Ruhe = TimeSpan.FromSeconds(30);
        readonly Dictionary<string, (int Nr, DateTime Zuletzt)> _korrekturen = new();

        /// <summary>Soll-Zustand eines freigegebenen Geräts: wie zuletzt vom Benutzer gewählt, sonst Ton an.</summary>
        bool SollStumm(string name) => Status.Stumm(name) ?? false;

        int NaechsteKorrektur(string id)
        {
            lock (_sperre)
            {
                int nr = _korrekturen.TryGetValue(id, out var k) && _sys.Jetzt - k.Zuletzt < Ruhe ? k.Nr + 1 : 1;
                _korrekturen[id] = (nr, _sys.Jetzt);
                return nr;
            }
        }

        /// <summary>Stellt den Soll-Zustand her. Hat AutoMute das Gerät inzwischen selbst stummgeschaltet (Sperren, Standby), gilt das.</summary>
        bool SollHerstellen(string id, bool soll)
        {
            bool ok = _audio.SetzeStumm(id, soll);
            if (!soll && Merker.Enthaelt(id)) _audio.SetzeStumm(id, true); // Aufgaben-Aufruf kam dazwischen
            return ok;
        }

        /// <summary>
        /// Jemand anders als AutoMute hat die Stummschaltung eines Wiedergabegeräts geändert. Der Realtek-Dienst zählt nie
        /// als Benutzer: Was er an einem freigegebenen Gerät verstellt, wird zurückgenommen. Alles andere ist die
        /// Einstellung des Benutzers und wird gespeichert. Liefert true, wenn zurückgenommen wurde.
        /// </summary>
        public bool FremdGeschaltet(string id, string name, bool stumm, Guid kontext)
        {
            // Windows meldet eine Änderung manchmal doppelt; ist der Zustand inzwischen ein anderer
            // (z. B. schon zurückgenommen), ist die Meldung überholt.
            if (_audio.IstStumm(id) is bool jetzt && jetzt != stumm) return false;
            bool frei = Konfiguration.IstFreigegeben(name);
            string wie = stumm ? T("stummgeschaltet") : T("eingeschaltet");

            if (kontext == Audio.RealtekKontext)
            {
                if (!frei)
                {
                    if (!stumm && Merker.Setze(id, false)) Log(T("{0}: vom Realtek-Audiodienst eingeschaltet", name));
                    return false;
                }
                bool soll = SollStumm(name);
                if (stumm == soll || _sys.Gesperrt || Merker.Enthaelt(id)) return false;
                int nr = NaechsteKorrektur(id);
                if (nr > SofortVersuche)
                {
                    int i = nr - SofortVersuche - 1;
                    if (i < PausenMs.Length) Spaeter(id, name, PausenMs[i]);
                    else if (i == PausenMs.Length) Log(T("{0}: Realtek-Audiodienst schaltet immer wieder um, AutoMute gibt vorerst auf (gespeichert bleibt: {1})", name, soll ? T("stumm") : T("Ton an")));
                    return false;
                }
                bool ok = SollHerstellen(id, soll);
                Log(T("{0}: vom Realtek-Audiodienst {1} ({2}. Mal) -> ", name, wie, nr) + (!ok ? T("ließ sich nicht zurücknehmen") : soll ? T("wieder stumm") : T("Ton wieder an")));
                return ok;
            }

            bool warGemerkt = Merker.Setze(id, false);
            if (frei) Status.Setze(name, stumm);
            if (frei || warGemerkt)
                Log(T(frei ? "{0}: von außen {1} (Kontext {2}) – gilt als deine Einstellung und ist gespeichert"
                           : "{0}: von außen {1} (Kontext {2}) – gilt als deine Einstellung", name, wie, kontext == Guid.Empty ? T("leer") : kontext));
            return false;
        }

        /// <summary>Kurz nach dem Verbinden bzw. nach einem Wettstreit nachsehen, ob das Gerät noch seinen gespeicherten Zustand hat.</summary>
        public void Nachkontrolle(string id, string name)
        {
            if (_sys.Gesperrt || Merker.Enthaelt(id) || !Konfiguration.IstFreigegeben(name)) return;
            bool soll = SollStumm(name);
            if (_audio.IstStumm(id) is not bool ist || ist == soll) return;
            bool ok = SollHerstellen(id, soll);
            Log(T("Nachkontrolle: {0} -> ", name) + (!ok ? T("ließ sich nicht umschalten") : soll ? T("wieder stumm wie gespeichert") : T("Ton wieder an wie gespeichert")));
        }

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
                if (!BedingungenErfuellt(r, e, out string grund)) { Log(T("{0}: {1} -> übersprungen ({2})", r.Name, e.Beschreibung, grund)); continue; }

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
                        if (!BedingungenErfuellt(regel, e, out string g2)) { Log(T("{0}: {1} -> nach Verzögerung übersprungen ({2})", regel.Name, e.Beschreibung, g2)); return; }
                        Log($"{regel.Name}: {e.Beschreibung} -> {FuehreAus(regel, e)}");
                    }));
                }
                else Log($"{r.Name}: {e.Beschreibung} -> {FuehreAus(r, e)}");
            }
            try { FreigabeAnwenden(e); }
            catch (Exception ex) { Log(T("Freigabe: {0} -> Fehler: {1}", e.Beschreibung, ex.Message)); }
            return verzoegert;
        }

        /// <summary>Sperren, Standby und der Aufruf durch die Aufgabenplanung schalten auch freigegebene Geräte stumm.</summary>
        bool FreigabenSchuetzen(Ereignis e) =>
            e != null && e.Typ is not (AusloeserTyp.Gesperrt or AusloeserTyp.Standby or AusloeserTyp.Aufruf) && !_sys.Gesperrt;

        /// <summary>
        /// Freigegebene Ausgabegeräte: beim Verbinden den gespeicherten Zustand herstellen; auf Wunsch auch nach dem
        /// Entsperren bzw. beim Start des Dienstes. Läuft nach den Regeln desselben Ereignisses.
        /// </summary>
        void FreigabeAnwenden(Ereignis e)
        {
            var k = Konfiguration;
            if (k.Freigaben.Count == 0) return;

            if (e.Typ == AusloeserTyp.GeraetGetrennt) { lock (_sperre) _korrekturen.Remove(e.GeraetId ?? ""); return; }
            // Beim Trennen bleibt die Stummschaltung des Geräts, wie sie ist (es ist ja weg); die eingebauten
            // Lautsprecher, auf die Windows zurückfällt, schaltet die Regel „Audiogerät wechselt“ stumm.
            bool verbunden = e.Typ == AusloeserTyp.GeraetVerbunden && e.Fluss != Fluss.Aufnahme && k.IstFreigegeben(e.GeraetName);
            bool wieder = k.FreigabeNachEntsperren && e.Typ is AusloeserTyp.Entsperrt or AusloeserTyp.Aufgewacht or AusloeserTyp.WaechterStart;
            if (!verbunden && !wieder) return;
            if (_sys.Gesperrt)
            {
                if (verbunden) Log(T("Freigabe: {0} -> Rechner ist gesperrt, bleibt stumm", e.Beschreibung));
                return;
            }

            if (verbunden)
            {
                bool soll = SollStumm(e.GeraetName);
                string woher = Status.Stumm(e.GeraetName) == null ? T("noch nichts gespeichert") : T("wie gespeichert");
                Merker.Setze(e.GeraetId, false);
                bool ok = _audio.IstStumm(e.GeraetId) == soll || _audio.SetzeStumm(e.GeraetId, soll);
                Log(T("Freigabe: {0} -> ", e.Beschreibung) + (ok ? (soll ? T("stumm") : T("Ton an")) + $" ({woher})" : T("ließ sich nicht umschalten")));
                return;
            }

            // Entsperren/Anmeldung: alles außer dem, was der Benutzer selbst stummgeschaltet hat
            var ziele = _audio.Geraete(true)
                .Where(g => g.Fluss == Fluss.Wiedergabe && k.IstFreigegeben(g.Name) && !SollStumm(g.Name) && _audio.IstStumm(g.Id) == true).ToList();
            if (ziele.Count == 0) return;
            foreach (var g in ziele) Merker.Setze(g.Id, false);
            var an = ziele.Where(g => _audio.SetzeStumm(g.Id, false)).ToList();
            Log(T("Freigabe: {0} -> ", e.Beschreibung) + (an.Count > 0 ? T("Ton an: ") + string.Join(", ", an.Select(g => g.Name)) : T("Stummschaltung ließ sich nicht aufheben")));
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
                if (!BedingungErfuellt(b, e)) { grund = T("Bedingung nicht erfüllt: ") + b.Beschreibung(); return false; }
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
                            teile.Add(T("{0:0} ms gewartet", a.Wert));
                            break;
                        case AktionTyp.Stumm:
                        case AktionTyp.StummAufheben:
                        {
                            var ids = Ziele(a, e);
                            var ausgelassen = new List<string>();
                            var k = Konfiguration;
                            // Freigegebene Ausgabegeräte bleiben bei Sammel-Zielen an (außer Sperren/Standby/Aufgabenplanung)
                            if (a.Typ == AktionTyp.Stumm && k.Freigaben.Count > 0 && a.Ziel is Ziel.Alle or Ziel.AlleWiedergabe or Ziel.StandardWiedergabe
                                && FreigabenSchuetzen(e))
                            {
                                foreach (var id in ids.ToList())
                                {
                                    string name = _audio.Name(id);
                                    if (k.IstFreigegeben(name) && _audio.FlussVon(id) == Fluss.Wiedergabe) { ids.Remove(id); ausgelassen.Add(name); }
                                }
                            }
                            int n = 0;
                            foreach (var id in ids)
                            {
                                if (a.Typ == AktionTyp.Stumm)
                                {
                                    // Freigegebene vor dem Schalten merken: Der Realtek-Dienst kann sie schon stummgeschaltet haben,
                                    // und die Rücknahme muss wissen, dass die Stummschaltung jetzt gewollt ist.
                                    string name = _audio.Name(id);
                                    if (k.IstFreigegeben(name) && _audio.FlussVon(id) == Fluss.Wiedergabe && !SollStumm(name)) Merker.Setze(id, true);
                                    bool? vorher = _audio.IstStumm(id);
                                    if (!_audio.SetzeStumm(id, true)) continue;
                                    n++;
                                    if (vorher == false) Merker.Setze(id, true); // nur, wenn AutoMute den Ton weggenommen hat
                                }
                                else
                                {
                                    if (!_audio.SetzeStumm(id, false)) continue;
                                    n++;
                                    Merker.Setze(id, false);
                                }
                            }
                            string t = a.Typ == AktionTyp.Stumm ? Tn(n, "{0} Gerät(e) stummgeschaltet") : Tn(n, "Stummschaltung bei {0} Gerät(en) aufgehoben");
                            if (ausgelassen.Count > 0) t += T(" (freigegeben, bleibt an: {0})", string.Join(", ", ausgelassen));
                            teile.Add(t);
                            break;
                        }
                        case AktionTyp.Lautstaerke:
                        {
                            var ids = Ziele(a, e);
                            int n = ids.Count(id => _audio.SetzeLautstaerke(id, (float)(Math.Clamp(a.Wert, 0, 100) / 100.0)));
                            teile.Add(Tn(n, "Lautstärke {1:0} % bei {0} Gerät(en)", a.Wert));
                            break;
                        }
                    }
                }
                catch (Exception ex) { teile.Add(T("Fehler bei „{0}“: {1}", a.Beschreibung(), ex.Message)); }
            }
            return teile.Count == 0 ? T("keine Aktion") : string.Join("; ", teile);
        }
    }
}
