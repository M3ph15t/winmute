using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using AutoMute.Kern;
using Wpf.Ui.Controls;
using static AutoMute.Kern.Sprachen;

namespace AutoMute.Gui
{
    /// <summary>Ein Ausgabegerät nach Namen (Windows führt manche Geräte mehrfach, z. B. nach Treiberwechsel).</summary>
    public sealed class FreigabeAnzeige
    {
        public string Name { get; init; }
        public bool Frei { get; init; }
        public bool Aktiv { get; init; }
        public bool? Stumm { get; init; }
        public int? Bauform { get; init; }
        public string Anschluss { get; init; }
        public bool Bekannt { get; init; } = true;
        public List<string> AktiveIds { get; init; } = new();
        public double Deckkraft => Aktiv ? 1.0 : 0.6;
        public SymbolRegular Symbol => Bauform == 5 ? SymbolRegular.Headset24 : Bauform == 3 ? SymbolRegular.Headphones24 : SymbolRegular.Speaker224;
        public string Untertitel
        {
            get
            {
                var t = new List<string> { !Bekannt ? T("Windows kennt das Gerät nicht mehr") : Aktiv ? T("Verbunden") : T("Nicht verbunden") };
                if (Anschluss != null) t.Add(Anschluss);
                if (Bauform == 3) t.Add(T("Kopfhörer"));
                else if (Bauform == 5) t.Add(T("Headset"));
                if (Aktiv && Stumm == true) t.Add(T("stumm"));
                if (Aktiv && Stumm == false) t.Add(T("Ton an"));
                return string.Join(" · ", t);
            }
        }
    }

    public partial class KopfhoererSeite : Page
    {
        static Konfiguration K => GuiZustand.Konfiguration;
        Audio.Beobachter _beobachter;
        readonly DispatcherTimer _verzoegert = new() { Interval = TimeSpan.FromMilliseconds(400) };

        public KopfhoererSeite()
        {
            InitializeComponent();
            if (Environment.GetCommandLineArgs().Any(a => a.Equals("KopfhoererAlle", StringComparison.OrdinalIgnoreCase))) AlleZeigen.IsChecked = true;
            _verzoegert.Tick += (_, _) => { _verzoegert.Stop(); Laden(); };
            Loaded += (_, _) =>
            {
                NachEntsperren.IsChecked = K.FreigabeNachEntsperren;
                Laden();
                if (Beispiel.An) return;
                try
                {
                    _beobachter ??= new Audio.Beobachter();
                    _beobachter.StandardGeaendert += BeiAenderung;
                    _beobachter.StatusGeaendert += BeiAenderung2;
                }
                catch { }
            };
            Unloaded += (_, _) =>
            {
                if (_beobachter == null) return;
                _beobachter.StandardGeaendert -= BeiAenderung;
                _beobachter.StatusGeaendert -= BeiAenderung2;
            };
        }

        void BeiAenderung(Fluss f, string id) => Dispatcher.BeginInvoke(() => { _verzoegert.Stop(); _verzoegert.Start(); });
        void BeiAenderung2(string id, int st) => BeiAenderung(Fluss.Wiedergabe, id);

        void Laden()
        {
            try
            {
                var geraete = GuiZustand.NeuesAudio().Geraete(false).Where(g => g.Fluss == Fluss.Wiedergabe && !string.IsNullOrWhiteSpace(g.Name)).ToList();
                var liste = geraete.GroupBy(g => Geraetename.OhneNummer(g.Name), StringComparer.OrdinalIgnoreCase).Select(gr =>
                {
                    var aktive = gr.Where(g => g.Aktiv).ToList();
                    return new FreigabeAnzeige
                    {
                        Name = gr.Key,
                        Frei = K.IstFreigegeben(gr.Key),
                        Aktiv = aktive.Count > 0,
                        Stumm = aktive.Count == 0 ? null : aktive.Any(g => g.Stumm == true),
                        Bauform = gr.Select(g => g.Bauform).FirstOrDefault(b => b != null),
                        Anschluss = gr.Select(g => g.Anschluss).FirstOrDefault(b => b != null),
                        AktiveIds = aktive.Select(g => g.Id).ToList(),
                    };
                }).ToList();
                // Freigaben, die Windows gerade nicht kennt, trotzdem zeigen – sonst ließen sie sich nicht mehr abwählen
                foreach (var f in K.Freigaben.Where(f => !string.IsNullOrWhiteSpace(f) && liste.All(a => !Geraetename.Gleich(a.Name, f))))
                    liste.Add(new FreigabeAnzeige { Name = Geraetename.OhneNummer(f), Frei = true, Bekannt = false });

                if (AlleZeigen.IsChecked != true)
                    liste = liste.Where(a => a.Frei || a.Aktiv || a.Bauform is 3 or 5 || a.Anschluss != null).ToList();
                Liste.ItemsSource = liste.OrderByDescending(a => a.Frei).ThenByDescending(a => a.Aktiv).ThenBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
                Leer.Visibility = liste.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
                if (!GuiZustand.DienstLaeuft())
                    Zeige(InfoBarSeverity.Warning, T("Hintergrunddienst läuft nicht"), T("Ohne ihn wirkt die Auswahl nicht. Starten unter „Dienst und Info“."));
            }
            catch (Exception ex) { Zeige(InfoBarSeverity.Error, T("Geräte nicht lesbar"), ex.Message); }
        }

        void Zeige(InfoBarSeverity s, string titel, string text)
        {
            Hinweis.Severity = s; Hinweis.Title = titel; Hinweis.Message = text; Hinweis.IsOpen = true;
        }

        bool Speichern()
        {
            try { GuiZustand.Speichern(); return true; }
            catch (Exception ex) { Zeige(InfoBarSeverity.Error, T("Speichern fehlgeschlagen"), ex.Message); return false; }
        }

        void Frei_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is not FreigabeAnzeige a) return;
            bool frei = (sender as System.Windows.Controls.Primitives.ToggleButton)?.IsChecked == true;
            K.Freigaben.RemoveAll(f => Geraetename.Gleich(f, a.Name));
            if (frei) K.Freigaben.Add(a.Name);
            if (!Speichern()) { Laden(); return; }

            // Gleich wirken lassen. Auswählen: nur eine Stummschaltung von AutoMute aufheben, deine eigene bleibt.
            // Abwählen: verbundenes Gerät stummschalten (wie alle nicht ausgewählten).
            if (a.AktiveIds.Count > 0)
            {
                var audio = GuiZustand.NeuesAudio(); var merker = new DateiMerker();
                string text;
                if (frei)
                {
                    var vonAutoMute = a.AktiveIds.Where(id => audio.IstStumm(id) == true && merker.Enthaelt(id)).ToList();
                    foreach (var id in vonAutoMute) if (audio.SetzeStumm(id, false)) merker.Setze(id, false);
                    new DateiStatus().Setze(a.Name, vonAutoMute.Count == 0 && a.Stumm == true); // ab jetzt gilt, was gerade eingestellt ist
                    text = vonAutoMute.Count > 0 ? T("Ausgewählt – Ton ist jetzt an.")
                         : a.Stumm == true ? T("Ausgewählt. Es ist von Hand stummgeschaltet und bleibt es, bis du es selbst einschaltest.")
                         : T("Ausgewählt – hat Ton und behält ihn, solange es verbunden ist.");
                }
                else
                {
                    foreach (var id in a.AktiveIds)
                    {
                        bool? vorher = audio.IstStumm(id);
                        if (audio.SetzeStumm(id, true) && vorher == false) merker.Setze(id, true);
                    }
                    text = T("Nicht mehr ausgewählt – jetzt stummgeschaltet.");
                }
                Zeige(InfoBarSeverity.Success, a.Name, text);
            }
            else Zeige(InfoBarSeverity.Success, a.Name, frei ? T("Ausgewählt – hat Ton, sobald es verbunden wird (außer du hattest es selbst stummgeschaltet).") : T("Nicht mehr ausgewählt."));
            Laden();
        }

        void NachEntsperren_Click(object sender, RoutedEventArgs e)
        {
            K.FreigabeNachEntsperren = NachEntsperren.IsChecked == true;
            Speichern();
        }

        void Aktualisieren_Click(object sender, RoutedEventArgs e) => Laden();
        void Filter_Click(object sender, RoutedEventArgs e) => Laden();
    }
}
