using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AutoMute.Kern;
using static AutoMute.Kern.Sprachen;

namespace AutoMute.Gui
{
    /// <summary>
    /// Ansicht mit erfundenen Geräten (AutoMute.exe --beispiel): für Bildschirmfotos und zum Testen der Oberfläche.
    /// Schaltet kein echtes Gerät, startet oder beendet keinen Dienst und nutzt einen eigenen Datenordner.
    /// </summary>
    public static class Beispiel
    {
        public static bool An { get; private set; }
        public static bool DienstLaeuft { get; set; } = true;
        public static readonly BeispielAudio Audio = new();

        /// <summary>Angezeigter statt echter Pfad.</summary>
        public static string Pfad(string datei) => Path.Combine(@"C:\Users\Name\AppData\Local\AutoMute", datei);

        public static void Einrichten()
        {
            An = true;
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("AUTOMUTE_DATEN")))
            {
                string ordner = Path.Combine(Path.GetTempPath(), "AutoMute-Beispiel");
                try { Directory.Delete(ordner, true); } catch { }
                Environment.SetEnvironmentVariable("AUTOMUTE_DATEN", ordner);
            }
            Audio.Fuellen();
            if (File.Exists(Pfade.Regeln)) return;

            var k = Konfiguration.Standard();
            var r = new Regel { Name = T("Kopfhörer weg – nachts leise"), Aktiv = false, VerzoegerungMs = 750 };
            r.Ausloeser.Add(new Ausloeser { Typ = AusloeserTyp.StandardGeaendert, Richtung = Richtung.Wiedergabe });
            r.Ausloeser.Add(new Ausloeser { Typ = AusloeserTyp.GeraetGetrennt, Richtung = Richtung.Wiedergabe, Geraet = T("Kopfhörer") + "|" + T("Headset") });
            r.Bedingungen.Add(new Bedingung { Typ = BedingungTyp.StandardIst, Richtung = Richtung.Wiedergabe, Geraet = T("Lautsprecher") });
            r.Bedingungen.Add(new Bedingung { Typ = BedingungTyp.Uhrzeit });
            r.Bedingungen.Add(new Bedingung { Typ = BedingungTyp.ProgrammLaeuftNicht, Programm = "ms-teams|Zoom" });
            r.Aktionen.Add(new Aktion { Typ = AktionTyp.Stumm, Ziel = Ziel.StandardWiedergabe });
            r.Aktionen.Add(new Aktion { Typ = AktionTyp.Lautstaerke, Ziel = Ziel.StandardWiedergabe, Wert = 15 });
            k.Regeln.Add(r);
            var bt = Audio.Liste.First(g => g.IstKopfhoerer && g.Aktiv);
            var lsp = Audio.Liste.First(g => g.Fluss == Fluss.Wiedergabe && g.Bauform == 1);
            k.Freigaben.Add(bt.Name);
            k.Speichern(Pfade.Regeln);

            // Protokoll: ein paar Ereignisse mit den erfundenen Geräten durchspielen
            var zeit = new DateTime(2026, 12, 20, 18, 4, 11);
            var zeilen = new List<string>();
            var werk = new Regelwerk(Audio, new Zustand()) { Konfiguration = k, Log = z => zeilen.Add(zeit.ToString("yyyy-MM-dd HH:mm:ss") + "  " + z) };
            void Danach(int sekunden, Ereignis e) { zeit = zeit.AddSeconds(sekunden); werk.Verarbeite(e); }
            Danach(0, new Ereignis { Typ = AusloeserTyp.GeraetVerbunden, Fluss = Fluss.Wiedergabe, GeraetId = bt.Id, GeraetName = bt.Name });
            Danach(1, new Ereignis { Typ = AusloeserTyp.StandardGeaendert, Fluss = Fluss.Wiedergabe, GeraetId = bt.Id, GeraetName = bt.Name, VorherId = lsp.Id, VorherName = lsp.Name });
            Danach(1520, new Ereignis { Typ = AusloeserTyp.Gesperrt });
            Danach(340, new Ereignis { Typ = AusloeserTyp.Entsperrt });
            File.WriteAllLines(Pfade.Protokoll, zeilen);
        }

        sealed class Zustand : ISystemZustand
        {
            public bool Gesperrt => false;
            public bool? AmAkku => false;
            public bool ProgrammLaeuft(string name) => false;
            public DateTime Jetzt => DateTime.Now;
        }
    }

    public sealed class BeispielAudio : IAudioZugriff
    {
        public List<AudioGeraet> Liste { get; private set; } = new();

        public void Fuellen() => Liste = new()
        {
            new() { Id = "w1", Name = T("Kopfhörer") + " (Studio BT 200)", Status = 1, IstStandard = true, Bauform = 3, Anschluss = "Bluetooth", Lautstaerke = 34, Stumm = false },
            new() { Id = "w2", Name = T("Lautsprecher") + " (High Definition Audio)", Status = 1, Bauform = 1, Lautstaerke = 48, Stumm = false },
            new() { Id = "w3", Name = T("Headset") + " (Air 7 Chat)", Status = 8, Bauform = 5, Anschluss = "USB" },
            new() { Id = "w4", Name = T("Digitalausgabe") + " (HDMI)", Status = 4, Bauform = 9 },
            new() { Id = "w5", Name = T("Lautsprecher") + " (Dock)", Status = 2, Bauform = 1, Anschluss = "USB" },
            new() { Id = "a1", Name = T("Mikrofonarray") + " (High Definition Audio)", Fluss = Fluss.Aufnahme, Status = 1, IstStandard = true, Lautstaerke = 80, Stumm = false },
            new() { Id = "a2", Name = T("Mikrofon") + " (Webcam)", Fluss = Fluss.Aufnahme, Status = 1, Lautstaerke = 65, Stumm = false },
        };

        AudioGeraet G(string id) => Liste.FirstOrDefault(g => g.Id == id);
        public List<AudioGeraet> Geraete(bool nurAktive) => Liste.Where(g => !nurAktive || g.Aktiv).ToList();
        public string StandardId(Fluss f) => Liste.FirstOrDefault(g => g.Fluss == f && g.IstStandard)?.Id;
        public string Name(string id) => G(id)?.Name;
        public Fluss? FlussVon(string id) => G(id)?.Fluss;
        public bool? IstStumm(string id) => G(id)?.Stumm;
        public bool SetzeStumm(string id, bool stumm) { if (G(id) is not { Aktiv: true } g) return false; g.Stumm = stumm; return true; }
        public bool SetzeLautstaerke(string id, float w) { if (G(id) is not { Aktiv: true } g) return false; g.Lautstaerke = (int)Math.Round(w * 100); return true; }
    }
}
