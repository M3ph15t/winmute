using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using AutoMute.Kern;
using static AutoMute.Kern.Sprachen;

namespace AutoMute.Gui
{
    public partial class ProtokollSeite : Page
    {
        readonly DispatcherTimer _takt = new() { Interval = TimeSpan.FromSeconds(2) };
        DateTime _stand;
        long _laenge = -1;

        public ProtokollSeite()
        {
            InitializeComponent();
            _takt.Tick += (_, _) => Laden(false);
            Loaded += (_, _) => { Laden(true); _takt.Start(); };
            Unloaded += (_, _) => _takt.Stop();
        }

        void Laden(bool erzwingen)
        {
            try
            {
                var f = new FileInfo(Pfade.Protokoll);
                if (!f.Exists) { Text.Text = T("(noch kein Protokoll)"); return; }
                if (!erzwingen && f.LastWriteTimeUtc == _stand && f.Length == _laenge) return;
                _stand = f.LastWriteTimeUtc; _laenge = f.Length;
                string inhalt;
                using (var s = new FileStream(f.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var r = new StreamReader(s, Encoding.UTF8))
                    inhalt = r.ReadToEnd();
                var zeilen = inhalt.Split('\n').Select(z => z.TrimEnd('\r')).Where(z => z.Length > 0).Reverse().Take(2000);
                Text.Text = string.Join(Environment.NewLine, zeilen);
                Text.ScrollToHome();
            }
            catch (Exception ex) { Text.Text = T("Protokoll nicht lesbar: ") + ex.Message; }
        }

        void Aktualisieren_Click(object sender, RoutedEventArgs e) => Laden(true);

        void Ordner_Click(object sender, RoutedEventArgs e)
        {
            try { Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{Pfade.Protokoll}\"") { UseShellExecute = false }); }
            catch { }
        }
    }
}
