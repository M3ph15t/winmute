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
        public IStummMerker Merker { get; set; } = new DateiMerker();
        /// <summary>So lange nach dem Verbinden gilt eine fremde Stummschaltung als Nachzügler von Gerät/Treiber.</summary>
        public TimeSpan Schutzzeit { get; set; } = TimeSpan.FromSeconds(15);
        readonly Dictionary<string, DateTime> _verbundenUm = new();
        readonly Dictionary<string, int> _zurueckgenommen = new();
        /// <summary>Höchstens so oft wird je Verbindung eine fremde Stummschaltung zurückgenommen (kein Endlos-Wettstreit).</summary>
        public int MaxZuruecknahmen { get; set; } = 5;

        /// <summary>true, wenn im Schutzfenster noch eine Zurücknahme erlaubt ist; zählt sie dann mit.</summary>
        bool Zuruecknehmen(string id, out double sekunden, out int nr)
        {
            nr = 0;
            if (!ImSchutz(id, out sekunden)) return false;
            lock (_sperre)
            {
                _zurueckgenommen.TryGetValue(id, out nr);
                if (nr >= MaxZuruecknahmen) return false;
                _zurueckgenommen[id] = ++nr;
                return true;
            }
        }

        bool ImSchutz(string id, out double sekunden)
        {
            sekunden = 0;
            lock (_sperre)
            {
                if (id == null || !_verbundenUm.TryGetValue(id, out var t)) return false;
                sekunden = (_sys.Jetzt - t).TotalSeconds;
                if (sekunden <= Schutzzeit.TotalSeconds) return true;
                _verbundenUm.Remove(id);
                return false;
            }
        }

        /// <summary>
        /// Jemand anders als AutoMute hat die Stummschaltung eines Wiedergabegeräts geändert. Kurz nach dem Verbinden
        /// eines freigegebenen Geräts ist das der Nachzügler von Gerät oder Treiber und wird einmal zurückgenommen;
        /// sonst gilt es als Einstellung des Benutzers. Liefert true, wenn zurückgenommen wurde.
        /// </summary>
        public bool FremdGeschaltet(string id, string name, bool stumm, string kontext)
        {
            // Windows meldet eine Änderung manchmal doppelt; ist der Zustand inzwischen ein anderer
            // (z. B. schon zurückgenommen), ist die Meldung überholt.
            if (_audio.IstStumm(id) is bool jetzt && jetzt != stumm) return false;
            var k = Konfiguration;
            bool frei = k.IstFreigegeben(name);
            if (stumm && frei && !_sys.Gesperrt && Zuruecknehmen(id, out double s, out int nr))
            {
                bool ok = _audio.SetzeStumm(id, false);
                Log($"Nachkontrolle: {name} wurde {s:0.0} s nach dem Verbinden von außen stummgeschaltet (Kontext {kontext}, {nr}. Mal) -> " + (ok ? "Ton wieder an" : "ließ sich nicht zurücknehmen"));
                return ok;
            }
            bool warGemerkt = Merker.Setze(id, false);
            if (frei || warGemerkt)
                Log($"{name}: von außen {(stumm ? "stummgeschaltet" : "eingeschaltet")} (Kontext {kontext}) – gilt als deine Einstellung");
            return false;
        }

        /// <summary>Rückfall ohne Meldung: kurz nach dem Verbinden nachsehen, ob das Gerät noch Ton hat.</summary>
        public void Nachkontrolle(string id, string name)
        {
            if (_sys.Gesperrt || _audio.IstStumm(id) != true || !Zuruecknehmen(id, out double s, out _)) return;
            bool ok = _audio.SetzeStumm(id, false);
            Log($"Nachkontrolle: {name} war {s:0.0} s nach dem Verbinden stumm, ohne dass AutoMute es geschaltet hat -> " + (ok ? "Ton wieder an" : "ließ sich nicht zurücknehmen"));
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
            try { FreigabeAnwenden(e); }
            catch (Exception ex) { Log($"Freigabe: {e.Beschreibung} -> Fehler: {ex.Message}"); }
            return verzoegert;
        }

        /// <summary>Sperren, Standby und der Aufruf durch die Aufgabenplanung schalten auch freigegebene Geräte stumm.</summary>
        bool FreigabenSchuetzen(Ereignis e) =>
            e != null && e.Typ is not (AusloeserTyp.Gesperrt or AusloeserTyp.Standby or AusloeserTyp.Aufruf) && !_sys.Gesperrt;

        /// <summary>
        /// Freigegebene Ausgabegeräte: beim Verbinden Ton an, beim Trennen wieder stumm; auf Wunsch auch nach dem
        /// Entsperren bzw. beim Start des Dienstes. Läuft nach den Regeln desselben Ereignisses.
        /// </summary>
        void FreigabeAnwenden(Ereignis e)
        {
            var k = Konfiguration;
            if (k.Freigaben.Count == 0) return;

            if (e.Typ == AusloeserTyp.GeraetGetrennt) { lock (_sperre) { _verbundenUm.Remove(e.GeraetId ?? ""); _zurueckgenommen.Remove(e.GeraetId ?? ""); } return; }
            // Beim Trennen bleibt die Stummschaltung des Geräts, wie sie ist (es ist ja weg); die eingebauten
            // Lautsprecher, auf die Windows zurückfällt, schaltet die Regel „Audiogerät wechselt“ stumm.
            bool verbunden = e.Typ == AusloeserTyp.GeraetVerbunden && e.Fluss != Fluss.Aufnahme && k.IstFreigegeben(e.GeraetName);
            bool wieder = k.FreigabeNachEntsperren && e.Typ is AusloeserTyp.Entsperrt or AusloeserTyp.Aufgewacht or AusloeserTyp.WaechterStart;
            if (!verbunden && !wieder) return;
            if (_sys.Gesperrt)
            {
                if (verbunden) Log($"Freigabe: {e.Beschreibung} -> Rechner ist gesperrt, bleibt stumm");
                return;
            }

            if (verbunden)
            {
                bool? stumm = _audio.IstStumm(e.GeraetId);
                if (stumm == false)
                {
                    lock (_sperre) { _verbundenUm[e.GeraetId] = _sys.Jetzt; _zurueckgenommen.Remove(e.GeraetId); }
                    Log($"Freigabe: {e.Beschreibung} -> hat Ton");
                    return;
                }
                if (stumm == true && !Merker.Enthaelt(e.GeraetId)) { Log($"Freigabe: {e.Beschreibung} -> war von Hand stummgeschaltet, bleibt stumm"); return; }
                bool ok = _audio.SetzeStumm(e.GeraetId, false);
                if (ok) { Merker.Setze(e.GeraetId, false); lock (_sperre) { _verbundenUm[e.GeraetId] = _sys.Jetzt; _zurueckgenommen.Remove(e.GeraetId); } }
                Log($"Freigabe: {e.Beschreibung} -> " + (ok ? "Ton an (AutoMute hatte es stummgeschaltet)" : "Stummschaltung ließ sich nicht aufheben"));
                return;
            }

            // Entsperren/Anmeldung: nur, was AutoMute selbst stummgeschaltet hat
            var ziele = _audio.Geraete(true)
                .Where(g => g.Fluss == Fluss.Wiedergabe && k.IstFreigegeben(g.Name) && Merker.Enthaelt(g.Id) && _audio.IstStumm(g.Id) == true).ToList();
            if (ziele.Count == 0) return;
            var an = ziele.Where(g => _audio.SetzeStumm(g.Id, false)).ToList();
            foreach (var g in an) Merker.Setze(g.Id, false);
            Log($"Freigabe: {e.Beschreibung} -> " + (an.Count > 0 ? "Ton an: " + string.Join(", ", an.Select(g => g.Name)) : "Stummschaltung ließ sich nicht aufheben"));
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
                            string t = a.Typ == AktionTyp.Stumm ? $"{n} Gerät(e) stummgeschaltet" : $"Stummschaltung bei {n} Gerät(en) aufgehoben";
                            if (ausgelassen.Count > 0) t += $" (freigegeben, bleibt an: {string.Join(", ", ausgelassen)})";
                            teile.Add(t);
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
