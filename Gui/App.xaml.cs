using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using AutoMute.Kern;
using Microsoft.Win32;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;
using static AutoMute.Kern.Sprachen;

namespace AutoMute.Gui
{
    public partial class App : Application
    {
        public static int Starten(string startseite = null, bool beispiel = false)
        {
            if (beispiel) Gui.Beispiel.Einrichten();
            // Testmodus (AUTOMUTE_DATEN gesetzt) mit eigener Sperre, damit eine offene echte Oberfläche nicht stört
            string sperre = string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("AUTOMUTE_DATEN"))
                ? @"Local\AutoMuteEinstellungen" : @"Local\AutoMuteEinstellungenTest";
            using var einzel = new Mutex(true, sperre, out bool neu);
            if (!neu) { VorhandenesFensterZeigen(); return 0; }

            var app = new App();
            app.InitializeComponent();
            ApplicationThemeManager.Apply(SystemIstDunkel() ? ApplicationTheme.Dark : ApplicationTheme.Light, WindowBackdropType.Mica, true);
            GuiZustand.Laden();
            Einstellen(GuiZustand.Konfiguration.Sprache);
            return app.Run(new HauptFenster(startseite));
        }

        static bool SystemIstDunkel()
        {
            try
            {
                using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
                return k?.GetValue("AppsUseLightTheme") is int v && v == 0;
            }
            catch { return true; }
        }

        static void VorhandenesFensterZeigen()
        {
            using var ich = Process.GetCurrentProcess();
            foreach (var p in Process.GetProcessesByName(ich.ProcessName))
            {
                using (p)
                {
                    if (p.Id == ich.Id || p.MainWindowHandle == IntPtr.Zero) continue;
                    ShowWindow(p.MainWindowHandle, 9 /* SW_RESTORE */);
                    SetForegroundWindow(p.MainWindowHandle);
                    return;
                }
            }
        }

        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    }

    /// <summary>Gemeinsamer Zustand der Oberfläche.</summary>
    public static class GuiZustand
    {
        public static Konfiguration Konfiguration { get; private set; } = new();
        public static string Ladefehler { get; private set; }
        public static ContentDialogHost DialogHost { get; set; }
        public static List<string> GeraeteNamen { get; private set; } = new();

        public static void Laden()
        {
            try { Konfiguration = Konfiguration.Laden(Pfade.Regeln); Ladefehler = null; }
            catch (Exception ex)
            {
                Ladefehler = ex.Message;
                try { File.Copy(Pfade.Regeln, Pfade.Regeln + ".defekt", true); } catch { }
                Konfiguration = Konfiguration.Standard();
            }
        }

        public static void Speichern()
        {
            Konfiguration.Speichern(Pfade.Regeln);
            Ladefehler = null;
        }

        public static void GeraeteNamenAktualisieren()
        {
            try
            {
                GeraeteNamen = NeuesAudio().Geraete(false).Select(g => g.Name)
                    .Where(n => !string.IsNullOrWhiteSpace(n)).Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase).ToList();
            }
            catch { }
        }

        public static async Task<bool> Bestaetigen(string titel, string text, string ja)
        {
            var d = new ContentDialog(DialogHost)
            {
                Title = titel,
                Content = text,
                PrimaryButtonText = ja,
                CloseButtonText = T("Abbrechen"),
                DefaultButton = ContentDialogButton.Close,
            };
            return await d.ShowAsync() == ContentDialogResult.Primary;
        }

        // ----- Audiogeräte: echte oder (--beispiel) erfundene -----

        public static IAudioZugriff NeuesAudio() => Beispiel.An ? Beispiel.Audio : new Audio();

        /// <summary>Schaltet wie von Hand (zählt als Einstellung des Benutzers).</summary>
        public static bool SetzeStummVonHand(string id, bool stumm) =>
            Beispiel.An ? Beispiel.Audio.SetzeStumm(id, stumm) : new Audio().SetzeStumm(id, stumm, vonHand: true);

        // ----- Hintergrunddienst -----

        public static bool DienstLaeuft() => Beispiel.An ? Beispiel.DienstLaeuft : Waechter.Laeuft();

        public static string ExePfad => Environment.ProcessPath;

        public static bool DienstStarten()
        {
            if (Beispiel.An) return Beispiel.DienstLaeuft = true;
            try
            {
                var psi = new ProcessStartInfo("schtasks.exe", @"/run /tn ""\AutoMute\Watcher""") { CreateNoWindow = true, UseShellExecute = false };
                using var p = Process.Start(psi);
                p.WaitForExit(5000);
                if (p.ExitCode == 0 && WarteAuf(true)) return true;
            }
            catch { }
            try { Process.Start(new ProcessStartInfo(ExePfad, "--watch") { UseShellExecute = false }); return WarteAuf(true); }
            catch { return false; }
        }

        public static bool DienstBeenden()
        {
            if (Beispiel.An) { Beispiel.DienstLaeuft = false; return true; }
            return Waechter.BeendenAnfordern() && WarteAuf(false);
        }

        static bool WarteAuf(bool laufen)
        {
            for (int i = 0; i < 30; i++)
            {
                if (Waechter.Laeuft() == laufen) return true;
                Thread.Sleep(100);
            }
            return Waechter.Laeuft() == laufen;
        }
    }
}
