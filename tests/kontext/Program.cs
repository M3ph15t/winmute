// Echttest für Audio.StummBeobachter: schaltet ein Gerät (Standard: erstes Mikrofon, das nicht Standard ist)
// je einmal mit AutoMute-Kennung und „von Hand“ um und prüft, ob der Rückruf den Urheber richtig meldet.
// Der ursprüngliche Zustand wird wiederhergestellt.   dotnet run -- [Teil des Gerätenamens]
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using AutoMute.Kern;

static class Program
{
    static int Main(string[] args)
    {
        var audio = new Audio();
        var g = audio.Geraete(true).FirstOrDefault(x => args.Length > 0 ? x.Name.Contains(args[0], StringComparison.OrdinalIgnoreCase) : x.Fluss == Fluss.Aufnahme && !x.IstStandard);
        if (g == null) { Console.WriteLine("Kein passendes Gerät."); return 2; }
        bool start = audio.IstStumm(g.Id) == true;
        Console.WriteLine($"Gerät: {g.Name}, stumm: {start}");
        var meldungen = new List<(bool stumm, bool auto)>();
        using var b = new Audio.StummBeobachter();
        b.StummGeaendert += (id, s, kontext) => { lock (meldungen) meldungen.Add((s, kontext == Audio.AutoMuteKontext)); };
        if (!b.Beobachte(g.Id)) { Console.WriteLine("Beobachten fehlgeschlagen."); return 2; }
        int fehler = 0;
        void Schritt(bool stumm, bool vonHand)
        {
            lock (meldungen) meldungen.Clear();
            audio.SetzeStumm(g.Id, stumm, vonHand);
            Thread.Sleep(400);
            List<(bool stumm, bool auto)> m; lock (meldungen) m = meldungen.ToList();
            bool ok = m.Count == 1 && m[0].stumm == stumm && m[0].auto == !vonHand;
            if (!ok) fehler++;
            Console.WriteLine($"  {(ok ? "ok    " : "FEHLER")} {(vonHand ? "von Hand" : "AutoMute")} -> {(stumm ? "stumm" : "Ton an")}: Meldungen {string.Join(", ", m.Select(x => $"(stumm={x.stumm}, AutoMute={x.auto})"))}");
        }
        Schritt(!start, false);  // AutoMute schaltet um
        Schritt(start, true);    // von Hand zurück
        Schritt(!start, true);   // von Hand um
        Schritt(start, false);   // AutoMute zurück
        lock (meldungen) meldungen.Clear();
        audio.SetzeStumm(g.Id, true, true); Thread.Sleep(300);
        lock (meldungen) Console.WriteLine($"  {(meldungen.Count == 0 ? "ok    " : "FEHLER")} gleicher Zustand erneut gesetzt -> keine Meldung");
        audio.SetzeStumm(g.Id, start, true);
        Console.WriteLine($"Zustand wiederhergestellt: stumm = {audio.IstStumm(g.Id)}");
        return fehler == 0 ? 0 : 1;
    }
}
