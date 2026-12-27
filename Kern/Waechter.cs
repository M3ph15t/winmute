// Hintergrunddienst (AutoMute.exe --watch): wartet auf Sperren, Standby, Gerätewechsel usw.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Threading;
using Microsoft.Win32;
using static AutoMute.Kern.Sprachen;

namespace AutoMute.Kern
{
    public static class Waechter
    {
        public const string MutexName = @"Local\AutoMuteWatcher";
        public const string BeendenName = @"Local\AutoMuteWatcherBeenden";

        public static bool Laeuft()
        {
            try { using var m = Mutex.OpenExisting(MutexName); return true; }
            catch { return false; }
        }

        public static bool BeendenAnfordern()
        {
            try { using var ev = EventWaitHandle.OpenExisting(BeendenName); ev.Set(); return true; }
            catch { return false; }
        }

        public static int Start()
        {
            using var mutex = new Mutex(true, MutexName, out bool neu);
            if (!neu) return 0; // läuft schon
            using var beenden = new EventWaitHandle(false, EventResetMode.AutoReset, BeendenName);

            var audio = new Audio();
            var sys = new EchterSystemZustand { GesperrtBekannt = null };
            var werk = new Regelwerk(audio, sys);
            werk.Konfiguration = LadeSicher(null);
            Einstellen(werk.Konfiguration.Sprache);

            var namen = new ConcurrentDictionary<string, string>();
            var zustand = new Dictionary<string, int>();
            var standard = new Dictionary<Fluss, string>();
            try
            {
                foreach (var g in audio.Geraete(false)) { namen[g.Id] = g.Name; zustand[g.Id] = g.Status; }
                standard[Fluss.Wiedergabe] = audio.StandardId(Fluss.Wiedergabe);
                standard[Fluss.Aufnahme] = audio.StandardId(Fluss.Aufnahme);
            }
            catch (Exception ex) { Protokoll.Schreibe(T("Geräteliste beim Start nicht lesbar: ") + ex.Message); }

            string Name(string id)
            {
                if (id == null) return null;
                if (namen.TryGetValue(id, out var n)) return n;
                n = audio.Name(id);
                if (n != null) namen[id] = n;
                return n;
            }

            // Arbeits-Thread: Audio-Rückrufe dürfen nicht blockieren, daher Warteschlange.
            var schlange = new BlockingCollection<Action>();
            var arbeiter = new Thread(() =>
            {
                foreach (var job in schlange.GetConsumingEnumerable())
                    try { job(); } catch (Exception ex) { Protokoll.Schreibe(T("Fehler: ") + ex.Message); }
            }) { IsBackground = true, Name = "AutoMute-Arbeiter" };
            arbeiter.SetApartmentState(ApartmentState.MTA);
            arbeiter.Start();

            void Verarbeite(Ereignis e)
            {
                try { werk.Verarbeite(e); }
                catch (Exception ex) { Protokoll.Schreibe(T("{0} -> Fehler: {1}", e.Beschreibung, ex.Message)); }
            }

            // Ändert jemand anders als AutoMute die Stummschaltung (Benutzer, Mischer, Taste), gilt sie als seine Einstellung.
            var stummBeob = new Audio.StummBeobachter();
            stummBeob.StummGeaendert += (id, stumm, kontext) =>
            {
                if (kontext == Audio.AutoMuteKontext) return;
                schlange.Add(() => werk.FremdGeschaltet(id, Name(id), stumm, kontext));
            };
            schlange.Add(() =>
            {
                // Umstieg von 2.1: Dort schaltete AutoMute freigegebene Geräte beim Trennen selbst stumm – diese
                // Stummschaltungen gehören AutoMute, sonst blieben die Geräte beim nächsten Verbinden stumm.
                var k = werk.Konfiguration;
                if (!DateiMerker.Vorhanden && k.Freigaben.Count > 0)
                {
                    try
                    {
                        int n = 0;
                        foreach (var g in audio.Geraete(false).Where(g => g.Fluss == Fluss.Wiedergabe && k.IstFreigegeben(g.Name)))
                            if (werk.Merker.Setze(g.Id, true)) n++;
                        Protokoll.Schreibe(Tn(n, "Umstieg: {0} Einträge freigegebener Geräte als „von AutoMute stummgeschaltet“ übernommen"));
                    }
                    catch (Exception ex) { Protokoll.Schreibe(T("Umstieg fehlgeschlagen: ") + ex.Message); }
                }
                try { foreach (var g in audio.Geraete(true).Where(g => g.Fluss == Fluss.Wiedergabe)) stummBeob.Beobachte(g.Id); }
                catch (Exception ex) { Protokoll.Schreibe(T("Stumm-Beobachtung nicht verfügbar: ") + ex.Message); }
            });

            void NachkontrolleSpaeter(string id, string name, int ms) =>
                _ = System.Threading.Tasks.Task.Delay(ms).ContinueWith(_ =>
                {
                    try { schlange.Add(() => werk.Nachkontrolle(id, name)); } catch (InvalidOperationException) { } // Dienst endet
                });
            werk.Spaeter = NachkontrolleSpaeter;

            Audio.Beobachter beobachter = null;
            try
            {
                beobachter = new Audio.Beobachter();
                beobachter.StandardGeaendert += (fluss, id) => schlange.Add(() =>
                {
                    standard.TryGetValue(fluss, out var alt);
                    if (alt == id) return;
                    standard[fluss] = id;
                    Verarbeite(new Ereignis
                    {
                        Typ = AusloeserTyp.StandardGeaendert, Fluss = fluss,
                        GeraetId = id, GeraetName = Name(id), VorherId = alt, VorherName = Name(alt)
                    });
                });
                beobachter.StatusGeaendert += (id, st) => schlange.Add(() =>
                {
                    bool bekannt = zustand.TryGetValue(id, out int alt);
                    zustand[id] = st;
                    bool warAktiv = bekannt && alt == Audio.StatusAktiv, istAktiv = st == Audio.StatusAktiv;
                    if (warAktiv == istAktiv) return;
                    if (!bekannt && !istAktiv) return;
                    var fluss = audio.FlussVon(id);
                    // vor der Verarbeitung beobachten, damit keine Schaltung kurz nach dem Verbinden verloren geht
                    if (istAktiv && fluss == Fluss.Wiedergabe) stummBeob.Beobachte(id); else stummBeob.Vergiss(id);
                    Verarbeite(new Ereignis
                    {
                        Typ = istAktiv ? AusloeserTyp.GeraetVerbunden : AusloeserTyp.GeraetGetrennt,
                        Fluss = fluss, GeraetId = id, GeraetName = Name(id)
                    });
                    if (istAktiv && fluss == Fluss.Wiedergabe)
                        foreach (int ms in new[] { 2500, 6000, 12000 }) NachkontrolleSpaeter(id, Name(id), ms);
                });
            }
            catch (Exception ex) { Protokoll.Schreibe(T("Audio-Benachrichtigungen nicht verfügbar: ") + ex.Message); }

            // Sperren/Standby direkt im Ereignis verarbeiten, damit die Stummschaltung vor dem Schlafen fertig ist.
            bool? letzterAkku = sys.AmAkku;
            SessionSwitchEventHandler sitzung = (s, e) =>
            {
                if (e.Reason == SessionSwitchReason.SessionLock) { sys.GesperrtBekannt = true; Verarbeite(new Ereignis { Typ = AusloeserTyp.Gesperrt }); }
                else if (e.Reason == SessionSwitchReason.SessionUnlock) { sys.GesperrtBekannt = false; Verarbeite(new Ereignis { Typ = AusloeserTyp.Entsperrt }); }
            };
            PowerModeChangedEventHandler energie = (s, e) =>
            {
                if (e.Mode == PowerModes.Suspend) Verarbeite(new Ereignis { Typ = AusloeserTyp.Standby });
                else if (e.Mode == PowerModes.Resume) Verarbeite(new Ereignis { Typ = AusloeserTyp.Aufgewacht });
                else if (e.Mode == PowerModes.StatusChange)
                {
                    var akku = sys.AmAkku;
                    if (akku != null && akku != letzterAkku)
                    {
                        if (letzterAkku != null) Verarbeite(new Ereignis { Typ = akku == true ? AusloeserTyp.AufAkku : AusloeserTyp.AufNetz });
                        letzterAkku = akku;
                    }
                }
            };
            SystemEvents.SessionSwitch += sitzung;
            SystemEvents.PowerModeChanged += energie;

            // Regeldatei beobachten und bei Änderung neu laden.
            Timer neuLaden = null;
            neuLaden = new Timer(_ =>
            {
                var k = LadeSicher(werk.Konfiguration);
                if (!ReferenceEquals(k, werk.Konfiguration))
                {
                    werk.Konfiguration = k;
                    Einstellen(k.Sprache);
                    Protokoll.Schreibe(T("Regeln neu geladen – {0} von {1} aktiv", k.Regeln.Count(r => r.Aktiv), k.Regeln.Count));
                }
            }, null, Timeout.Infinite, Timeout.Infinite);
            Directory.CreateDirectory(Pfade.Ordner);
            using var fsw = new FileSystemWatcher(Pfade.Ordner) { NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size };
            void Geaendert(object s, FileSystemEventArgs e)
            {
                if (string.Equals(e.Name, "regeln.json", StringComparison.OrdinalIgnoreCase)) neuLaden.Change(400, Timeout.Infinite);
            }
            fsw.Changed += Geaendert; fsw.Created += Geaendert; fsw.Renamed += (s, e) => Geaendert(s, e);
            fsw.EnableRaisingEvents = true;

            var k0 = werk.Konfiguration;
            Protokoll.Schreibe(T("Watcher gestartet – {0} von {1} Regeln aktiv", k0.Regeln.Count(r => r.Aktiv), k0.Regeln.Count));
            schlange.Add(() => Verarbeite(new Ereignis { Typ = AusloeserTyp.WaechterStart }));

            var dispatcher = Dispatcher.CurrentDispatcher;
            var warter = new Thread(() => { beenden.WaitOne(); dispatcher.InvokeShutdown(); }) { IsBackground = true };
            warter.Start();
            Dispatcher.Run();

            SystemEvents.SessionSwitch -= sitzung;
            SystemEvents.PowerModeChanged -= energie;
            beobachter?.Dispose();
            stummBeob.Dispose();
            schlange.CompleteAdding();
            arbeiter.Join(3000);
            neuLaden.Dispose();
            Protokoll.Schreibe(T("Watcher beendet"));
            return 0;
        }

        /// <summary>Lädt regeln.json; bei Fehlern bleibt die bisherige Konfiguration (oder der Standard) aktiv.</summary>
        static Konfiguration LadeSicher(Konfiguration bisher)
        {
            for (int versuch = 0; versuch < 3; versuch++)
            {
                try { return Konfiguration.Laden(Pfade.Regeln); }
                catch (IOException) { Thread.Sleep(150); }
                catch (Exception ex)
                {
                    Protokoll.Schreibe(T(bisher != null ? "regeln.json fehlerhaft, bisherige Regeln bleiben aktiv: {0}" : "regeln.json fehlerhaft, Standardregeln aktiv: {0}", ex.Message));
                    return bisher ?? Konfiguration.Standard();
                }
            }
            return bisher ?? Konfiguration.Standard();
        }
    }
}
