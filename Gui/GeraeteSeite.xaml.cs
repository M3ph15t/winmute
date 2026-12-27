using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using AutoMute.Kern;
using Wpf.Ui.Controls;
using static AutoMute.Kern.Sprachen;

namespace AutoMute.Gui
{
    public sealed class GeraetAnzeige
    {
        public AudioGeraet G { get; init; }
        public string Name => G.Name;
        public bool Aktiv => G.Aktiv;
        public bool Stumm => G.Stumm == true;
        public double Deckkraft => G.Aktiv ? 1.0 : 0.6;
        public SymbolRegular Symbol => G.Fluss == Fluss.Aufnahme
            ? (Stumm ? SymbolRegular.MicOff24 : SymbolRegular.Mic24)
            : (Stumm ? SymbolRegular.SpeakerMute24 : SymbolRegular.Speaker224);
        public string Untertitel
        {
            get
            {
                var teile = new System.Collections.Generic.List<string> { G.StatusText };
                if (G.IstStandard) teile.Add(T("Standardgerät"));
                if (G.Aktiv && G.Lautstaerke != null) teile.Add(T("Lautstärke {0} %", G.Lautstaerke));
                if (G.Aktiv && G.Stumm == true) teile.Add(T("stumm"));
                return string.Join(" · ", teile);
            }
        }
    }

    public partial class GeraeteSeite : Page
    {
        Audio.Beobachter _beobachter;
        readonly DispatcherTimer _verzoegert = new() { Interval = TimeSpan.FromMilliseconds(400) };

        public GeraeteSeite()
        {
            InitializeComponent();
            if (Environment.GetCommandLineArgs().Any(a => a.Equals("GeraeteAlle", StringComparison.OrdinalIgnoreCase))) AuchGetrennte.IsChecked = true;
            _verzoegert.Tick += (_, _) => { _verzoegert.Stop(); Laden(); };
            Loaded += (_, _) =>
            {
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
                var alle = GuiZustand.NeuesAudio().Geraete(AuchGetrennte.IsChecked != true)
                    .OrderByDescending(g => g.IstStandard).ThenByDescending(g => g.Aktiv).ThenBy(g => g.Name)
                    .Select(g => new GeraetAnzeige { G = g }).ToList();
                Wiedergabe.ItemsSource = alle.Where(a => a.G.Fluss == Fluss.Wiedergabe).ToList();
                Aufnahme.ItemsSource = alle.Where(a => a.G.Fluss == Fluss.Aufnahme).ToList();
            }
            catch (Exception ex) { Zeige(InfoBarSeverity.Error, T("Geräte nicht lesbar"), ex.Message); }
        }

        void Zeige(InfoBarSeverity s, string titel, string text)
        {
            Hinweis.Severity = s; Hinweis.Title = titel; Hinweis.Message = text; Hinweis.IsOpen = true;
        }

        void Aktualisieren_Click(object sender, RoutedEventArgs e) => Laden();
        void Filter_Click(object sender, RoutedEventArgs e) => Laden();

        void Stumm_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is not GeraetAnzeige a) return;
            bool stumm = (sender as System.Windows.Controls.Primitives.ToggleButton)?.IsChecked == true;
            if (!GuiZustand.SetzeStummVonHand(a.G.Id, stumm)) Zeige(InfoBarSeverity.Warning, T("Nicht möglich"), T("„{0}“ ließ sich nicht umschalten.", a.Name));
            Laden();
        }

        void Kopieren_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is not GeraetAnzeige a) return;
            try { Clipboard.SetText(a.Name); Zeige(InfoBarSeverity.Success, T("Kopiert"), a.Name); }
            catch (Exception ex) { Zeige(InfoBarSeverity.Error, T("Kopieren fehlgeschlagen"), ex.Message); }
        }
    }
}
