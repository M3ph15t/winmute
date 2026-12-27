// Zweisprachigkeit: Die deutschen Texte stehen im Quelltext, Englisch.cs enthält die englischen Entsprechungen.
//   T("Lautstärke {0} %", x)          -> „Lautstärke 30 %“ bzw. „Volume 30%“
//   Tn(n, "{0} Gerät(e) …")           -> {0} ist n; für n = 1 gilt der englische Eintrag mit „##1“ am Ende
//   T("alle Mikrofone##Satz")         -> „##…“ unterscheidet gleiche deutsche Texte, die englisch verschieden lauten
// Gespeicherte Werte (Enums, Aufruftexte, Namen von Regeln, Aufgaben und Geräten) werden nie übersetzt.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace AutoMute.Kern
{
    public static class Sprachen
    {
        public const string Auto = "auto";

        /// <summary>Anzeigesprache von Windows – festgehalten, bevor Einstellen() die Sprache des Programms setzt.</summary>
        static readonly CultureInfo Windows = CultureInfo.CurrentUICulture;
        static volatile bool _englisch = !IstDeutsch(Windows);

        public static bool Englisch => _englisch;

        /// <summary>Per Startschalter --sprache vorgegeben; geht der gespeicherten Einstellung vor. null = nicht vorgegeben.</summary>
        public static string Erzwungen { get; set; }

        /// <summary>Fehlende Übersetzungen (für den Test).</summary>
        public static readonly HashSet<string> Fehlend = new();

        static bool IstDeutsch(CultureInfo k) => k.TwoLetterISOLanguageName == "de";

        /// <summary>Unbekanntes und Leeres gilt als „auto“.</summary>
        public static string Normiert(string sprache) => (sprache ?? "").Trim().ToLowerInvariant() switch
        {
            "de" or "deutsch" or "german" => "de",
            "en" or "englisch" or "english" => "en",
            _ => Auto
        };

        public static bool WirdEnglisch(string sprache, CultureInfo windows) => Normiert(sprache) switch
        {
            "de" => false,
            "en" => true,
            _ => !IstDeutsch(windows)
        };

        /// <summary>Stellt die Anzeigesprache nach der gespeicherten Einstellung ein (--sprache hat Vorrang).</summary>
        public static void Einstellen(string gespeichert)
        {
            _englisch = WirdEnglisch(Erzwungen ?? gespeichert, Windows);
            // auch für Texte aus Windows-Bibliotheken (Kontextmenü der Textfelder); Zahlenformate bleiben wie in Windows eingestellt
            var k = _englisch
                ? Windows.TwoLetterISOLanguageName == "en" ? Windows : CultureInfo.GetCultureInfo("en-US")
                : IstDeutsch(Windows) ? Windows : CultureInfo.GetCultureInfo("de-DE");
            CultureInfo.CurrentUICulture = CultureInfo.DefaultThreadCurrentUICulture = k;
        }

        /// <summary>Wertet „--sprache x“ bzw. „--language x“ aus und liefert die übrigen Argumente.</summary>
        public static string[] SchalterAuswerten(string[] args)
        {
            var rest = args.ToList();
            int i = rest.FindIndex(a => a.Equals("--sprache", StringComparison.OrdinalIgnoreCase) || a.Equals("--language", StringComparison.OrdinalIgnoreCase));
            if (i < 0) return args;
            if (i + 1 < rest.Count) { Erzwungen = Normiert(rest[i + 1]); rest.RemoveAt(i + 1); }
            rest.RemoveAt(i);
            Einstellen(Auto);
            return rest.ToArray();
        }

        public static string T(string deutsch)
        {
            if (_englisch)
            {
                if (Kern.Englisch.Tabelle.TryGetValue(deutsch, out var en)) return en;
                lock (Fehlend) Fehlend.Add(deutsch);
            }
            int i = deutsch.IndexOf("##", StringComparison.Ordinal);
            return i < 0 ? deutsch : deutsch[..i];
        }

        public static string T(string deutsch, params object[] werte) => string.Format(T(deutsch), werte);

        /// <summary>Text mit Anzahl: {0} ist n, weitere Werte folgen ab {1}.</summary>
        public static string Tn(int n, string deutsch, params object[] werte) =>
            string.Format(T(n == 1 ? deutsch + "##1" : deutsch), werte.Prepend(n).ToArray());
    }
}
