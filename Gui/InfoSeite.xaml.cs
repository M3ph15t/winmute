using System;
using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using AutoMute.Kern;
using Wpf.Ui.Controls;

namespace AutoMute.Gui
{
    public partial class InfoSeite : Page
    {
        readonly DispatcherTimer _takt = new() { Interval = TimeSpan.FromSeconds(2) };

        public InfoSeite()
        {
            InitializeComponent();
            ProgrammPfad.Text = GuiZustand.ExePfad;
            RegelPfad.Text = Pfade.Regeln;
            LogPfad.Text = Pfade.Protokoll;
            var v = Assembly.GetExecutingAssembly().GetName().Version;
            Version.Text = $"AutoMute {v?.ToString(3)} · .NET {Environment.Version} · Oberfläche: WPF-UI (MIT-Lizenz)";
            _takt.Tick += (_, _) => Status();
            Loaded += (_, _) => { Status(); _takt.Start(); };
            Unloaded += (_, _) => _takt.Stop();
        }

        void Status()
        {
            bool l = Waechter.Laeuft();
            DienstTitel.Text = l ? "Läuft" : "Läuft nicht";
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
