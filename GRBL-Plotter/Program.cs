/*  GRBL-Plotter. Another GCode sender for GRBL.
    This file is part of the GRBL-Plotter application.
   
    Copyright (C) 2015-2020 Sven Hasemann contact: svenhb@web.de

    This program is free software: you can redistribute it and/or modify
    it under the terms of the GNU General Public License as published by
    the Free Software Foundation, either version 3 of the License, or
    (at your option) any later version.

    This program is distributed in the hope that it will be useful,
    but WITHOUT ANY WARRANTY; without even the implied warranty of
    MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
    GNU General Public License for more details.

    You should have received a copy of the GNU General Public License
    along with this program.  If not, see <http://www.gnu.org/licenses/>.
*/

// 2018-09-19 Avoid starting prog twice

using System;
using System.Threading;
using System.Windows.Forms;

namespace GrblPlotter
{
    static class Program
    {
        /// <summary>
        /// Der Haupteinstiegspunkt für die Anwendung.
        /// </summary>
        [STAThread]
        static void Main()
        {
            // Import motorunun ayarlari Properties.Settings'ten okumasini saglayan
            // sinir katmani. Motor artik Properties.Settings'i dogrudan tanimiyor.
            ImportSettingsProvider.Install();

            // Seri katman icin ayni sinir - farki, burada anlik goruntu degil canli
            // okuma var: bir baglanti saatlerce acik kaliyor.
            SerialSettingsProvider.Install();

            // Cihaz modeli Core'a tasindi; bu iki kanca modelin uygulamaya
            // uzanmasi gereken tek iki noktayi karsiliyor.
            DeviceProfile.SelectionChangedByName = tab =>
                UserControls.MyControl.NotifyDeviceTabChanged(tab);
            DeviceProfile.BeforeApplyDeviceOptions = () =>
            {
                if (!UserControls.MyControl.ProcessAutomationRunning)
                    LoadProperties.Off();
            };

            // Motorun uygulamadan aldigi servisler (bkz. AppHost).
            AppHost.Version         = MyApplication.GetVersion;
            AppHost.Localize        = Localization.GetString;
            AppHost.ReportException = EventCollector.StoreException;
            AppHost.DataFolder      = () => Datapath.Data;
            AppHost.LogFolder       = () => Datapath.LogFiles;
            AppHost.ResolvePath     = Datapath.MakeAbsolutePath;
            AppHost.ReportStreamingEvent = EventCollector.SetStreaming;
            AppHost.GuiVariable = key => GuiVariables.variable.ContainsKey(key) ? GuiVariables.variable[key] : (double?)null;
            AppHost.ToolsFolder        = () => Datapath.Tools;
            AppHost.SchemasFolder      = () => Datapath.Schemas;
            AppHost.FontsFolder        = () => Datapath.Fonts;
            AppHost.CanReversePaths = () => !VisuGCode.ContainsG2G3Command() && !VisuGCode.ContainsG91Command() && !VisuGCode.ContainsTangential();
            AppHost.LoadedCodeHasArcs = () => VisuGCode.ContainsG2G3Command();
            AppHost.LoadedCodePath = (points, step) => VisuGCode.GetPathCordinates(points, step);
            AppHost.ColorPaletteFolder = () => Datapath.ColorPalette;
            AppHost.PersistSettings     = () => { ImportSettingsProvider.WriteBack(); Properties.Settings.Default.Save(); };
            AppHost.MachinePositionXY = () => new System.Windows.Point(Grbl.posWork.X, Grbl.posWork.Y);
            AppHost.MachineHasAxisA   = () => Grbl.axisA;
            AppHost.ConfigureVisualizerLogging = (en, det, coord) =>
            { VisuGCode.logEnable = en; VisuGCode.logDetailed = det; VisuGCode.logCoordinates = coord; };
            AppHost.ReportDimension = dim => VisuGCode.xyzSize.AddDimensionXY(dim);
            AppHost.PublishSvgToClipboard = bytes =>
            {
                using (var ms = new System.IO.MemoryStream(bytes))
                { System.Windows.Clipboard.SetData("image/svg+xml", ms); }
            };

            // Motor artik MessageBox'i tanimiyor; bildirimleri buraya yonlendiriyor.
            // Davranis eskisiyle birebir: baslik yoksa duz kutu, varsa ikonlu hali.
            ImportNotifier.Sink = (text, title) =>
            {
                if (MainForm.TryShowModernWebNotice(
                    string.IsNullOrEmpty(title) ? "İçe Aktarma Bilgisi" : title,
                    text ?? "",
                    string.IsNullOrEmpty(title) ? "info" : "error"))
                {
                    return;
                }

                if (string.IsNullOrEmpty(title))
                    MessageBox.Show(text);
                else
                    MessageBox.Show(text, title, MessageBoxButtons.OK, MessageBoxIcon.Error,
                        MessageBoxDefaultButton.Button1, MessageBoxOptions.DefaultDesktopOnly);
            };

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            //      bool newInstance;
            using (var mutex = new Mutex(true, "Deine_Anwendung", out bool newInstance))
            {
                if (newInstance)
                    Application.Run(new MainForm());
            }
            //Application.Run(new MainForm());
        }
    }
}
