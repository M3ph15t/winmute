// Regelmodell: Wenn (einer der Auslöser) und (alle Bedingungen) dann (alle Aktionen der Reihe nach).
// Gespeichert als regeln.json neben AutoMute.exe-Daten in %LocalAppData%\AutoMute\.
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AutoMute.Kern
{
    public enum AusloeserTyp
    {
        Gesperrt, Entsperrt, Standby, Aufgewacht,
        StandardGeaendert, GeraetGetrennt, GeraetVerbunden,
        AufAkku, AufNetz, WaechterStart, Aufruf
    }

    public enum BedingungTyp
    {
        StandardIst, StandardIstNicht, VorherigesStandardWar, EreignisGeraetIst,
        GeraetVerbunden, GeraetNichtVerbunden, Uhrzeit, AmAkku, AmNetz,
        ProgrammLaeuft, ProgrammLaeuftNicht, SitzungGesperrt, SitzungEntsperrt
    }

    public enum AktionTyp { Stumm, StummAufheben, Lautstaerke, Warten }

    public enum Richtung { Beide, Wiedergabe, Aufnahme }

    public enum Ziel { Alle, AlleWiedergabe, AlleAufnahme, StandardWiedergabe, StandardAufnahme, EreignisGeraet, GeraetMitName }

    public sealed record Auswahl(object Wert, string Text);

    /// <summary>Anzeigetexte für die Oberfläche und die Zusammenfassung.</summary>
    public static class Texte
    {
        public static readonly Auswahl[] Ausloeser =
        {
            new(AusloeserTyp.Gesperrt, "Rechner wird gesperrt"),
            new(AusloeserTyp.Entsperrt, "Rechner wird entsperrt"),
            new(AusloeserTyp.Standby, "Standby oder Ruhezustand beginnt"),
            new(AusloeserTyp.Aufgewacht, "Aufwachen aus Standby"),
            new(AusloeserTyp.StandardGeaendert, "Standard-Audiogerät wechselt"),
            new(AusloeserTyp.GeraetGetrennt, "Audiogerät wird getrennt"),
            new(AusloeserTyp.GeraetVerbunden, "Audiogerät wird verbunden"),
            new(AusloeserTyp.AufAkku, "Netzteil wird getrennt (Akku)"),
            new(AusloeserTyp.AufNetz, "Netzteil wird angeschlossen"),
            new(AusloeserTyp.WaechterStart, "Hintergrunddienst startet (Anmeldung)"),
            new(AusloeserTyp.Aufruf, "Aufruf von außen (Aufgabenplanung)"),
        };

        public static readonly Auswahl[] Bedingungen =
        {
            new(BedingungTyp.StandardIst, "Standardgerät heißt …"),
            new(BedingungTyp.StandardIstNicht, "Standardgerät heißt nicht …"),
            new(BedingungTyp.VorherigesStandardWar, "Vorheriges Standardgerät hieß …"),
            new(BedingungTyp.EreignisGeraetIst, "Betroffenes Gerät heißt …"),
            new(BedingungTyp.GeraetVerbunden, "Gerät ist verbunden"),
            new(BedingungTyp.GeraetNichtVerbunden, "Gerät ist nicht verbunden"),
            new(BedingungTyp.Uhrzeit, "Uhrzeit liegt zwischen"),
            new(BedingungTyp.AmAkku, "Läuft am Akku"),
            new(BedingungTyp.AmNetz, "Läuft am Netzteil"),
            new(BedingungTyp.ProgrammLaeuft, "Programm läuft"),
            new(BedingungTyp.ProgrammLaeuftNicht, "Programm läuft nicht"),
            new(BedingungTyp.SitzungGesperrt, "Rechner ist gesperrt"),
            new(BedingungTyp.SitzungEntsperrt, "Rechner ist entsperrt"),
        };

        public static readonly Auswahl[] Aktionen =
        {
            new(AktionTyp.Stumm, "Stummschalten"),
            new(AktionTyp.StummAufheben, "Stummschaltung aufheben"),
            new(AktionTyp.Lautstaerke, "Lautstärke setzen"),
            new(AktionTyp.Warten, "Warten"),
        };

        public static readonly Auswahl[] Richtungen =
        {
            new(Richtung.Beide, "Wiedergabe und Aufnahme"),
            new(Richtung.Wiedergabe, "Wiedergabe"),
            new(Richtung.Aufnahme, "Aufnahme"),
        };

        public static readonly Auswahl[] Ziele =
        {
            new(Ziel.Alle, "alle Geräte (Lautsprecher und Mikrofone)"),
            new(Ziel.AlleWiedergabe, "alle Wiedergabegeräte"),
            new(Ziel.AlleAufnahme, "alle Mikrofone"),
            new(Ziel.StandardWiedergabe, "Standard-Wiedergabegerät"),
            new(Ziel.StandardAufnahme, "Standard-Mikrofon"),
            new(Ziel.EreignisGeraet, "betroffenes Gerät"),
            new(Ziel.GeraetMitName, "Gerät mit Namen …"),
        };

        public static string Von(IEnumerable<Auswahl> liste, object wert) =>
            liste.FirstOrDefault(a => Equals(a.Wert, wert))?.Text ?? wert?.ToString();

        /// <summary>„Technics|HDB“ -> „Technics“ oder „HDB“</summary>
        public static string Namen(string filter) =>
            string.Join(" oder ", (filter ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(n => $"„{n}“"));

        public static string RichtungKurz(Richtung r) => r switch
        {
            Richtung.Wiedergabe => " (Wiedergabe)",
            Richtung.Aufnahme => " (Aufnahme)",
            _ => ""
        };
    }

    public abstract class Beobachtbar : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;
        protected void Melde([CallerMemberName] string name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        protected bool Setze<T>(ref T feld, T wert, [CallerMemberName] string name = null)
        {
            if (EqualityComparer<T>.Default.Equals(feld, wert)) return false;
            feld = wert; Melde(name); return true;
        }
    }

    public sealed class Ausloeser : Beobachtbar
    {
        AusloeserTyp _typ; Richtung _richtung; string _geraet = ""; string _text = "";
        public AusloeserTyp Typ { get => _typ; set { if (Setze(ref _typ, value)) { Melde(nameof(ZeigeRichtung)); Melde(nameof(ZeigeGeraet)); Melde(nameof(ZeigeText)); } } }
        public Richtung Richtung { get => _richtung; set => Setze(ref _richtung, value); }
        public string Geraet { get => _geraet; set => Setze(ref _geraet, value ?? ""); }
        public string Text { get => _text; set => Setze(ref _text, value ?? ""); }

        [JsonIgnore] public bool ZeigeRichtung => Typ is AusloeserTyp.StandardGeaendert or AusloeserTyp.GeraetGetrennt or AusloeserTyp.GeraetVerbunden;
        [JsonIgnore] public bool ZeigeGeraet => Typ is AusloeserTyp.GeraetGetrennt or AusloeserTyp.GeraetVerbunden;
        [JsonIgnore] public bool ZeigeText => Typ == AusloeserTyp.Aufruf;

        /// <summary>Als Nebensatz nach „Wenn …“.</summary>
        public string Beschreibung()
        {
            string geraet = Geraet.Trim().Length > 0 ? Texte.Namen(Geraet) : "ein Audiogerät";
            string art = Richtung switch { Richtung.Wiedergabe => "Wiedergabegerät", Richtung.Aufnahme => "Mikrofon", _ => "Audiogerät" };
            if (Geraet.Trim().Length == 0 && Richtung == Richtung.Wiedergabe) geraet = "ein Wiedergabegerät";
            if (Geraet.Trim().Length == 0 && Richtung == Richtung.Aufnahme) geraet = "ein Mikrofon";
            return Typ switch
            {
                AusloeserTyp.Gesperrt => "der Rechner gesperrt wird",
                AusloeserTyp.Entsperrt => "der Rechner entsperrt wird",
                AusloeserTyp.Standby => "Standby oder Ruhezustand beginnt",
                AusloeserTyp.Aufgewacht => "der Rechner aus dem Standby aufwacht",
                AusloeserTyp.StandardGeaendert => $"das Standard-{art} wechselt",
                AusloeserTyp.GeraetGetrennt => $"{geraet} getrennt wird",
                AusloeserTyp.GeraetVerbunden => $"{geraet} verbunden wird",
                AusloeserTyp.AufAkku => "das Netzteil getrennt wird",
                AusloeserTyp.AufNetz => "das Netzteil angeschlossen wird",
                AusloeserTyp.WaechterStart => "der Hintergrunddienst startet",
                AusloeserTyp.Aufruf => Text.Trim().Length > 0 ? $"die Aufgabenplanung „{Text.Trim()}“ aufruft" : "die Aufgabenplanung AutoMute aufruft",
                _ => Typ.ToString()
            };
        }
    }

    public sealed class Bedingung : Beobachtbar
    {
        BedingungTyp _typ; Richtung _richtung; string _geraet = ""; string _von = "22:00"; string _bis = "07:00"; string _programm = "";
        public BedingungTyp Typ
        {
            get => _typ;
            set { if (Setze(ref _typ, value)) { Melde(nameof(ZeigeRichtung)); Melde(nameof(ZeigeGeraet)); Melde(nameof(ZeigeZeit)); Melde(nameof(ZeigeProgramm)); } }
        }
        public Richtung Richtung { get => _richtung; set => Setze(ref _richtung, value); }
        public string Geraet { get => _geraet; set => Setze(ref _geraet, value ?? ""); }
        public string Von { get => _von; set => Setze(ref _von, value ?? ""); }
        public string Bis { get => _bis; set => Setze(ref _bis, value ?? ""); }
        public string Programm { get => _programm; set => Setze(ref _programm, value ?? ""); }

        [JsonIgnore] public bool ZeigeRichtung => Typ is BedingungTyp.StandardIst or BedingungTyp.StandardIstNicht or BedingungTyp.VorherigesStandardWar or BedingungTyp.GeraetVerbunden or BedingungTyp.GeraetNichtVerbunden;
        [JsonIgnore] public bool ZeigeGeraet => Typ is BedingungTyp.StandardIst or BedingungTyp.StandardIstNicht or BedingungTyp.VorherigesStandardWar or BedingungTyp.EreignisGeraetIst or BedingungTyp.GeraetVerbunden or BedingungTyp.GeraetNichtVerbunden;
        [JsonIgnore] public bool ZeigeZeit => Typ == BedingungTyp.Uhrzeit;
        [JsonIgnore] public bool ZeigeProgramm => Typ is BedingungTyp.ProgrammLaeuft or BedingungTyp.ProgrammLaeuftNicht;

        public string Beschreibung()
        {
            // als Nebensatz nach „sofern …“
            string g = Texte.Namen(Geraet), prog = Texte.Namen(Programm);
            string std = Richtung switch { Richtung.Wiedergabe => "das Standard-Wiedergabegerät", Richtung.Aufnahme => "das Standard-Mikrofon", _ => "ein Standardgerät" };
            switch (Typ)
            {
                case BedingungTyp.StandardIst: return $"{std} {g} heißt";
                case BedingungTyp.StandardIstNicht: return $"{std} nicht {g} heißt";
                case BedingungTyp.VorherigesStandardWar: return $"vorher {g} Standard war";
                case BedingungTyp.EreignisGeraetIst: return $"das betroffene Gerät {g} heißt";
                case BedingungTyp.GeraetVerbunden: return $"{g} verbunden ist";
                case BedingungTyp.GeraetNichtVerbunden: return $"{g} nicht verbunden ist";
                case BedingungTyp.Uhrzeit: return $"es zwischen {Von} und {Bis} Uhr ist";
                case BedingungTyp.AmAkku: return "der Rechner am Akku läuft";
                case BedingungTyp.AmNetz: return "der Rechner am Netzteil hängt";
                case BedingungTyp.ProgrammLaeuft: return $"{prog} läuft";
                case BedingungTyp.ProgrammLaeuftNicht: return $"{prog} nicht läuft";
                case BedingungTyp.SitzungGesperrt: return "der Rechner gesperrt ist";
                case BedingungTyp.SitzungEntsperrt: return "der Rechner entsperrt ist";
                default: return Typ.ToString();
            }
        }
    }

    public sealed class Aktion : Beobachtbar
    {
        AktionTyp _typ; Ziel _ziel; string _geraet = ""; double _wert;
        public AktionTyp Typ
        {
            get => _typ;
            set { if (Setze(ref _typ, value)) { Melde(nameof(ZeigeZiel)); Melde(nameof(ZeigeWert)); Melde(nameof(ZeigeGeraet)); Melde(nameof(WertEinheit)); } }
        }
        public Ziel Ziel { get => _ziel; set { if (Setze(ref _ziel, value)) Melde(nameof(ZeigeGeraet)); } }
        public string Geraet { get => _geraet; set => Setze(ref _geraet, value ?? ""); }
        /// <summary>Lautstärke in Prozent bzw. Wartezeit in Millisekunden.</summary>
        public double Wert { get => _wert; set => Setze(ref _wert, value); }

        [JsonIgnore] public bool ZeigeZiel => Typ != AktionTyp.Warten;
        [JsonIgnore] public bool ZeigeGeraet => ZeigeZiel && Ziel == Ziel.GeraetMitName;
        [JsonIgnore] public bool ZeigeWert => Typ is AktionTyp.Lautstaerke or AktionTyp.Warten;
        [JsonIgnore] public string WertEinheit => Typ == AktionTyp.Warten ? "ms" : "%";

        public string Beschreibung()
        {
            string ziel = Ziel switch
            {
                Ziel.Alle => "alle Lautsprecher und Mikrofone",
                Ziel.AlleWiedergabe => "alle Wiedergabegeräte",
                Ziel.AlleAufnahme => "alle Mikrofone",
                Ziel.StandardWiedergabe => "das Standard-Wiedergabegerät",
                Ziel.StandardAufnahme => "das Standard-Mikrofon",
                Ziel.EreignisGeraet => "das betroffene Gerät",
                _ => Texte.Namen(Geraet)
            };
            return Typ switch
            {
                AktionTyp.Stumm => $"{ziel} stummschalten",
                AktionTyp.StummAufheben => $"{ziel} wieder einschalten",
                AktionTyp.Lautstaerke => $"{ziel} auf {Wert:0} % Lautstärke stellen",
                AktionTyp.Warten => $"{Wert:0} ms warten",
                _ => Typ.ToString()
            };
        }
    }

    public sealed class Regel : Beobachtbar
    {
        string _name = "Neue Regel"; bool _aktiv = true; double _verzoegerung;
        public string Name { get => _name; set => Setze(ref _name, value ?? ""); }
        public bool Aktiv { get => _aktiv; set => Setze(ref _aktiv, value); }
        /// <summary>Wartezeit vor dem Ausführen; danach werden die Bedingungen erneut geprüft.</summary>
        public double VerzoegerungMs { get => _verzoegerung; set => Setze(ref _verzoegerung, value); }
        public ObservableCollection<Ausloeser> Ausloeser { get; set; } = new();
        public ObservableCollection<Bedingung> Bedingungen { get; set; } = new();
        public ObservableCollection<Aktion> Aktionen { get; set; } = new();

        [JsonIgnore]
        public string Zusammenfassung
        {
            get
            {
                if (Ausloeser.Count == 0) return "Ohne Auslöser – greift nie.";
                string wenn = string.Join(" oder ", Ausloeser.Select(a => a.Beschreibung()));
                string sofern = Bedingungen.Count == 0 ? "" : ", sofern " + string.Join(" und ", Bedingungen.Select(b => b.Beschreibung()));
                string verz = VerzoegerungMs > 0 ? $"nach {VerzoegerungMs:0} ms " : "";
                string dann = Aktionen.Count == 0 ? "nichts tun" : string.Join(", dann ", Aktionen.Select(a => a.Beschreibung()));
                return $"Wenn {wenn}{sofern}: {verz}{dann}.";
            }
        }

        public void ZusammenfassungAktualisieren() => Melde(nameof(Zusammenfassung));

        public Regel Kopie() => JsonSerializer.Deserialize<Regel>(JsonSerializer.Serialize(this, Konfiguration.JsonOptionen), Konfiguration.JsonOptionen);
    }

    public sealed class Konfiguration
    {
        public int Version { get; set; } = 1;
        public List<Regel> Regeln { get; set; } = new();

        /// <summary>
        /// Ausgabegeräte (Name, Windows-Nummer egal), die ihren letzten vom Benutzer gewählten Zustand behalten
        /// (ohne eigene Wahl: Ton an). Regeln, die „alle“ bzw. das Standardgerät stummschalten,
        /// lassen sie aus – außer beim Sperren, im Standby und beim Aufruf durch die Aufgabenplanung.
        /// </summary>
        public List<string> Freigaben { get; set; } = new();
        /// <summary>Auch nach dem Entsperren und beim Start des Dienstes (Anmeldung) wieder Ton für verbundene freigegebene Geräte.</summary>
        public bool FreigabeNachEntsperren { get; set; } = true;

        public bool IstFreigegeben(string name) =>
            !string.IsNullOrWhiteSpace(name) && Freigaben.Any(f => Geraetename.Gleich(f, name));

        public static readonly JsonSerializerOptions JsonOptionen = new()
        {
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            Converters = { new JsonStringEnumConverter() },
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
        };

        public static Konfiguration Standard()
        {
            var k = new Konfiguration();
            var r1 = new Regel { Name = "Sperren und Standby" };
            r1.Ausloeser.Add(new Ausloeser { Typ = AusloeserTyp.Gesperrt });
            r1.Ausloeser.Add(new Ausloeser { Typ = AusloeserTyp.Standby });
            r1.Ausloeser.Add(new Ausloeser { Typ = AusloeserTyp.Aufruf });
            r1.Aktionen.Add(new Aktion { Typ = AktionTyp.Stumm, Ziel = Ziel.Alle });
            k.Regeln.Add(r1);

            var r2 = new Regel { Name = "Audiogerät wechselt" };
            r2.Ausloeser.Add(new Ausloeser { Typ = AusloeserTyp.StandardGeaendert, Richtung = Richtung.Beide });
            r2.Aktionen.Add(new Aktion { Typ = AktionTyp.Stumm, Ziel = Ziel.Alle });
            k.Regeln.Add(r2);
            return k;
        }

        public static Konfiguration Laden(string pfad, bool anlegenFallsFehlt = true)
        {
            if (!File.Exists(pfad))
            {
                var std = Standard();
                if (anlegenFallsFehlt) std.Speichern(pfad);
                return std;
            }
            var json = File.ReadAllText(pfad);
            return JsonSerializer.Deserialize<Konfiguration>(json, JsonOptionen) ?? throw new InvalidDataException("regeln.json ist leer");
        }

        public void Speichern(string pfad)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(pfad));
            string tmp = pfad + ".neu";
            File.WriteAllText(tmp, JsonSerializer.Serialize(this, JsonOptionen));
            File.Move(tmp, pfad, true);
        }
    }

    /// <summary>
    /// Windows nummeriert ein Gerät beim Neukoppeln oder Treiberwechsel um: „Kopfhörer (X)“, „Kopfhörer (2- X)“,
    /// „Kopfhörer (3- X)“ sind derselbe Kopfhörer. Verglichen wird deshalb ohne diese Nummer.
    /// </summary>
    public static class Geraetename
    {
        static readonly System.Text.RegularExpressions.Regex Nummer = new(@"\(\d+- ?");
        public static string OhneNummer(string name) => Nummer.Replace((name ?? "").Trim(), "(", 1);
        public static bool Gleich(string a, string b) =>
            !string.IsNullOrWhiteSpace(a) && string.Equals(OhneNummer(a), OhneNummer(b), StringComparison.OrdinalIgnoreCase);
    }

    public static class Pfade
    {
        /// <summary>Datenordner; zum Testen per Umgebungsvariable AUTOMUTE_DATEN umlenkbar.</summary>
        public static string Ordner
        {
            get
            {
                var env = Environment.GetEnvironmentVariable("AUTOMUTE_DATEN");
                return !string.IsNullOrWhiteSpace(env) ? env
                    : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AutoMute");
            }
        }
        public static string Regeln => Path.Combine(Ordner, "regeln.json");
        public static string Protokoll => Path.Combine(Ordner, "automute.log");
    }

    /// <summary>
    /// Merkt sich, welche Geräte AutoMute selbst stummgeschaltet hat (und die vorher Ton hatten). Nur diese
    /// Stummschaltung hebt die Kopfhörer-Freigabe wieder auf – eine vom Benutzer gesetzte bleibt.
    /// </summary>
    public interface IStummMerker
    {
        bool Enthaelt(string id);
        /// <summary>true = von AutoMute stummgeschaltet; false = Eintrag entfernen. Liefert, ob sich etwas geändert hat.</summary>
        bool Setze(string id, bool vonAutoMute);
    }

    public sealed class SpeicherMerker : IStummMerker
    {
        readonly HashSet<string> _ids = new(StringComparer.OrdinalIgnoreCase);
        public bool Enthaelt(string id) { lock (_ids) return id != null && _ids.Contains(id); }
        public bool Setze(string id, bool v) { if (id == null) return false; lock (_ids) return v ? _ids.Add(id) : _ids.Remove(id); }
    }

    /// <summary>Datei automute-stumm.txt im Datenordner, geteilt von Dienst, Aufgaben-Aufruf und Oberfläche.</summary>
    public sealed class DateiMerker : IStummMerker
    {
        static string Datei => Path.Combine(Pfade.Ordner, "automute-stumm.txt");
        public static bool Vorhanden => File.Exists(Datei);

        static T Gesperrt<T>(Func<T> f)
        {
            using var m = new System.Threading.Mutex(false, @"Local\AutoMuteMerker");
            bool hab = false;
            try { try { hab = m.WaitOne(2000); } catch (System.Threading.AbandonedMutexException) { hab = true; } return f(); }
            finally { if (hab) m.ReleaseMutex(); }
        }

        static HashSet<string> Lesen()
        {
            try { return new HashSet<string>(File.ReadAllLines(Datei).Where(z => z.Trim().Length > 0).Select(z => z.Trim()), StringComparer.OrdinalIgnoreCase); }
            catch { return new HashSet<string>(StringComparer.OrdinalIgnoreCase); }
        }

        public bool Enthaelt(string id) => id != null && Gesperrt(() => Lesen().Contains(id));

        public bool Setze(string id, bool v)
        {
            if (id == null) return false;
            return Gesperrt(() =>
            {
                var s = Lesen();
                if (!(v ? s.Add(id) : s.Remove(id))) return false;
                try { Directory.CreateDirectory(Pfade.Ordner); File.WriteAllLines(Datei, s.OrderBy(x => x)); } catch { return false; }
                return true;
            });
        }
    }

    /// <summary>Letzter vom Benutzer gewählter Zustand je Kopfhörer (Name ohne Windows-Nummer); null = noch nie umgeschaltet.</summary>
    public interface IStatusSpeicher
    {
        bool? Stumm(string name);
        void Setze(string name, bool stumm);
    }

    public sealed class SpeicherStatus : IStatusSpeicher
    {
        readonly Dictionary<string, bool> _s = new(StringComparer.OrdinalIgnoreCase);
        public bool? Stumm(string name) { lock (_s) return _s.TryGetValue(Geraetename.OhneNummer(name), out var v) ? v : null; }
        public void Setze(string name, bool stumm) { lock (_s) _s[Geraetename.OhneNummer(name)] = stumm; }
    }

    /// <summary>Datei kopfhoerer-status.json im Datenordner: Gerätename → true (stumm) / false (Ton an).</summary>
    public sealed class DateiStatus : IStatusSpeicher
    {
        static readonly object Sperre = new();
        static string Datei => Path.Combine(Pfade.Ordner, "kopfhoerer-status.json");

        static Dictionary<string, bool> Lesen()
        {
            try
            {
                if (File.Exists(Datei))
                    return new(JsonSerializer.Deserialize<Dictionary<string, bool>>(File.ReadAllText(Datei)), StringComparer.OrdinalIgnoreCase);
            }
            catch (Exception ex) { Protokoll.Schreibe("kopfhoerer-status.json nicht lesbar: " + ex.Message); }
            return new(StringComparer.OrdinalIgnoreCase);
        }

        public bool? Stumm(string name) { lock (Sperre) return Lesen().TryGetValue(Geraetename.OhneNummer(name), out var v) ? v : null; }

        public void Setze(string name, bool stumm)
        {
            string schluessel = Geraetename.OhneNummer(name);
            if (schluessel.Length == 0) return;
            lock (Sperre)
            {
                var s = Lesen();
                if (s.TryGetValue(schluessel, out var alt) && alt == stumm) return;
                s[schluessel] = stumm;
                try
                {
                    Directory.CreateDirectory(Pfade.Ordner);
                    File.WriteAllText(Datei + ".neu", JsonSerializer.Serialize(s, Konfiguration.JsonOptionen));
                    File.Move(Datei + ".neu", Datei, true);
                }
                catch (Exception ex) { Protokoll.Schreibe("Kopfhörer-Status nicht gespeichert: " + ex.Message); }
            }
        }
    }

    public static class Protokoll
    {
        static readonly object Sperre = new();
        public static void Schreibe(string text)
        {
            try
            {
                lock (Sperre)
                {
                    Directory.CreateDirectory(Pfade.Ordner);
                    var f = Pfade.Protokoll;
                    // ab 200 KB wird die Datei zu automute.log.alt (genau eine ältere Generation)
                    if (File.Exists(f) && new FileInfo(f).Length > 200_000) File.Move(f, f + ".alt", true);
                    File.AppendAllText(f, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + text + Environment.NewLine);
                }
            }
            catch { }
        }
    }
}
