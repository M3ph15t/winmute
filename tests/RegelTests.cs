using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using AutoMute.Kern;

sealed class FalschesAudio : IAudioZugriff
{
    public List<AudioGeraet> Liste = new()
    {
        new AudioGeraet { Id = "lsp", Name = "Lautsprecher (Realtek(R) Audio)", Fluss = Fluss.Wiedergabe, Status = 1, IstStandard = true },
        new AudioGeraet { Id = "tech", Name = "Kopfhörer (Technics EAH-AZ100)", Fluss = Fluss.Wiedergabe, Status = 8 },
        new AudioGeraet { Id = "mic", Name = "Microphone Array (AMD Audio Device)", Fluss = Fluss.Aufnahme, Status = 1, IstStandard = true },
        new AudioGeraet { Id = "cam", Name = "Mikrofonarray (Creative Live! Cam)", Fluss = Fluss.Aufnahme, Status = 1 },
    };
    public Dictionary<string, bool> Stumm = new();
    public Dictionary<string, float> Laut = new();
    public string StdW = "lsp", StdA = "mic";

    public List<AudioGeraet> Geraete(bool nurAktive) => Liste.Where(g => !nurAktive || g.Aktiv).ToList();
    public string StandardId(Fluss f) => f == Fluss.Wiedergabe ? StdW : StdA;
    public string Name(string id) => Liste.FirstOrDefault(g => g.Id == id)?.Name;
    public Fluss? FlussVon(string id) => Liste.FirstOrDefault(g => g.Id == id)?.Fluss;
    public bool SetzeStumm(string id, bool s) { if (Liste.All(g => g.Id != id)) return false; Stumm[id] = s; return true; }
    public bool SetzeLautstaerke(string id, float w) { Laut[id] = w; return true; }
    public bool? IstStumm(string id) => Liste.Any(g => g.Id == id && g.Aktiv) ? (Stumm.TryGetValue(id, out var s) && s) : null;
}

sealed class FalscherZustand : ISystemZustand
{
    public bool Gesperrt { get; set; }
    public bool? AmAkku { get; set; } = false;
    public HashSet<string> Programme = new(StringComparer.OrdinalIgnoreCase);
    public bool ProgrammLaeuft(string n) => n.Split('|').Any(p => Programme.Contains(p.Trim()));
    public DateTime Jetzt { get; set; } = new DateTime(2026, 12, 20, 12, 0, 0);
}

static class Program
{
    static int ok, fehler;
    static void Pruefe(bool bed, string was)
    {
        if (bed) { ok++; Console.WriteLine("  ok    " + was); }
        else { fehler++; Console.WriteLine("  FEHLER " + was); }
    }

    static (Regelwerk, FalschesAudio, FalscherZustand, List<string>) Neu(Konfiguration k)
    {
        var a = new FalschesAudio(); var z = new FalscherZustand(); var log = new List<string>();
        var w = new Regelwerk(a, z) { Konfiguration = k, Log = s => { lock (log) log.Add(s); }, Merker = new SpeicherMerker() };
        return (w, a, z, log);
    }

    static Konfiguration Mit(Regel r) { var k = new Konfiguration(); k.Regeln.Add(r); return k; }

    static int Main()
    {
        Environment.SetEnvironmentVariable("AUTOMUTE_DATEN", Path.Combine(Path.GetTempPath(), "automute-test-" + Guid.NewGuid().ToString("N")));

        Console.WriteLine("Standardregeln");
        {
            var (w, a, z, log) = Neu(Konfiguration.Standard());
            w.Verarbeite(new Ereignis { Typ = AusloeserTyp.Gesperrt });
            Pruefe(a.Stumm.Count == 3 && a.Stumm.Values.All(v => v), "Sperren schaltet alle 3 aktiven Geräte stumm");
            Pruefe(log.Single().StartsWith("Sperren und Standby: Gesperrt -> 3 Gerät(e) stummgeschaltet"), "Protokollzeile: " + log.Single());

            a.Stumm.Clear(); log.Clear();
            w.Verarbeite(new Ereignis { Typ = AusloeserTyp.Entsperrt });
            Pruefe(a.Stumm.Count == 0 && log.Count == 0, "Entsperren tut nichts");

            w.Verarbeite(new Ereignis { Typ = AusloeserTyp.StandardGeaendert, Fluss = Fluss.Wiedergabe, GeraetId = "lsp", GeraetName = "Lautsprecher", VorherId = "tech", VorherName = "Technics" });
            Pruefe(a.Stumm.Count == 3, "Standardgerät wechselt (Bluetooth getrennt) -> alles stumm");

            a.Stumm.Clear();
            w.Verarbeite(new Ereignis { Typ = AusloeserTyp.StandardGeaendert, Fluss = Fluss.Aufnahme, GeraetId = "mic" });
            Pruefe(a.Stumm.Count == 3, "Wechsel des Mikrofons löst ebenfalls aus (Richtung Beide)");

            a.Stumm.Clear(); log.Clear();
            w.Verarbeite(new Ereignis { Typ = AusloeserTyp.StandardGeaendert, Fluss = Fluss.Wiedergabe, GeraetId = "lsp" });
            Pruefe(a.Stumm.Count == 0, "Gleicher Auslöser innerhalb der Sperrzeit wird nur einmal ausgeführt");

            a.Stumm.Clear();
            w.Verarbeite(new Ereignis { Typ = AusloeserTyp.Aufruf, Text = "Aufgabe" });
            Pruefe(a.Stumm.Count == 3, "Aufruf „Aufgabe“ aus der Aufgabenplanung -> alles stumm");
        }

        Console.WriteLine("Bedingungen");
        {
            var r = new Regel { Name = "Nur wenn BT weg" };
            r.Ausloeser.Add(new Ausloeser { Typ = AusloeserTyp.StandardGeaendert, Richtung = Richtung.Wiedergabe });
            r.Bedingungen.Add(new Bedingung { Typ = BedingungTyp.VorherigesStandardWar, Richtung = Richtung.Wiedergabe, Geraet = "Technics|HDB" });
            r.Bedingungen.Add(new Bedingung { Typ = BedingungTyp.StandardIst, Richtung = Richtung.Wiedergabe, Geraet = "Lautsprecher" });
            r.Aktionen.Add(new Aktion { Typ = AktionTyp.Stumm, Ziel = Ziel.StandardWiedergabe });
            var (w, a, z, log) = Neu(Mit(r));
            w.Sperrzeit = TimeSpan.Zero;

            w.Verarbeite(new Ereignis { Typ = AusloeserTyp.StandardGeaendert, Fluss = Fluss.Wiedergabe, GeraetId = "lsp", GeraetName = a.Name("lsp"), VorherName = "Kopfhörer (Technics EAH-AZ100)" });
            Pruefe(a.Stumm.Keys.SequenceEqual(new[] { "lsp" }), "Technics -> Lautsprecher: nur Lautsprecher stumm");

            a.Stumm.Clear(); log.Clear();
            a.StdW = "tech";
            w.Verarbeite(new Ereignis { Typ = AusloeserTyp.StandardGeaendert, Fluss = Fluss.Wiedergabe, GeraetId = "tech", GeraetName = a.Name("tech"), VorherName = a.Name("lsp") });
            Pruefe(a.Stumm.Count == 0, "Lautsprecher -> Technics: nichts");
            Pruefe(log.Single().Contains("übersprungen"), "übersprungen wird protokolliert: " + log.Single());

            a.Stumm.Clear();
            w.Verarbeite(new Ereignis { Typ = AusloeserTyp.StandardGeaendert, Fluss = Fluss.Aufnahme, GeraetId = "mic" });
            Pruefe(a.Stumm.Count == 0, "Richtung Wiedergabe reagiert nicht auf Mikrofonwechsel");
        }
        {
            var b = new Bedingung { Typ = BedingungTyp.Uhrzeit, Von = "22:00", Bis = "07:00" };
            var r = new Regel { Name = "Nachts" };
            r.Ausloeser.Add(new Ausloeser { Typ = AusloeserTyp.Aufgewacht });
            r.Bedingungen.Add(b);
            r.Aktionen.Add(new Aktion { Typ = AktionTyp.Lautstaerke, Ziel = Ziel.AlleWiedergabe, Wert = 20 });
            var (w, a, z, _) = Neu(Mit(r));
            w.Sperrzeit = TimeSpan.Zero;
            z.Jetzt = new DateTime(2026, 12, 20, 23, 30, 0);
            w.Verarbeite(new Ereignis { Typ = AusloeserTyp.Aufgewacht });
            Pruefe(a.Laut.Count == 1 && Math.Abs(a.Laut["lsp"] - 0.2f) < 0.001, "23:30 liegt in 22–07 Uhr -> Lautstärke 20 % für Wiedergabe");
            a.Laut.Clear(); z.Jetzt = new DateTime(2026, 12, 20, 12, 0, 0);
            w.Verarbeite(new Ereignis { Typ = AusloeserTyp.Aufgewacht });
            Pruefe(a.Laut.Count == 0, "12:00 liegt nicht in 22–07 Uhr");
            z.Jetzt = new DateTime(2026, 12, 20, 6, 59, 0);
            w.Verarbeite(new Ereignis { Typ = AusloeserTyp.Aufgewacht });
            Pruefe(a.Laut.Count == 1, "06:59 liegt in 22–07 Uhr");
        }
        {
            var r = new Regel { Name = "Mikro aus außer Teams" };
            r.Ausloeser.Add(new Ausloeser { Typ = AusloeserTyp.GeraetGetrennt, Richtung = Richtung.Beide, Geraet = "HDB|Technics" });
            r.Bedingungen.Add(new Bedingung { Typ = BedingungTyp.ProgrammLaeuftNicht, Programm = "ms-teams|Zoom" });
            r.Bedingungen.Add(new Bedingung { Typ = BedingungTyp.AmNetz });
            r.Aktionen.Add(new Aktion { Typ = AktionTyp.Stumm, Ziel = Ziel.GeraetMitName, Geraet = "Creative|AMD Audio" });
            var (w, a, z, _) = Neu(Mit(r));
            w.Sperrzeit = TimeSpan.Zero;
            w.Verarbeite(new Ereignis { Typ = AusloeserTyp.GeraetGetrennt, Fluss = Fluss.Wiedergabe, GeraetId = "hdb", GeraetName = "Kopfhörer (HDB 630)" });
            Pruefe(a.Stumm.Keys.OrderBy(x => x).SequenceEqual(new[] { "cam", "mic" }), "HDB getrennt -> beide Mikrofone per Namensfilter stumm");
            a.Stumm.Clear();
            w.Verarbeite(new Ereignis { Typ = AusloeserTyp.GeraetGetrennt, Fluss = Fluss.Wiedergabe, GeraetId = "x", GeraetName = "Lautsprecher (2- Game-Audeze Maxwell)" });
            Pruefe(a.Stumm.Count == 0, "Anderes Gerät getrennt -> Filter greift nicht");
            z.Programme.Add("ms-teams");
            w.Verarbeite(new Ereignis { Typ = AusloeserTyp.GeraetGetrennt, Fluss = Fluss.Wiedergabe, GeraetId = "hdb", GeraetName = "Kopfhörer (HDB 630)" });
            Pruefe(a.Stumm.Count == 0, "Teams läuft -> nichts");
            z.Programme.Clear(); z.AmAkku = true;
            w.Verarbeite(new Ereignis { Typ = AusloeserTyp.GeraetGetrennt, Fluss = Fluss.Wiedergabe, GeraetId = "hdb", GeraetName = "Kopfhörer (HDB 630)" });
            Pruefe(a.Stumm.Count == 0, "Am Akku -> Bedingung „am Netzteil“ nicht erfüllt");
        }
        {
            var r = new Regel { Name = "Ereignisgerät" };
            r.Ausloeser.Add(new Ausloeser { Typ = AusloeserTyp.GeraetVerbunden });
            r.Aktionen.Add(new Aktion { Typ = AktionTyp.StummAufheben, Ziel = Ziel.EreignisGeraet });
            r.Aktionen.Add(new Aktion { Typ = AktionTyp.Warten, Wert = 10 });
            r.Aktionen.Add(new Aktion { Typ = AktionTyp.Lautstaerke, Ziel = Ziel.EreignisGeraet, Wert = 35 });
            var (w, a, z, log) = Neu(Mit(r));
            w.Verarbeite(new Ereignis { Typ = AusloeserTyp.GeraetVerbunden, Fluss = Fluss.Aufnahme, GeraetId = "cam", GeraetName = a.Name("cam") });
            Pruefe(a.Stumm.TryGetValue("cam", out var s) && !s && Math.Abs(a.Laut["cam"] - 0.35f) < 0.001, "Verbunden -> Stumm aufheben + Lautstärke 35 % nur am betroffenen Gerät");
            Pruefe(log.Single().Contains("aufgehoben") && log.Single().Contains("10 ms gewartet"), "Bericht: " + log.Single());
        }

        Console.WriteLine("Verzögerung");
        {
            var r = new Regel { Name = "Verzögert", VerzoegerungMs = 200 };
            r.Ausloeser.Add(new Ausloeser { Typ = AusloeserTyp.StandardGeaendert });
            r.Bedingungen.Add(new Bedingung { Typ = BedingungTyp.StandardIst, Richtung = Richtung.Wiedergabe, Geraet = "Lautsprecher" });
            r.Aktionen.Add(new Aktion { Typ = AktionTyp.Stumm, Ziel = Ziel.Alle });
            var (w, a, z, log) = Neu(Mit(r));
            w.Sperrzeit = TimeSpan.Zero;
            var t = w.Verarbeite(new Ereignis { Typ = AusloeserTyp.StandardGeaendert, Fluss = Fluss.Wiedergabe, GeraetId = "lsp" });
            Pruefe(a.Stumm.Count == 0 && t.Count == 1, "Vor Ablauf der Verzögerung noch nichts");
            Task.WaitAll(t.ToArray());
            Pruefe(a.Stumm.Count == 3, "Nach 200 ms ausgeführt");

            a.Stumm.Clear(); log.Clear();
            t = w.Verarbeite(new Ereignis { Typ = AusloeserTyp.StandardGeaendert, Fluss = Fluss.Wiedergabe, GeraetId = "lsp" });
            a.StdW = "tech"; // Windows schaltet in der Zwischenzeit auf die Kopfhörer zurück
            Task.WaitAll(t.ToArray());
            Pruefe(a.Stumm.Count == 0 && log.Single().Contains("nach Verzögerung übersprungen"), "Bedingung wird nach der Verzögerung erneut geprüft");
        }

        Console.WriteLine("Freigegebene Kopfhörer");
        {
            var k = Konfiguration.Standard();
            k.Freigaben.Add("Kopfhörer (Technics EAH-AZ100)");
            var (w, a, z, log) = Neu(k);
            w.Sperrzeit = TimeSpan.Zero; // hier laufen viele gleiche Ereignisse direkt hintereinander
            var m = w.Merker;
            var tech = a.Liste.Single(g => g.Id == "tech");
            a.Liste.Add(new AudioGeraet { Id = "hf", Name = "Kopfhörer (Technics EAH-AZ100 Hands-Free)", Fluss = Fluss.Wiedergabe, Status = 8 });
            var hf = a.Liste.Single(g => g.Id == "hf");
            void Verbinde() { tech.Status = 1; w.Verarbeite(new Ereignis { Typ = AusloeserTyp.GeraetVerbunden, Fluss = Fluss.Wiedergabe, GeraetId = "tech", GeraetName = tech.Name }); }
            void Trenne() { tech.Status = 4; w.Verarbeite(new Ereignis { Typ = AusloeserTyp.GeraetGetrennt, Fluss = Fluss.Wiedergabe, GeraetId = "tech", GeraetName = tech.Name }); }
            void WirdStandard() { a.StdW = "tech"; w.Verarbeite(new Ereignis { Typ = AusloeserTyp.StandardGeaendert, Fluss = Fluss.Wiedergabe, GeraetId = "tech", GeraetName = tech.Name, VorherId = "lsp", VorherName = "Lautsprecher" }); }

            // Verbinden mit Ton: bleibt an, auch wenn Windows danach das Standardgerät wechselt
            Verbinde(); WirdStandard();
            Pruefe(a.Stumm.GetValueOrDefault("tech") == false && a.Stumm["lsp"] && a.Stumm["mic"] && a.Stumm["cam"],
                   "Verbinden + Standardwechsel: Kopfhörer behalten Ton, alles andere stumm");
            Pruefe(log.Any(l => l.Contains("bleibt an: Kopfhörer (Technics EAH-AZ100)")), "Protokoll nennt die Ausnahme");
            hf.Status = 1;
            w.Verarbeite(new Ereignis { Typ = AusloeserTyp.StandardGeaendert, Fluss = Fluss.Aufnahme, GeraetId = "cam", GeraetName = "Cam", VorherId = "mic", VorherName = "Mic" });
            Pruefe(a.Stumm["hf"] && a.Stumm.GetValueOrDefault("tech") == false, "Hands-Free-Teil (nicht ausgewählt) wird stummgeschaltet, Kopfhörer nicht");

            // Trennen ändert nichts am Gerät; Rückfall auf Lautsprecher -> Lautsprecher stumm
            a.Stumm["lsp"] = false;
            Trenne(); a.StdW = "lsp";
            w.Verarbeite(new Ereignis { Typ = AusloeserTyp.StandardGeaendert, Fluss = Fluss.Wiedergabe, GeraetId = "lsp", GeraetName = "Lautsprecher (Realtek(R) Audio)", VorherId = "tech", VorherName = tech.Name });
            Pruefe(a.Stumm.GetValueOrDefault("tech") == false && a.Stumm["lsp"], "Trennen: Kopfhörer unverändert, eingebaute Lautsprecher stumm");

            // Von Hand stummgeschaltet -> bleibt beim Neuverbinden stumm
            a.Stumm["tech"] = true; // Benutzer hat es selbst stummgeschaltet (Merker kennt es nicht)
            log.Clear(); Verbinde(); WirdStandard();
            Pruefe(a.Stumm["tech"] && log.Any(l => l.Contains("von Hand stummgeschaltet, bleibt stumm")), "Von Hand stumm: bleibt beim Verbinden stumm");
            a.Stumm["tech"] = false; Trenne();

            // Sperren schaltet auch die Kopfhörer stumm (AutoMute merkt sich das) -> Entsperren bzw. Neuverbinden: wieder Ton
            Verbinde();
            w.Verarbeite(new Ereignis { Typ = AusloeserTyp.Gesperrt });
            Pruefe(a.Stumm["tech"] && m.Enthaelt("tech"), "Sperren schaltet auch freigegebene Kopfhörer stumm und merkt es sich");
            z.Gesperrt = true;
            w.Verarbeite(new Ereignis { Typ = AusloeserTyp.Aufgewacht });
            Pruefe(a.Stumm["tech"], "Aufwachen bei gesperrtem Rechner: bleibt stumm");
            z.Gesperrt = false;
            w.Verarbeite(new Ereignis { Typ = AusloeserTyp.Entsperrt });
            Pruefe(a.Stumm["tech"] == false && a.Stumm["lsp"] && !m.Enthaelt("tech"), "Entsperren: Kopfhörer wieder an, Lautsprecher bleiben stumm");

            w.Verarbeite(new Ereignis { Typ = AusloeserTyp.Gesperrt });
            Trenne(); log.Clear(); Verbinde();
            Pruefe(a.Stumm["tech"] == false && log.Any(l => l.Contains("AutoMute hatte es stummgeschaltet")), "Beim Sperren getrennt, später verbunden: wieder Ton");

            // Schon vorher stumm -> Sperren übernimmt es nicht in den Merker -> Entsperren lässt es stumm
            a.Stumm["tech"] = true;
            w.Verarbeite(new Ereignis { Typ = AusloeserTyp.Gesperrt }); w.Verarbeite(new Ereignis { Typ = AusloeserTyp.Entsperrt });
            Pruefe(a.Stumm["tech"] && !m.Enthaelt("tech"), "War schon von Hand stumm: Entsperren lässt es stumm");
            a.Stumm["tech"] = false;

            k.FreigabeNachEntsperren = false;
            w.Verarbeite(new Ereignis { Typ = AusloeserTyp.Gesperrt }); w.Verarbeite(new Ereignis { Typ = AusloeserTyp.Entsperrt });
            Pruefe(a.Stumm["tech"], "Ohne „nach dem Entsperren“ bleibt es stumm");
            k.FreigabeNachEntsperren = true;

            // Verbinden während gesperrt
            Trenne(); z.Gesperrt = true; log.Clear(); Verbinde();
            Pruefe(a.Stumm["tech"] && log.Last().Contains("gesperrt"), "Verbinden bei gesperrtem Rechner: bleibt stumm");
            z.Gesperrt = false;

            // Nicht freigegebenes Gerät verbinden: keine Freigabe
            a.Stumm.Clear(); log.Clear();
            w.Verarbeite(new Ereignis { Typ = AusloeserTyp.GeraetVerbunden, Fluss = Fluss.Wiedergabe, GeraetId = "lsp", GeraetName = "Lautsprecher (Realtek(R) Audio)" });
            Pruefe(a.Stumm.Count == 0 && log.Count == 0, "Nicht freigegebenes Gerät: keine Freigabe");

            // Ausdrücklich per Name stummschalten wirkt auch auf freigegebene Geräte
            var r = new Regel { Name = "Teams" };
            r.Ausloeser.Add(new Ausloeser { Typ = AusloeserTyp.AufAkku });
            r.Aktionen.Add(new Aktion { Typ = AktionTyp.Stumm, Ziel = Ziel.GeraetMitName, Geraet = "Technics" });
            var k2 = Mit(r); k2.Freigaben.Add(tech.Name); w.Konfiguration = k2;
            w.Verarbeite(new Ereignis { Typ = AusloeserTyp.AufAkku });
            Pruefe(a.Stumm["tech"] && a.Stumm["hf"], "Regel mit ausdrücklichem Gerätenamen gilt auch für freigegebene");

            var json = System.Text.Json.JsonSerializer.Serialize(k, Konfiguration.JsonOptionen);
            var k3 = System.Text.Json.JsonSerializer.Deserialize<Konfiguration>("{\"Regeln\": []}", Konfiguration.JsonOptionen);
            Pruefe(json.Contains("\"Freigaben\"") && k3.Freigaben.Count == 0 && k3.FreigabeNachEntsperren, "Alte regeln.json ohne Freigaben lädt mit Vorgaben");

            // Nachzügler: Gerät/Treiber schaltet kurz nach dem Verbinden selbst stumm
            w.Konfiguration = k; a.Stumm.Clear(); tech.Status = 4;
            z.Jetzt = new DateTime(2026, 12, 21, 14, 0, 0);
            Verbinde(); log.Clear();
            z.Jetzt = z.Jetzt.AddSeconds(3); a.Stumm["tech"] = true;
            Pruefe(w.FremdGeschaltet("tech", tech.Name, true, "leer") && a.Stumm["tech"] == false && log.Single().StartsWith("Nachkontrolle: Kopfhörer (Technics EAH-AZ100) wurde 3,0 s"),
                   "Fremde Stummschaltung 3 s nach dem Verbinden wird zurückgenommen: " + log.LastOrDefault());
            log.Clear();
            Pruefe(!w.FremdGeschaltet("tech", tech.Name, true, "leer") && a.Stumm["tech"] == false && log.Count == 0,
                   "doppelte, schon überholte Meldung wird ignoriert");
            // Tims Fall 22.12.2026: Gerät/Treiber schaltet direkt nach dem Verbinden ein zweites Mal stumm
            z.Jetzt = z.Jetzt.AddSeconds(1); a.Stumm["tech"] = true; log.Clear();
            Pruefe(w.FremdGeschaltet("tech", tech.Name, true, "leer") && a.Stumm["tech"] == false && log.Single().Contains("2. Mal"),
                   "zweite fremde Stummschaltung im Schutzfenster wird ebenfalls zurückgenommen");
            for (int i = 3; i <= 5; i++) { a.Stumm["tech"] = true; w.FremdGeschaltet("tech", tech.Name, true, "leer"); }
            a.Stumm["tech"] = true; log.Clear();
            Pruefe(!w.FremdGeschaltet("tech", tech.Name, true, "leer") && a.Stumm["tech"] && log.Single().Contains("gilt als deine Einstellung"),
                   "nach 5 Zurücknahmen gibt AutoMute nach (kein Endlos-Wettstreit)");
            a.Stumm["tech"] = false; Trenne(); Verbinde();
            z.Jetzt = z.Jetzt.AddSeconds(20); a.Stumm["tech"] = true;
            Pruefe(!w.FremdGeschaltet("tech", tech.Name, true, "leer") && a.Stumm["tech"], "nach dem Schutzfenster: von Hand stumm bleibt");
            a.Stumm["tech"] = false; Trenne(); z.Jetzt = z.Jetzt.AddSeconds(1); Verbinde();
            z.Jetzt = z.Jetzt.AddSeconds(4); a.Stumm["tech"] = true; log.Clear();
            w.Nachkontrolle("tech", tech.Name);
            Pruefe(a.Stumm["tech"] == false && log.Single().Contains("ohne dass AutoMute es geschaltet hat"), "Rückfall-Prüfung ohne Meldung nimmt es zurück");
            a.Stumm["tech"] = true; Trenne(); log.Clear(); Verbinde();
            Pruefe(a.Stumm["tech"] && log.Single().Contains("von Hand"), "war beim Verbinden schon von Hand stumm: kein Schutzfenster");
            z.Jetzt = z.Jetzt.AddSeconds(2); w.Nachkontrolle("tech", tech.Name);
            Pruefe(a.Stumm["tech"], "… und keine Nachkontrolle");

            var dm = new DateiMerker();
            Pruefe(dm.Setze("x1", true) && dm.Enthaelt("x1") && !dm.Setze("x1", true) && dm.Setze("x1", false) && !dm.Enthaelt("x1"), "Datei-Merker: setzen, lesen, entfernen");
        }

        Console.WriteLine("Speichern und Laden");
        {
            var k = Konfiguration.Standard();
            k.Regeln[1].Bedingungen.Add(new Bedingung { Typ = BedingungTyp.Uhrzeit, Von = "8:00", Bis = "18:00" });
            var pfad = Pfade.Regeln;
            k.Speichern(pfad);
            var json = File.ReadAllText(pfad);
            Pruefe(json.Contains("\"StandardGeaendert\"") && json.Contains("Audiogerät wechselt") && !json.Contains("Zeige"), "JSON mit Klartext-Werten, Umlauten und ohne Anzeigefelder");
            var k2 = Konfiguration.Laden(pfad, false);
            Pruefe(k2.Regeln.Select(r => r.Zusammenfassung).SequenceEqual(k.Regeln.Select(r => r.Zusammenfassung)), "Laden ergibt dieselben Regeln");
            Console.WriteLine("    " + k2.Regeln[1].Zusammenfassung);
            var kopie = k.Regeln[0].Kopie();
            kopie.Ausloeser.Clear();
            Pruefe(k.Regeln[0].Ausloeser.Count == 3, "Kopie ist unabhängig vom Original");
            File.WriteAllText(pfad, "{ kaputt");
            bool wirft = false;
            try { Konfiguration.Laden(pfad, false); } catch (JsonException) { wirft = true; }
            Pruefe(wirft, "Defekte Datei wird als Fehler gemeldet (der Dienst behält dann die alten Regeln)");
            Directory.Delete(Pfade.Ordner, true);
        }

        Console.WriteLine($"\n{ok} ok, {fehler} Fehler");
        return fehler == 0 ? 0 : 1;
    }
}
