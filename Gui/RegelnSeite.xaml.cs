using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using AutoMute.Kern;
using Wpf.Ui.Controls;

namespace AutoMute.Gui
{
    public partial class RegelnSeite : Page
    {
        readonly DispatcherTimer _dienstTakt = new() { Interval = TimeSpan.FromSeconds(3) };

        public RegelnSeite()
        {
            InitializeComponent();
            Loaded += (_, _) => { Neuzeichnen(); DienstStatus(); _dienstTakt.Start(); };
            Unloaded += (_, _) => _dienstTakt.Stop();
            _dienstTakt.Tick += (_, _) => DienstStatus();
        }

        static Konfiguration K => GuiZustand.Konfiguration;

        void Neuzeichnen()
        {
            foreach (var r in K.Regeln) r.ZusammenfassungAktualisieren();
            Liste.ItemsSource = null;
            Liste.ItemsSource = K.Regeln.ToList();
            LeerHinweis.Visibility = K.Regeln.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (GuiZustand.Ladefehler != null)
            {
                FehlerHinweis.Title = "regeln.json war nicht lesbar";
                FehlerHinweis.Message = GuiZustand.Ladefehler + " – Angezeigt werden die Standardregeln; die defekte Datei liegt als regeln.json.defekt daneben. Beim nächsten Speichern wird sie ersetzt.";
                FehlerHinweis.IsOpen = true;
            }
        }

        void DienstStatus()
        {
            bool laeuft = Waechter.Laeuft();
            DienstHinweis.Severity = laeuft ? InfoBarSeverity.Success : InfoBarSeverity.Warning;
            DienstHinweis.Title = laeuft ? "Hintergrunddienst läuft" : "Hintergrunddienst läuft nicht";
            DienstHinweis.Message = laeuft
                ? "Sperren, Standby und Gerätewechsel werden überwacht."
                : "Ohne Dienst greifen nur Regeln mit dem Auslöser „Aufruf von außen“ (Aufgabenplanung).";
            DienstHinweis.IsOpen = true;
            DienstStartenKnopf.Visibility = laeuft ? Visibility.Collapsed : Visibility.Visible;
        }

        bool Speichern()
        {
            try { GuiZustand.Speichern(); FehlerHinweis.IsOpen = false; return true; }
            catch (Exception ex)
            {
                FehlerHinweis.Title = "Speichern fehlgeschlagen";
                FehlerHinweis.Message = ex.Message;
                FehlerHinweis.IsOpen = true;
                return false;
            }
        }

        static Regel RegelVon(object sender) => (sender as FrameworkElement)?.DataContext as Regel;

        void Bearbeiten(Regel r)
        {
            int i = K.Regeln.IndexOf(r);
            var f = new RegelFenster(r.Kopie(), neu: false) { Owner = Window.GetWindow(this) };
            if (f.ShowDialog() == true && i >= 0)
            {
                K.Regeln[i] = f.Regel;
                Speichern();
                Neuzeichnen();
            }
        }

        void Neu_Click(object sender, RoutedEventArgs e)
        {
            var r = new Regel { Name = "Neue Regel" };
            r.Ausloeser.Add(new Ausloeser { Typ = AusloeserTyp.StandardGeaendert });
            r.Aktionen.Add(new Aktion { Typ = AktionTyp.Stumm, Ziel = Ziel.Alle });
            var f = new RegelFenster(r, neu: true) { Owner = Window.GetWindow(this) };
            if (f.ShowDialog() == true)
            {
                K.Regeln.Add(f.Regel);
                Speichern();
                Neuzeichnen();
            }
        }

        void Bearbeiten_Click(object sender, RoutedEventArgs e) { var r = RegelVon(sender); if (r != null) Bearbeiten(r); }

        void Karte_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2 && RegelVon(sender) is Regel r) { e.Handled = true; Bearbeiten(r); }
        }

        void Aktiv_Click(object sender, RoutedEventArgs e) => Speichern();

        void Duplizieren_Click(object sender, RoutedEventArgs e)
        {
            var r = RegelVon(sender); if (r == null) return;
            var k = r.Kopie(); k.Name = r.Name + " (Kopie)";
            K.Regeln.Insert(K.Regeln.IndexOf(r) + 1, k);
            Speichern(); Neuzeichnen();
        }

        void Verschieben(object sender, int richtung)
        {
            var r = RegelVon(sender); if (r == null) return;
            int i = K.Regeln.IndexOf(r), j = i + richtung;
            if (i < 0 || j < 0 || j >= K.Regeln.Count) return;
            K.Regeln.RemoveAt(i); K.Regeln.Insert(j, r);
            Speichern(); Neuzeichnen();
        }

        void Hoch_Click(object sender, RoutedEventArgs e) => Verschieben(sender, -1);
        void Runter_Click(object sender, RoutedEventArgs e) => Verschieben(sender, +1);

        async void Loeschen_Click(object sender, RoutedEventArgs e)
        {
            var r = RegelVon(sender); if (r == null) return;
            if (!await GuiZustand.Bestaetigen("Regel löschen?", $"„{r.Name}“ wird endgültig gelöscht.", "Löschen")) return;
            K.Regeln.Remove(r);
            Speichern(); Neuzeichnen();
        }

        async void Standard_Click(object sender, RoutedEventArgs e)
        {
            if (!await GuiZustand.Bestaetigen("Standardregeln wiederherstellen?",
                "Alle Regeln werden durch die zwei Standardregeln ersetzt („Sperren und Standby“ und „Audiogerät wechselt“, beide: alles stummschalten).",
                "Ersetzen")) return;
            K.Regeln.Clear();
            K.Regeln.AddRange(Konfiguration.Standard().Regeln);
            Speichern(); Neuzeichnen();
        }

        void Ausfuehren_Click(object sender, RoutedEventArgs e)
        {
            var r = RegelVon(sender); if (r == null) return;
            try
            {
                var werk = new Regelwerk(new Audio(), new EchterSystemZustand());
                var ereignis = new Ereignis { Typ = AusloeserTyp.Aufruf, Text = "Test aus der Oberfläche" };
                bool erfuellt = werk.BedingungenErfuellt(r, ereignis, out string grund);
                string bericht = werk.FuehreAus(r, ereignis);
                Protokoll.Schreibe($"{r.Name}: Test aus der Oberfläche -> {bericht}");
                ErgebnisHinweis.Severity = InfoBarSeverity.Informational;
                ErgebnisHinweis.Title = $"„{r.Name}“ ausgeführt";
                ErgebnisHinweis.Message = bericht + (r.Bedingungen.Count == 0 ? "" : erfuellt
                    ? " · Die Bedingungen wären gerade erfüllt."
                    : $" · Hinweis: Im Ernstfall würde die Regel gerade nicht greifen ({grund}).");
                ErgebnisHinweis.IsOpen = true;
            }
            catch (Exception ex)
            {
                ErgebnisHinweis.Severity = InfoBarSeverity.Error;
                ErgebnisHinweis.Title = "Ausführen fehlgeschlagen";
                ErgebnisHinweis.Message = ex.Message;
                ErgebnisHinweis.IsOpen = true;
            }
        }

        void DienstStarten_Click(object sender, RoutedEventArgs e)
        {
            GuiZustand.DienstStarten();
            DienstStatus();
        }
    }
}
