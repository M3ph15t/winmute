// AutoMute – Einstiegspunkt.
//   AutoMute.exe                 -> Einstellungen (Oberfläche); --einstellungen <Seite> öffnet Regeln|Geraete|Protokoll|Info|NeueRegel
//   AutoMute.exe --watch         -> Hintergrunddienst (Aufgabe \AutoMute\Watcher)
//   AutoMute.exe --beenden       -> laufenden Hintergrunddienst beenden
//   AutoMute.exe --geraete       -> Audiogeräte in der Konsole auflisten
//   AutoMute.exe <Text>          -> Auslöser „Aufruf von außen“ mit diesem Text (z. B. „Aufgabe“), dann Ende
using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using AutoMute.Kern;

namespace AutoMute
{
    public static class Program
    {
        [STAThread]
        public static int Main(string[] args)
        {
            string a0 = args.Length > 0 ? args[0] : "";
            switch (a0.ToLowerInvariant())
            {
                case "":
                case "--einstellungen":
                    return Gui.App.Starten(args.Length > 1 ? args[1] : null);
                case "--watch":
                    return Waechter.Start();
                case "--beenden":
                    return Waechter.BeendenAnfordern() ? 0 : 1;
                case "--geraete":
                    return GeraeteAusgeben();
                default:
                    return Einmal(string.Join(" ", args));
            }
        }

        static int Einmal(string text)
        {
            try
            {
                var werk = new Regelwerk(new Audio(), new EchterSystemZustand());
                werk.Konfiguration = Konfiguration.Laden(Pfade.Regeln);
                var offen = werk.Verarbeite(new Ereignis { Typ = AusloeserTyp.Aufruf, Text = text });
                if (offen.Count > 0) Task.WaitAll(offen.ToArray(), TimeSpan.FromSeconds(90));
                return 0;
            }
            catch (Exception ex)
            {
                // Notbremse: wenn die Regeln nicht lesbar sind, wie früher alles stummschalten
                Protokoll.Schreibe($"Aufruf „{text}“ -> Regeln nicht lesbar ({ex.Message}), schalte alles stumm");
                var audio = new Audio();
                int n = audio.Geraete(true).Count(g => audio.SetzeStumm(g.Id, true));
                Protokoll.Schreibe($"Aufruf „{text}“ -> {n} Gerät(e) stummgeschaltet");
                return 2;
            }
        }

        static int GeraeteAusgeben()
        {
            AttachConsole(-1);
            var audio = new Audio();
            foreach (var g in audio.Geraete(false).OrderBy(g => g.Fluss).ThenBy(g => g.Status).ThenBy(g => g.Name))
                Console.WriteLine($"{g.Fluss,-11} {g.StatusText,-16} {(g.IstStandard ? "Standard" : ""),-9} {(g.Stumm == true ? "stumm" : g.Stumm == false ? "an" : ""),-6} {(g.Lautstaerke?.ToString() ?? ""),4}  {g.Name}");
            Console.WriteLine($"Watcher läuft: {(Waechter.Laeuft() ? "ja" : "nein")}");
            return 0;
        }

        [DllImport("kernel32.dll")] static extern bool AttachConsole(int pid);
    }
}
