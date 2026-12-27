using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using AutoMute.Kern;
using Wpf.Ui.Controls;
using static AutoMute.Kern.Sprachen;

namespace AutoMute.Gui
{
    public partial class RegelFenster : FluentWindow
    {
        public Regel Regel { get; }

        public RegelFenster(Regel regel, bool neu)
        {
            GuiZustand.GeraeteNamenAktualisieren();
            Regel = regel;
            InitializeComponent();
            DataContext = regel;
            Title = neu ? T("Neue Regel") : T("Regel bearbeiten");
            Titelleiste.Title = Title;

            // Zusammenfassung bei jeder Änderung neu berechnen
            regel.PropertyChanged += Geaendert;
            foreach (var liste in new INotifyCollectionChanged[] { regel.Ausloeser, regel.Bedingungen, regel.Aktionen })
                liste.CollectionChanged += (_, e) =>
                {
                    if (e.NewItems != null) foreach (INotifyPropertyChanged x in e.NewItems) x.PropertyChanged += Geaendert;
                    regel.ZusammenfassungAktualisieren();
                };
            foreach (INotifyPropertyChanged x in regel.Ausloeser.Cast<INotifyPropertyChanged>()
                         .Concat(regel.Bedingungen).Concat(regel.Aktionen))
                x.PropertyChanged += Geaendert;

            Loaded += (_, _) => { if (neu) { NameFeld.Focus(); NameFeld.SelectAll(); } };
        }

        void Geaendert(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName != nameof(Kern.Regel.Zusammenfassung)) Regel.ZusammenfassungAktualisieren();
        }

        static T Von<T>(object sender) where T : class => (sender as FrameworkElement)?.DataContext as T;

        void AusloeserNeu_Click(object s, RoutedEventArgs e) => Regel.Ausloeser.Add(new Ausloeser { Typ = AusloeserTyp.StandardGeaendert });
        void BedingungNeu_Click(object s, RoutedEventArgs e) => Regel.Bedingungen.Add(new Bedingung { Typ = BedingungTyp.StandardIst, Richtung = Richtung.Wiedergabe });
        void AktionNeu_Click(object s, RoutedEventArgs e) => Regel.Aktionen.Add(new Aktion { Typ = AktionTyp.Stumm, Ziel = Ziel.Alle });

        void AusloeserWeg_Click(object s, RoutedEventArgs e) { if (Von<Ausloeser>(s) is { } x) Regel.Ausloeser.Remove(x); }
        void BedingungWeg_Click(object s, RoutedEventArgs e) { if (Von<Bedingung>(s) is { } x) Regel.Bedingungen.Remove(x); }
        void AktionWeg_Click(object s, RoutedEventArgs e) { if (Von<Aktion>(s) is { } x) Regel.Aktionen.Remove(x); }

        List<string> Pruefen()
        {
            var f = new List<string>();
            if (string.IsNullOrWhiteSpace(Regel.Name)) f.Add(T("Die Regel braucht einen Namen."));
            if (Regel.Ausloeser.Count == 0) f.Add(T("Mindestens ein Auslöser ist nötig."));
            if (Regel.Aktionen.Count == 0) f.Add(T("Mindestens eine Aktion ist nötig."));
            foreach (var b in Regel.Bedingungen)
            {
                if (b.ZeigeGeraet && string.IsNullOrWhiteSpace(b.Geraet)) f.Add(T("Bedingung „{0}“: Gerätename fehlt.", Texte.Von(Texte.Bedingungen, b.Typ)));
                if (b.ZeigeProgramm && string.IsNullOrWhiteSpace(b.Programm)) f.Add(T("Bedingung „{0}“: Programmname fehlt.", Texte.Von(Texte.Bedingungen, b.Typ)));
                if (b.ZeigeZeit && (!Regelwerk.Uhrzeit(b.Von, out _) || !Regelwerk.Uhrzeit(b.Bis, out _))) f.Add(T("Uhrzeit bitte als HH:MM angeben, z. B. 22:00."));
            }
            foreach (var a in Regel.Aktionen)
            {
                if (a.ZeigeGeraet && string.IsNullOrWhiteSpace(a.Geraet)) f.Add(T("Aktion „Gerät mit Namen“: Gerätename fehlt."));
                if (a.Typ == AktionTyp.Lautstaerke && (a.Wert < 0 || a.Wert > 100)) f.Add(T("Lautstärke muss zwischen 0 und 100 % liegen."));
            }
            return f.Distinct().ToList();
        }

        void Speichern_Click(object sender, RoutedEventArgs e)
        {
            var fehler = Pruefen();
            if (fehler.Count > 0)
            {
                Fehler.Title = T("Noch nicht vollständig");
                Fehler.Message = string.Join(" ", fehler);
                Fehler.IsOpen = true;
                return;
            }
            Regel.Name = Regel.Name.Trim();
            DialogResult = true;
        }

        void Abbrechen_Click(object sender, RoutedEventArgs e) => DialogResult = false;
    }
}
