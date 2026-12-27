using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Wpf.Ui.Abstractions;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace AutoMute.Gui
{
    public partial class HauptFenster : FluentWindow
    {
        public HauptFenster(string startseite = null)
        {
            InitializeComponent();
            GuiZustand.DialogHost = Dialoge;
            Navigation.SetPageProviderService(new SeitenAnbieter());
            // Die NavigationView legt um jede Seite einen eigenen DynamicScrollViewer. Unsere Seiten scrollen selbst;
            // verschachtelt gibt der äußere unendliche Höhe vor, der innere kann nie scrollen, schluckt aber das Mausrad.
            Navigation.Navigated += (_, _) => Dispatcher.BeginInvoke(AeusseresScrollenAus, DispatcherPriority.Loaded);
            Loaded += (_, _) =>
            {
                SystemThemeWatcher.Watch(this, WindowBackdropType.Mica, true);
                Navigation.Navigate((startseite ?? "").ToLowerInvariant() switch
                {
                    "geraete" or "geraetealle" => typeof(GeraeteSeite),
                    "protokoll" => typeof(ProtokollSeite),
                    "kopfhoerer" or "kopfhoereralle" => typeof(KopfhoererSeite),
                    "info" => typeof(InfoSeite),
                    _ => typeof(RegelnSeite),
                });
                // Für Bildschirmfotos/Tests: Editor der letzten Regel öffnen (Ergebnis wird verworfen)
                if (startseite != null && startseite.StartsWith("RegelAnsehen", StringComparison.OrdinalIgnoreCase) && GuiZustand.Konfiguration.Regeln.Count > 0)
                    Dispatcher.BeginInvoke(() =>
                    {
                        var f = new RegelFenster(GuiZustand.Konfiguration.Regeln[^1].Kopie(), neu: false) { Owner = this };
                        if (startseite.EndsWith("Unten", StringComparison.OrdinalIgnoreCase)) f.ContentRendered += (_, _) => f.Scroller.ScrollToEnd();
                        f.ShowDialog();
                    }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            };
        }

        /// <summary>Ersetzt das Fenster durch ein neues auf dieser Seite (nach einem Sprachwechsel).</summary>
        public void NeuAufbauen(string seite)
        {
            var neu = new HauptFenster(seite) { WindowStartupLocation = WindowStartupLocation.Manual };
            var r = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
            neu.Left = r.Left; neu.Top = r.Top; neu.Width = r.Width; neu.Height = r.Height;
            neu.WindowState = WindowState;
            Application.Current.MainWindow = neu;
            neu.Show();
            Close();
        }

        void AeusseresScrollenAus()
        {
            foreach (var p in Nachfahren<NavigationViewContentPresenter>(Navigation))
                if (p.IsDynamicScrollViewerEnabled) p.SetCurrentValue(NavigationViewContentPresenter.IsDynamicScrollViewerEnabledProperty, false);
        }

        static IEnumerable<T> Nachfahren<T>(DependencyObject wurzel) where T : DependencyObject
        {
            int n = VisualTreeHelper.GetChildrenCount(wurzel);
            for (int i = 0; i < n; i++)
            {
                var k = VisualTreeHelper.GetChild(wurzel, i);
                if (k is T t) yield return t;
                foreach (var x in Nachfahren<T>(k)) yield return x;
            }
        }

        /// <summary>Jede Seite wird einmal erzeugt und wiederverwendet.</summary>
        sealed class SeitenAnbieter : INavigationViewPageProvider
        {
            readonly Dictionary<Type, object> _seiten = new();
            public object GetPage(Type t)
            {
                if (!_seiten.TryGetValue(t, out var s)) _seiten[t] = s = Activator.CreateInstance(t);
                return s;
            }
        }
    }
}
