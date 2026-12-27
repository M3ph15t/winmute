// Übersetzung: Sind alle verwendeten Texte in Kern\Englisch.cs vorhanden, ist nichts überzählig, passen die Platzhalter,
// und steht kein sichtbarer Text ungeschützt (ohne T) im Quelltext?
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using AutoMute.Kern;

static partial class Program
{
    const string Literal = "\"((?:[^\"\\\\]|\\\\.)*)\"";
    static string Wurzel([CallerFilePath] string hier = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(hier), ".."));

    static void Uebersetzung()
    {
        Console.WriteLine("Übersetzung");
        var schluessel = new HashSet<string>();
        var offen = new List<string>();
        var csDateien = new[] { "Kern", "Gui" }.SelectMany(o => Directory.GetFiles(Path.Combine(Wurzel(), o), "*.cs"))
            .Append(Path.Combine(Wurzel(), "Program.cs")).Where(f => Path.GetFileName(f) is not ("Englisch.cs" or "Sprachen.cs")).ToList();

        foreach (var f in csDateien)
        {
            string s = string.Join("\n", File.ReadAllLines(f).Select(z => Regex.Replace(z, @"(^|\s)//.*$", "")));
            // Einzahl-Einträge gehören zu Tn("…")
            foreach (Match m in Regex.Matches(s, @"\bTn\(\w+, " + Literal)) { schluessel.Add(Regex.Unescape(m.Groups[1].Value)); schluessel.Add(Regex.Unescape(m.Groups[1].Value) + "##1"); }
            foreach (Match m in Regex.Matches(s, @"\bT\(" + Literal)) schluessel.Add(Regex.Unescape(m.Groups[1].Value));
            foreach (Match m in Regex.Matches(s, @"\bT\([^""\n]*\? " + Literal + @"\s*: " + Literal)) { schluessel.Add(Regex.Unescape(m.Groups[1].Value)); schluessel.Add(Regex.Unescape(m.Groups[2].Value)); }
            // Rest: Texte mit Umlauten, Anführungszeichen oder mehreren deutschen Wörtern dürfen nicht außerhalb von T stehen
            string rest = Regex.Replace(s, @"\bTn?\((\w+, )?" + Literal, "");
            rest = Regex.Replace(rest, @"\bT\([^""\n]*\? " + Literal + @"\s*: " + Literal, "");
            foreach (Match m in Regex.Matches(rest, Literal))
                if (Regex.IsMatch(m.Groups[1].Value, @"[äöüßÄÖÜ„…]|[a-zäöüß]{3,} [a-zäöüß]{3,}|^(Regel|Aus|An|Fehler|Stumm|Ton|Akku|Netz)\b")) offen.Add(Path.GetFileName(f) + ": " + m.Value);
        }
        var fest = new HashSet<string> { "AutoMute", "ms", "22:00", "07:00", "Sprache / Language", @"\AutoMute\Watcher", @"\AutoMute\Ereignis ist die Absicherung" };
        foreach (var f in Directory.GetFiles(Path.Combine(Wurzel(), "Gui"), "*.xaml"))
        {
            string s = Regex.Replace(File.ReadAllText(f), "<!--.*?-->", "", RegexOptions.Singleline);
            foreach (Match m in Regex.Matches(s, @"\{local:T '([^']*)'\}")) schluessel.Add(m.Groups[1].Value.Replace(@"\\", @"\"));
            foreach (Match m in Regex.Matches(s, "\\b(Text|Content|ToolTip|Title|Header|OnContent|OffContent|PlaceholderText|AutomationProperties\\.Name)=\"([^\"{][^\"]*)\""))
                if (!fest.Contains(m.Groups[2].Value)) offen.Add(Path.GetFileName(f) + ": " + m.Value);
            foreach (Match m in Regex.Matches(s, @">([^<>]*\p{L}{2}[^<>]*)<")) offen.Add(Path.GetFileName(f) + ": " + m.Groups[1].Value.Trim());
        }
        Liste("Alle Texte sind übersetzt", schluessel.Where(k => !Englisch.Tabelle.ContainsKey(k)));
        Liste("Keine überzähligen Übersetzungen", Englisch.Tabelle.Keys.Where(k => !schluessel.Contains(k)));
        Liste("Kein sichtbarer Text ohne Übersetzung im Quelltext", offen);
        Liste("Gleiche Platzhalter in beiden Sprachen", Englisch.Tabelle.Where(e => !Platzhalter(e.Key).SequenceEqual(Platzhalter(e.Value))).Select(e => e.Key));
        Liste("Englische Texte ohne Umlaute und deutsche Anführungszeichen", Englisch.Tabelle.Values.Where(v => Regex.IsMatch(v, "[äöüßÄÖÜ„]| …")));

        // Einrichtungsskript: eigene kleine Tabelle
        string ps = File.ReadAllText(Path.Combine(Wurzel(), "einrichten.ps1"));
        var psTabelle = Regex.Matches(ps, @"(?m)^    '([^']+)' = '([^']+)'\r?$").ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value);
        var psTexte = Regex.Matches(ps, @"\bT '([^']+)'").Select(m => m.Groups[1].Value).ToHashSet();
        Pruefe(psTexte.Count > 10 && psTexte.SetEquals(psTabelle.Keys) && psTabelle.All(e => Platzhalter(e.Key).SequenceEqual(Platzhalter(e.Value))), "einrichten.ps1: Texte und Tabelle stimmen überein");

        // Zur Laufzeit: alles, was aus Enums zusammengesetzt wird
        Sprachen.Einstellen("en");
        var saetze = new List<string>();
        foreach (var liste in new[] { Texte.Ausloeser, Texte.Bedingungen, Texte.Aktionen, Texte.Richtungen, Texte.Ziele }) saetze.AddRange(liste.Select(a => a.Text));
        foreach (var richtung in Enum.GetValues<Richtung>())
        {
            saetze.Add(Texte.RichtungKurz(richtung));
            foreach (var geraet in new[] { "", "A|B" })
            {
                foreach (var t in Enum.GetValues<AusloeserTyp>()) saetze.Add(new Ausloeser { Typ = t, Richtung = richtung, Geraet = geraet, Text = geraet }.Beschreibung());
                foreach (var t in Enum.GetValues<BedingungTyp>()) saetze.Add(new Bedingung { Typ = t, Richtung = richtung, Geraet = "A|B", Programm = "x" }.Beschreibung());
            }
        }
        foreach (var t in Enum.GetValues<AktionTyp>()) foreach (var z in Enum.GetValues<Ziel>()) saetze.Add(new Aktion { Typ = t, Ziel = z, Geraet = "A", Wert = 10 }.Beschreibung());
        foreach (var t in Enum.GetValues<AusloeserTyp>()) foreach (var fl in Enum.GetValues<Fluss>()) saetze.Add(new Ereignis { Typ = t, Fluss = fl, GeraetName = "A", VorherName = "B", Text = "C" }.Beschreibung);
        foreach (int st in new[] { 1, 2, 4, 8, 0 }) saetze.Add(new AudioGeraet { Status = st }.StatusText);
        Liste("Zur Laufzeit fehlt keine Übersetzung", Sprachen.Fehlend);
        Liste("Zusammengesetzte Sätze ohne deutsche Reste", saetze.Where(x => Regex.IsMatch(x, @"[äöüßÄÖÜ„]|\b(der|die|das|ein|wird|ist|und|oder|Rechner|Mikrofon|Standby)\b")));

        var r = new Regel { VerzoegerungMs = 750 };
        r.Ausloeser.Add(new Ausloeser { Typ = AusloeserTyp.StandardGeaendert, Richtung = Richtung.Wiedergabe });
        r.Ausloeser.Add(new Ausloeser { Typ = AusloeserTyp.GeraetGetrennt, Geraet = "Buds|Headset" });
        r.Bedingungen.Add(new Bedingung { Typ = BedingungTyp.StandardIst, Richtung = Richtung.Wiedergabe, Geraet = "Speakers" });
        r.Bedingungen.Add(new Bedingung { Typ = BedingungTyp.Uhrzeit });
        r.Aktionen.Add(new Aktion { Typ = AktionTyp.Stumm, Ziel = Ziel.StandardWiedergabe });
        r.Aktionen.Add(new Aktion { Typ = AktionTyp.Lautstaerke, Ziel = Ziel.AlleWiedergabe, Wert = 15 });
        Pruefe(r.Zusammenfassung == "When the default playback device changes or “Buds” or “Headset” is disconnected, if the default playback device is named “Speakers” and the time is between 22:00 and 07:00: after 750 ms, mute the default playback device, then set all playback devices to 15% volume.",
               "Regel als Satz: " + r.Zusammenfassung);

        var (w, a, z2, log) = Neu(Konfiguration.Standard());
        w.Verarbeite(new Ereignis { Typ = AusloeserTyp.Gesperrt });
        Pruefe(log.Single() == "Lock and sleep: Locked -> 3 devices muted", "Protokollzeile: " + log.Single());
        a.Liste.RemoveAll(g => g.Id != "lsp"); log.Clear();
        w.Verarbeite(new Ereignis { Typ = AusloeserTyp.Aufruf, Text = "Aufgabe" });
        Pruefe(log.Single() == "Lock and sleep: Call “Aufgabe” -> 1 device muted" && a.Stumm["lsp"], "Einzahl, und der Aufruftext der Aufgabe bleibt: " + log.Single());

        // Gespeichertes ist sprachunabhängig
        var k = Konfiguration.Standard(); k.Sprache = "en"; k.Regeln[0].Name = "Sperren und Standby";
        string json = System.Text.Json.JsonSerializer.Serialize(k, Konfiguration.JsonOptionen);
        Pruefe(json.Contains("\"StandardGeaendert\"") && json.Contains("\"Stumm\"") && json.Contains("Sperren und Standby") && json.Contains("\"Sprache\": \"en\""), "JSON-Werte und vorhandene Regelnamen bleiben unübersetzt");
        var alt = System.Text.Json.JsonSerializer.Deserialize<Konfiguration>("{\"Version\": 1, \"Regeln\": [], \"Sprache\": null}", Konfiguration.JsonOptionen);
        var ganzAlt = System.Text.Json.JsonSerializer.Deserialize<Konfiguration>("{\"Version\": 1, \"Regeln\": []}", Konfiguration.JsonOptionen);
        Pruefe(Sprachen.Normiert(alt.Sprache) == "auto" && ganzAlt.Sprache == "auto", "regeln.json bis 2.3 ohne Sprache lädt, Sprache automatisch");

        // Wahl der Sprache
        CultureInfo K(string n) => CultureInfo.GetCultureInfo(n);
        Pruefe(!Sprachen.WirdEnglisch("auto", K("de-AT")) && Sprachen.WirdEnglisch("auto", K("en-US")) && Sprachen.WirdEnglisch("auto", K("fr-FR"))
               && Sprachen.WirdEnglisch("en", K("de-DE")) && !Sprachen.WirdEnglisch("de", K("en-US")) && !Sprachen.WirdEnglisch("quatsch", K("de-DE")), "Automatisch: Deutsch bei deutschem Windows, sonst Englisch; Einstellung geht vor");
        var restArgs = Sprachen.SchalterAuswerten(new[] { "--einstellungen", "Info", "--sprache", "de" });
        Sprachen.Einstellen("en");
        Pruefe(restArgs.SequenceEqual(new[] { "--einstellungen", "Info" }) && !Sprachen.Englisch, "--sprache de geht der gespeicherten Einstellung vor");
        Sprachen.Erzwungen = null;
        Sprachen.Einstellen("de");
        Pruefe(Sprachen.T("alle Mikrofone##Satz") == "alle Mikrofone" && Sprachen.Tn(1, "{0} Gerät(e) stummgeschaltet") == "1 Gerät(e) stummgeschaltet", "Deutsch unverändert, ohne Zusätze");
    }

    static IEnumerable<string> Platzhalter(string s) => Regex.Matches(s, @"\{\d(:[^}]*)?\}").Select(m => m.Value).Distinct().OrderBy(x => x, StringComparer.Ordinal);

    static void Liste(string was, IEnumerable<string> treffer)
    {
        var l = treffer.ToList();
        Pruefe(l.Count == 0, was + (l.Count == 0 ? "" : ":\n         " + string.Join("\n         ", l)));
    }
}
