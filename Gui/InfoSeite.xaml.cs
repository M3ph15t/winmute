using System;
using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using AutoMute.Kern;
using Wpf.Ui.Controls;
using static AutoMute.Kern.Sprachen;

namespace AutoMute.Gui
{
    public partial class InfoSeite : Page
    {
        readonly DispatcherTimer _takt = new() { Interval = TimeSpan.FromSeconds(2) };

        public InfoSeite()
        {
            InitializeComponent();
            ProgrammPfad.Text = Beispiel.An ? Beispiel.Pfad("AutoMute.exe") : GuiZustand.ExePfad;
            RegelPfad.Text = Beispiel.An ? Beispiel.Pfad("regeln.json") : Pfade.Regeln;
            LogPfad.Text = Beispiel.An ? Beispiel.Pfad("automute.log") : Pfade.Protokoll;
            SprachWahl.ItemsSource = new[] { new Auswahl(Auto, T("Automatisch (wie Windows)")), new Auswahl("de", "Deutsch"), new Auswahl("en", "English") };
            SprachWahl.SelectedValue = Normiert(Erzwungen ?? GuiZustand.Konfiguration.Sprache);
            SprachWahl.SelectionChanged += Sprache_Changed;
            var v = Assembly.GetExecutingAssembly().GetName().Version;
            Version.Text = T("AutoMute {0} · .NET {1} · Oberfläche: WPF-UI (MIT-Lizenz)", v?.ToString(3), Environment.Version);
            _takt.Tick += (_, _) => Status();
            Loaded += (_, _) => { Status(); _takt.Start(); };
            Unloaded += (_, _) => _takt.Stop();
        }

        void Sprache_Changed(object sender, SelectionChangedEventArgs e)
        {
            string vorher = GuiZustand.Konfiguration.Sprache;
            GuiZustand.Konfiguration.Sprache = (string)SprachWahl.SelectedValue;
            try { GuiZustand.Speichern(); }
            catch (Exception ex)
            {
                GuiZustand.Konfiguration.Sprache = vorher;
                SprachFehler.Title = T("Speichern fehlgeschlagen"); SprachFehler.Message = ex.Message; SprachFehler.IsOpen = true;
                return;
            }
            Erzwungen = null; // die Wahl von Hand geht dem Startschalter vor
            Einstellen(GuiZustand.Konfiguration.Sprache);
            // Fenster neu aufbauen – erst, wenn die Auswahlliste zugeklappt ist
            Dispatcher.BeginInvoke(() => (Window.GetWindow(this) as HauptFenster)?.NeuAufbauen("Info"), DispatcherPriority.Background);
        }

        void Status()
        {
            bool l = GuiZustand.DienstLaeuft();
            DienstTitel.Text = l ? T("Läuft") : T("Läuft nicht");
            DienstSymbol.Symbol = l ? SymbolRegular.CheckmarkCircle24 : SymbolRegular.ErrorCircle24;
            StartKnopf.Visibility = l ? Visibility.Collapsed : Visibility.Visible;
            NeuKnopf.Visibility = StoppKnopf.Visibility = l ? Visibility.Visible : Visibility.Collapsed;
        }

        void Starten_Click(object sender, RoutedEventArgs e) { GuiZustand.DienstStarten(); Status(); }
        void Beenden_Click(object sender, RoutedEventArgs e) { GuiZustand.DienstBeenden(); Status(); }
        void Neustart_Click(object sender, RoutedEventArgs e) { GuiZustand.DienstBeenden(); GuiZustand.DienstStarten(); Status(); }

        void RegelnOeffnen_Click(object sender, RoutedEventArgs e)
        {
            try { Process.Start(new ProcessStartInfo("notepad.exe", $"\"{Pfade.Regeln}\"") { UseShellExecute = false }); } catch { }
        }

        void Ordner_Click(object sender, RoutedEventArgs e)
        {
            try { Process.Start(new ProcessStartInfo("explorer.exe", $"\"{Pfade.Ordner}\"") { UseShellExecute = false }); } catch { }
        }
    }
}
