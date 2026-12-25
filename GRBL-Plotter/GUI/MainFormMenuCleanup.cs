/*  Faz G & WebUI Tam Donusum — Modern "Araclar & Islemler", GRBL Donanim Ayarlari,
 *  Seri Komut Konsolu, 2D Kanvas Sag-Tik Menusu ve WebUI Bildirim Pencereleri.
 *
 *  Modern operator kiplerinde eski WinForms ust MenuStrip, alt StatusStrip,
 *  GrblSetupForm, "COM CNC" konsol penceresi, kanvas ContextMenuStrip ve MessageBox
 *  pencereleri tamamen WebUI karsiliklariyla degistirilir.
 */

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace GrblPlotter
{
    public partial class MainForm : Form
    {
        private WebUI.WebPanelForm _webtools_form;
        private WebUI.ToolDefaultsBridge _webtooldefaults_bridge;
        private WebUI.WebPanelForm _webtooldefaults_form;
        private WebUI.SchemaQrBridge _webqr_bridge;
        private WebUI.WebPanelForm _webqr_form;
        private WebUI.GrblSettingsBridge _webgrbl_bridge;
        private WebUI.WebPanelForm _webgrbl_form;
        private WebUI.ConsoleBridge _webconsole_bridge;
        private WebUI.WebPanelForm _webconsole_form;
        private Form _webcanvasmenu_form;
        private ToolStripMenuItem returnToOperatorMenuItem;

        // Klavye ok tuslari + Shift ile surekli jog (2D kanvas odaktayken)
        private readonly HashSet<Keys> _kbJogKeys = new HashSet<Keys>();
        private Timer _kbJogTimer;
        private bool _kbJogActive;
        private bool _kbJogBoost;

        private void InstallOperatorMenuCleanup()
        {
            returnToOperatorMenuItem = new ToolStripMenuItem("← Modern Şema Arayüzüne Dön")
            {
                Font = new Font(menuStrip1.Font, FontStyle.Bold)
            };
            returnToOperatorMenuItem.Click += (s, e) =>
            {
                SaveClassicModePreference(false);
                ApplyMode(UiMode.Schemas);
            };
            menuStrip1.Items.Insert(0, returnToOperatorMenuItem);
        }

        private void UpdateMenuVisibilityForMode(UiMode mode)
        {
            bool isClassic = mode == UiMode.All;
            if (returnToOperatorMenuItem != null)
                returnToOperatorMenuItem.Visible = isClassic;
        }

        /* ---------------- 1. ARACLAR & ISLEMLER BASLATICISI ---------------- */
        internal void FormOpenWebTools()
        {
            if (_webtools_form == null)
            {
                _webtools_form = new WebUI.WebPanelForm("Araçlar & İşlemler", "tools/index.html", new Size(640, 560), new Size(520, 420));
                _webtools_form.FormClosed += (s, a) => _webtools_form = null;
                _webtools_form.MessageReceived += (s, json) =>
                {
                    string reply = HandleWebToolsMessage(json);
                    if (reply != null) _webtools_form?.Post(reply);
                };
                _webtools_form.Show(this);
            }
            else
            {
                _webtools_form.Visible = true;
                _webtools_form.WindowState = FormWindowState.Normal;
                _webtools_form.BringToFront();
            }
        }

        private string HandleWebToolsMessage(string json)
        {
            var js = new JavaScriptSerializer();
            Dictionary<string, object> msg;
            try { msg = js.Deserialize<Dictionary<string, object>>(json); }
            catch { return null; }

            if (msg == null || !msg.TryGetValue("type", out object typeObj))
                return null;

            string type = Convert.ToString(typeObj, CultureInfo.InvariantCulture);
            if (type == "load")
            {
                return js.Serialize(BuildToolsState());
            }
            if (type == "close")
            {
                _webtools_form?.Close();
                return null;
            }
            if (type == "run")
            {
                msg.TryGetValue("cmd", out object cmdObj);
                string cmd = Convert.ToString(cmdObj, CultureInfo.InvariantCulture);
                _webtools_form?.Close();
                BeginInvoke((MethodInvoker)(() => ExecuteWebToolCommand(cmd)));
            }
            return null;
        }

        private static Dictionary<string, object> BuildToolsState()
        {
            var alarms = new List<Dictionary<string, object>>();
            for (int a = 1; a <= 9; a++)
            {
                string key = a.ToString(CultureInfo.InvariantCulture);
                string desc = Grbl.GetAlarmDescription(key);
                if (!string.IsNullOrWhiteSpace(desc))
                    alarms.Add(new Dictionary<string, object> { { "code", "ALARM:" + key }, { "desc", desc } });
            }

            var errors = new List<Dictionary<string, object>>();
            foreach (int code in new[] { 1, 2, 8, 9, 15, 20, 22, 24, 33 })
            {
                string key = code.ToString(CultureInfo.InvariantCulture);
                string desc = Grbl.GetErrorDescription(key);
                if (!string.IsNullOrWhiteSpace(desc))
                    errors.Add(new Dictionary<string, object> { { "code", "error:" + key }, { "desc", desc } });
            }

            return new Dictionary<string, object>
            {
                { "type", "state" },
                { "alarms", alarms },
                { "errors", errors }
            };
        }

        private void ExecuteWebToolCommand(string cmd)
        {
            switch (cmd)
            {
                case "genText":
                    EnsureCanvasModeForGenerator();
                    FormOpenWebText(this, EventArgs.Empty);
                    break;
                case "genBarcode":
                    EnsureCanvasModeForGenerator();
                    FormOpenWebBarcode(this, EventArgs.Empty);
                    break;
                case "genShape":
                    EnsureCanvasModeForGenerator();
                    FormOpenWebShape(this, EventArgs.Empty);
                    break;
                case "genImage":
                    EnsureCanvasModeForGenerator();
                    FormOpenWebImage(this, EventArgs.Empty);
                    break;
                case "newSchema":
                    OpenNewSchemaInEditor();
                    break;
                case "saveGcode":
                    BtnSaveFile_Click(this, EventArgs.Empty);
                    break;
                case "openQrSchema":
                    FormOpenWebSchemaQr("scan", null);
                    break;
                case "importZip":
                    ImportSchemasFromZipDialog();
                    break;
                case "exportAllZip":
                    ExportAllSchemasToZipDialog();
                    break;
                case "openConnect":
                    FormOpenWebConnect(null);
                    break;
                case "openCamera":
                    CameraToolStripMenuItem_Click(this, EventArgs.Empty);
                    break;
                case "openCoords":
                    FormOpenWebCoords(this, EventArgs.Empty);
                    break;
                case "openToolDefaults":
                    FormOpenWebToolDefaults();
                    break;
                case "openWebSettings":
                    FormOpenWebSettings(this, EventArgs.Empty);
                    break;
                case "openGrblSetup":
                    FormOpenWebGrblSettings();
                    break;
                case "openSerialConsole":
                    FormOpenWebConsole();
                    break;
                case "openLogs":
                    try { Process.Start(Datapath.LogFiles); } catch { }
                    break;
            }
        }

        internal static string GetToolDefaultsFilePath()
        {
            return Path.Combine(Datapath.Data, "tool-defaults.json");
        }

        internal void FormOpenWebToolDefaults()
        {
            if (_webtooldefaults_bridge == null)
            {
                _webtooldefaults_bridge = new WebUI.ToolDefaultsBridge(GetToolDefaultsFilePath());
                _webtooldefaults_bridge.StateChanged += (s, payload) => _webtooldefaults_form?.Post(payload);
                _webtooldefaults_bridge.DefaultsUpdated += (s, e) => editorBridge?.PushState();
                _webtooldefaults_bridge.CloseRequested += (s, e) => _webtooldefaults_form?.Close();
            }

            if (_webtooldefaults_form == null)
            {
                _webtooldefaults_form = new WebUI.WebPanelForm(
                    "Alet Varsayılan Ayarları",
                    "tooldefaults/index.html",
                    new Size(860, 620),
                    new Size(560, 440));
                _webtooldefaults_form.FormClosed += (s, a) => _webtooldefaults_form = null;
                _webtooldefaults_form.MessageReceived += (s, json) =>
                {
                    string reply = _webtooldefaults_bridge?.Handle(json);
                    if (reply != null) _webtooldefaults_form?.Post(reply);
                };
                _webtooldefaults_form.Show(this);
            }
            else
            {
                _webtooldefaults_form.Visible = true;
                _webtooldefaults_form.WindowState = FormWindowState.Normal;
                _webtooldefaults_form.BringToFront();
                _webtooldefaults_bridge.PushState();
            }
        }

        internal void FormOpenWebSchemaQr(string tab = "scan", string schemaId = null)
        {
            if (_webqr_bridge == null)
            {
                _webqr_bridge = new WebUI.SchemaQrBridge(schemaStore);
                _webqr_bridge.StateChanged += (s, payload) => _webqr_form?.Post(payload);
                _webqr_bridge.QrImportRequested += (s, qrPayload) => BeginInvoke((Action)(() => ApplySchemaQrPayload(qrPayload)));
                _webqr_bridge.SaveQrPngRequested += (s, pngBytes) => BeginInvoke((Action)(() => SaveQrPngDialog(pngBytes)));
                _webqr_bridge.CloseRequested += (s, e) => _webqr_form?.Close();
            }

            _webqr_bridge.ActiveTab = tab == "export" ? "export" : "scan";
            if (!string.IsNullOrWhiteSpace(schemaId))
                _webqr_bridge.SelectedSchemaId = schemaId;

            if (_webqr_form == null)
            {
                _webqr_form = new WebUI.WebPanelForm(
                    "QR Kod ile Şema Aktarımı",
                    "qr/index.html",
                    new Size(660, 560),
                    new Size(500, 420));
                _webqr_form.FormClosed += (s, a) => _webqr_form = null;
                _webqr_form.MessageReceived += (s, json) =>
                {
                    string reply = _webqr_bridge?.Handle(json);
                    if (reply != null) _webqr_form?.Post(reply);
                };
                _webqr_form.Show(this);
            }
            else
            {
                _webqr_form.Visible = true;
                _webqr_form.WindowState = FormWindowState.Normal;
                _webqr_form.BringToFront();
                _webqr_bridge.PushState();
            }
        }

        private void SaveQrPngDialog(byte[] pngBytes)
        {
            if (pngBytes == null || pngBytes.Length == 0) return;
            using (var sfd = new SaveFileDialog
            {
                Title = "Şema QR Kodunu PNG Olarak Kaydet",
                Filter = "PNG Görsel (*.png)|*.png",
                FileName = (!string.IsNullOrWhiteSpace(_webqr_bridge?.SelectedSchemaId)
                    ? _webqr_bridge.SelectedSchemaId
                    : "sema-qr") + ".png"
            })
            {
                if (sfd.ShowDialog(this) != DialogResult.OK) return;
                File.WriteAllBytes(sfd.FileName, pngBytes);
                ShowWebNotice("QR Kaydedildi", "QR kod görseli kaydedildi:\n" + Path.GetFileName(sfd.FileName), "ok");
            }
        }

        private void ApplySchemaQrPayload(SchemaQrPayload payload)
        {
            if (payload == null) return;

            // 1) Paylasimli .zip paketi varsa dogrudan iceri aktar ve Onizleme'de ac
            if (!string.IsNullOrWhiteSpace(payload.ZipPath) && File.Exists(payload.ZipPath))
            {
                List<JobSchema> imported = schemaStore.ImportZip(payload.ZipPath);
                if (imported.Count > 0)
                {
                    schemaBridge?.PushState();
                    _webqr_form?.Close();
                    OpenSchemaInPreview(imported[0].Id);
                    ShowWebNotice("QR Şema Yüklendi", "'" + imported[0].Name + "' (.zip) içe aktarıldı ve önizlemeye açıldı.", "ok");
                    return;
                }
            }

            // 2) Yerel kutuphanede bu ID zaten varsa dogrudan Onizleme'de ac
            if (!string.IsNullOrWhiteSpace(payload.SchemaId) && schemaStore.Exists(payload.SchemaId))
            {
                _webqr_form?.Close();
                OpenSchemaInPreview(payload.SchemaId);
                if (payload.DefaultCopies > 1 && previewBridge != null)
                {
                    previewBridge.Handle("{\"type\":\"setCopies\",\"copies\":" + payload.DefaultCopies.ToString(CultureInfo.InvariantCulture) + "}");
                    previewBridge.PushState();
                }
                return;
            }

            // 3) Hibrit / Ayar sablonu: yeni sema duzenleyiciyi QR ayar & aletleriyle ac
            OpenNewSchemaInEditor();
            if (payload.Settings != null && payload.Settings.Count > 0)
            {
                WebUI.SchemaSettingsSnapshot.Apply(payload.Settings, null);
            }
            if (payload.Tools != null && payload.Tools.Count > 0)
            {
                ToolList.toolListArray.Clear();
                foreach (SchemaToolSummary t in payload.Tools)
                {
                    ToolTypeDefinition def = ToolTypeCatalog.GetOrDefault(t.ToolType);
                    Color col = Color.Black;
                    try { col = ColorTranslator.FromHtml(string.IsNullOrWhiteSpace(t.ColorHex) ? "#1f1e1c" : t.ColorHex); } catch { }
                    var tp = new ToolProperty
                    {
                        ToolNr = (short)Math.Max(1, t.ToolNr),
                        ToolName = string.IsNullOrWhiteSpace(t.Name) ? def.LabelTr : t.Name,
                        ToolType = def.Id,
                        GroupColor = col,
                        GroupWidth = t.DiameterMm > 0 ? (float)t.DiameterMm : def.DefaultDiameter,
                        GroupLayer = Math.Max(1, t.ToolNr).ToString(CultureInfo.InvariantCulture)
                    };
                    tp.Plotter.Diameter = t.DiameterMm > 0 ? (float)t.DiameterMm : def.DefaultDiameter;
                    tp.Plotter.FeedXY = t.FeedXY > 0 ? (float)t.FeedXY : def.DefaultFeedXY;
                    tp.Plotter.FeedZ = def.DefaultFeedZ;
                    tp.Plotter.Passes = def.DefaultPasses;
                    tp.Plotter.SaveZ = def.DefaultSaveZ;
                    tp.Plotter.FinalZ = def.DefaultFinalZ;
                    tp.Plotter.SaveS = def.DefaultSaveS;
                    tp.Plotter.FinalS = def.DefaultFinalS;
                    ToolList.toolListArray.Add(tp);
                }
                Properties.Settings.Default.importGCToolListUse = true;
            }

            editorBridge.SchemaName = string.IsNullOrWhiteSpace(payload.Name) ? "QR Şema" : payload.Name;
            editorBridge.Notes = payload.Notes ?? "";
            editorBridge.DefaultCopies = Math.Max(1, payload.DefaultCopies);
            editorBridge.OriginCorner = (payload.OriginCorner >= 1 && payload.OriginCorner <= 9) ? payload.OriginCorner : 1;
            editorBridge.ParkOnFinish = payload.ParkOnFinish;
            editorBridge.VacuumEnabled = payload.VacuumEnabled;

            // Kaynak cizim yolu bu bilgisayarda da mevcutsa otomatik yukle
            if (!string.IsNullOrWhiteSpace(payload.SourcePath) && File.Exists(payload.SourcePath))
            {
                editorBridge.SourceFilePath = payload.SourcePath;
                editorBridge.SourceTypeLabel = Path.GetExtension(payload.SourcePath).TrimStart('.').ToUpperInvariant();
                WebUI.SchemaSettingsSnapshot.SyncPlotterDeviceProfileFromMemory();
                LoadFile(payload.SourcePath);
            }

            editorBridge.IsDirty = true;
            editorBridge.PushState();
            _webqr_form?.Close();
            ShowWebNotice(
                "QR Ayarları Uygulandı",
                string.IsNullOrWhiteSpace(payload.SourcePath) || !File.Exists(payload.SourcePath)
                    ? "QR içindeki kesim ve alet ayarları yüklendi. Şimdi çizim dosyasını seçip kaydedebilirsiniz."
                    : "QR içindeki ayarlar ve kaynak çizim dosyası yüklendi.",
                "ok");
        }

        /* ---------------- 2. GRBL DONANIM AYARLARI ($$) WEBUI PENCERESI ---------------- */
        internal void FormOpenWebGrblSettings()
        {
            if (_webgrbl_bridge == null)
            {
                _webgrbl_bridge = new WebUI.GrblSettingsBridge();
                _webgrbl_bridge.StateChanged += (s, payload) => _webgrbl_form?.Post(payload);
                _webgrbl_bridge.CommandRequested += (s, gcodeCmd) =>
                {
                    if (Grbl.isConnected)
                        SendCommand(gcodeCmd);
                };
                _webgrbl_bridge.ExportRequested += (s, e) => ExportGrblBackupDialog();
                _webgrbl_bridge.ImportRequested += (s, e) => ImportGrblBackupDialog();
                _webgrbl_bridge.CloseRequested += (s, e) => _webgrbl_form?.Close();
            }

            if (_webgrbl_form == null)
            {
                _webgrbl_form = new WebUI.WebPanelForm("GRBL Donanım Parametreleri ($$)", "grbl/index.html", new Size(880, 620), new Size(700, 460));
                _webgrbl_form.FormClosed += (s, a) => _webgrbl_form = null;
                _webgrbl_form.MessageReceived += (s, json) =>
                {
                    string reply = _webgrbl_bridge?.Handle(json);
                    if (reply != null) _webgrbl_form?.Post(reply);
                };
                _webgrbl_form.Show(this);

                if (Grbl.isConnected && !isStreaming)
                    SendCommand("$$");
            }
            else
            {
                _webgrbl_form.Visible = true;
                _webgrbl_form.WindowState = FormWindowState.Normal;
                _webgrbl_form.BringToFront();
                _webgrbl_bridge.PushState();
            }
        }

        private void ExportGrblBackupDialog()
        {
            using (var sfd = new SaveFileDialog
            {
                Title = "GRBL Donanım Ayarlarını Yedekle",
                Filter = "GRBL Ayar Yedeği (*.txt)|*.txt",
                FileName = "grbl-ayarlar-" + DateTime.Now.ToString("yyyyMMdd") + ".txt"
            })
            {
                if (sfd.ShowDialog(this) != DialogResult.OK) return;
                File.WriteAllText(sfd.FileName, WebUI.GrblSettingsBridge.ExportBackupText());
                ShowWebNotice("Yedekleme Tamamlandı", "GRBL donanım parametreleri dosyaya kaydedildi:\n" + Path.GetFileName(sfd.FileName), "ok");
            }
        }

        private void ImportGrblBackupDialog()
        {
            if (!Grbl.isConnected)
            {
                ShowWebNotice("Makine Bağlı Değil", "Yedekten donanım ayarlarını yüklemek için önce makineye bağlanın.", "error");
                return;
            }
            using (var ofd = new OpenFileDialog
            {
                Title = "GRBL Donanım Ayar Yedeği Yükle",
                Filter = "GRBL Ayar Yedeği (*.txt)|*.txt|Tüm Dosyalar (*.*)|*.*"
            })
            {
                if (ofd.ShowDialog(this) != DialogResult.OK) return;
                int applied = _webgrbl_bridge.ApplyBackupLines(File.ReadAllLines(ofd.FileName));
                _webgrbl_bridge.PushState();
                ShowWebNotice("Ayarlar Yüklendi", applied + " adet GRBL donanım parametresi makineye gönderildi.", "ok");
            }
        }

        /* ---------------- 3. SERI KOMUT KONSOLU WEBUI PENCERESI ---------------- */
        internal void FormOpenWebConsole()
        {
            if (_webconsole_bridge == null)
            {
                _webconsole_bridge = new WebUI.ConsoleBridge
                {
                    IsStreamingGetter = () => isStreaming,
                    EndpointGetter = () => _serial_form != null ? _serial_form.CurrentEndpointSummary : ""
                };
                _webconsole_bridge.StateChanged += (s, payload) => _webconsole_form?.Post(payload);
                _webconsole_bridge.CommandRequested += (s, cmd) =>
                {
                    if (Grbl.isConnected && !isStreaming)
                        SendCommand(cmd);
                };
                _webconsole_bridge.RealtimeRequested += (s, rtByte) =>
                {
                    if (Grbl.isConnected)
                        SendRealtimeCommand(rtByte);
                };
                _webconsole_bridge.ClearBackendLogRequested += (s, e) => _serial_form?.ClearSerialLog();
                _webconsole_bridge.OpenConnectionRequested += (s, e) => FormOpenWebConnect(null);
                _webconsole_bridge.CloseRequested += (s, e) => _webconsole_form?.Close();

                if (_serial_form != null)
                {
                    _serial_form.LogLineAppended += OnSerialLogLineAppended;
                }
            }

            if (_serial_form != null)
            {
                _webconsole_bridge.SeedInitialLines(_serial_form.GetRecentLogLines(250));
            }

            if (_webconsole_form == null)
            {
                _webconsole_form = new WebUI.WebPanelForm("Seri Komut Konsolu & Tanılama", "console/index.html", new Size(820, 560), new Size(620, 400));
                _webconsole_form.FormClosed += (s, a) => _webconsole_form = null;
                _webconsole_form.MessageReceived += (s, json) =>
                {
                    string reply = _webconsole_bridge?.Handle(json);
                    if (reply != null) _webconsole_form?.Post(reply);
                };
                _webconsole_form.Show(this);
            }
            else
            {
                _webconsole_form.Visible = true;
                _webconsole_form.WindowState = FormWindowState.Normal;
                _webconsole_form.BringToFront();
                _webconsole_bridge.PushState();
            }
        }

        private void OnSerialLogLineAppended(string line)
        {
            if (_webconsole_form == null || _webconsole_bridge == null) return;
            if (InvokeRequired)
            {
                try { BeginInvoke((MethodInvoker)(() => _webconsole_bridge?.AppendLine(line))); } catch { }
            }
            else
            {
                _webconsole_bridge.AppendLine(line);
            }
        }

        /* ---------------- 4. 2D KANVAS WEBUI SAG-TIK BAGLAM MENUSU ---------------- */
        internal void ShowWebCanvasContextMenu(Point screenPos)
        {
            try { _webcanvasmenu_form?.Close(); } catch { }
            _webcanvasmenu_form = null;

            bool isEditorMode = (uiMode == UiMode.Editor);
            int menuHeight = isEditorMode ? 360 : 172;
            int menuWidth = 264;

            Rectangle workingArea = Screen.FromPoint(screenPos).WorkingArea;
            int x = Math.Min(screenPos.X, workingArea.Right - menuWidth - 4);
            int y = Math.Min(screenPos.Y, workingArea.Bottom - menuHeight - 4);

            bool isDark = string.Equals(ActiveWebTheme, "dark", StringComparison.OrdinalIgnoreCase);
            var popup = new Form
            {
                FormBorderStyle = FormBorderStyle.None,
                ShowInTaskbar = false,
                StartPosition = FormStartPosition.Manual,
                Location = new Point(Math.Max(workingArea.Left, x), Math.Max(workingArea.Top, y)),
                Size = new Size(menuWidth, menuHeight),
                BackColor = isDark ? ColorTranslator.FromHtml("#171923") : ColorTranslator.FromHtml("#ebe8e0"),
                KeyPreview = true
            };

            var panel = new WebUI.WebPanel("canvasmenu/index.html") { Dock = DockStyle.Fill };
            panel.RuntimeMissing += (s, err) => { try { popup.Close(); } catch { } };
            panel.MessageReceived += (s, json) =>
            {
                var js = new JavaScriptSerializer();
                Dictionary<string, object> msg;
                try { msg = js.Deserialize<Dictionary<string, object>>(json); }
                catch { return; }
                if (msg == null || !msg.TryGetValue("type", out object tObj)) return;

                string t = Convert.ToString(tObj, CultureInfo.InvariantCulture);
                if (t == "load")
                {
                    panel.Post(js.Serialize(new Dictionary<string, object>
                    {
                        { "type", "state" },
                        { "mode", isEditorMode ? "editor" : "run" },
                        { "hasCode", fCTBCode.LinesCount > 1 },
                        { "hasSelection", figureIsMarked },
                        { "connected", Grbl.isConnected }
                    }));
                }
                else if (t == "resize")
                {
                    if (msg.TryGetValue("height", out object hObj) &&
                        int.TryParse(Convert.ToString(hObj, CultureInfo.InvariantCulture), NumberStyles.Integer, CultureInfo.InvariantCulture, out int cssH))
                    {
                        float dpiScale = popup.DeviceDpi > 0 ? popup.DeviceDpi / 96f : 1f;
                        int targetH = Math.Min(workingArea.Height - 16, Math.Max(80, (int)Math.Ceiling(cssH * dpiScale) + 4));
                        popup.Height = targetH;
                        if (popup.Bottom > workingArea.Bottom - 4)
                            popup.Top = Math.Max(workingArea.Top + 4, workingArea.Bottom - targetH - 4);
                    }
                }
                else if (t == "close")
                {
                    popup.Close();
                }
                else if (t == "cmd")
                {
                    msg.TryGetValue("act", out object actObj);
                    string act = Convert.ToString(actObj, CultureInfo.InvariantCulture);
                    popup.Close();
                    BeginInvoke((MethodInvoker)(() => ExecuteWebCanvasMenuAction(act)));
                }
            };

            popup.Deactivate += (s, e) => { try { popup.Close(); } catch { } };
            popup.KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) popup.Close(); };
            popup.FormClosed += (s, e) => { if (ReferenceEquals(_webcanvasmenu_form, popup)) _webcanvasmenu_form = null; };
            popup.Shown += async (s, e) => await panel.StartAsync();

            popup.Controls.Add(panel);
            _webcanvasmenu_form = popup;
            popup.Show(this);
        }

        private void ExecuteWebCanvasMenuAction(string act)
        {
            switch (act)
            {
                case "fit":
                    ZoomToFitCanvas();
                    break;
                case "undo":
                    if (fCTBCode.LinesCount > 1) UnDoToolStripMenuItem_Click(this, EventArgs.Empty);
                    break;
                case "paste":
                    CmsPicBoxPasteFromClipboard_Click(this, EventArgs.Empty);
                    break;
                case "dupSel":
                    if (figureIsMarked) DuplicateSelectedPath();
                    break;
                case "delSel":
                    if (figureIsMarked) CmsPicBoxDeletePath_Click(this, EventArgs.Empty);
                    break;
                case "originMarker":
                    if (fCTBCode.LinesCount > 1) CmsPicBoxMoveGraphicsOrigin_Click(this, EventArgs.Empty);
                    break;
                case "clear":
                    ClearWorkspace();
                    break;
                case "moveToMarker":
                    if (Grbl.isConnected) CmsPicBoxMoveToMarkedPosition_Click(this, EventArgs.Empty);
                    break;
                case "zeroAtMarker":
                    if (Grbl.isConnected) CmsPicBoxZeroXYAtMarkedPosition_Click(this, EventArgs.Empty);
                    break;
            }
        }

        /* ---------------- 5. WEBUI BILDIRIM PENCERESI (MESSAGEBOX KARSILIGI) ---------------- */
        internal static bool TryShowModernWebNotice(string title, string message, string tone = "info")
        {
            foreach (Form open in Application.OpenForms)
            {
                if (open is MainForm mf && mf.IsHandleCreated && mf.uiMode != UiMode.All)
                {
                    if (mf.InvokeRequired)
                        mf.BeginInvoke((MethodInvoker)(() => mf.ShowWebNotice(title, message, tone)));
                    else
                        mf.ShowWebNotice(title, message, tone);
                    return true;
                }
            }
            return false;
        }

        internal void ShowWebNotice(string title, string message, string tone = "info")
        {
            var js = new JavaScriptSerializer();
            string payload = js.Serialize(new Dictionary<string, object>
            {
                { "type", "notice" },
                { "title", title ?? "Bilgi" },
                { "message", message ?? "" },
                { "tone", tone ?? "info" }
            });

            var dlg = new WebUI.WebPanelForm(title ?? "Bilgi", "notify/index.html", new Size(440, 236), new Size(360, 200))
            {
                MaximizeBox = false,
                MinimizeBox = false
            };
            dlg.MessageReceived += (s, json) =>
            {
                Dictionary<string, object> msg;
                try { msg = js.Deserialize<Dictionary<string, object>>(json); }
                catch { return; }
                if (msg == null || !msg.TryGetValue("type", out object tObj)) return;
                string t = Convert.ToString(tObj, CultureInfo.InvariantCulture);
                if (t == "load") dlg.Post(payload);
                else if (t == "close") dlg.Close();
            };
            dlg.Show(this);
        }

        internal bool ShowWebConfirmDialog(string title, string message, string confirmLabel, string cancelLabel, bool danger = false)
        {
            return ShowThemedModalDialog(
                title: title ?? "Onay",
                message: message ?? "",
                inputLabel: null,
                defaultValue: null,
                confirmLabel: confirmLabel ?? "Onayla",
                cancelLabel: cancelLabel ?? "Vazgeç",
                danger: danger,
                out _);
        }

        internal string ShowWebPromptDialog(string title, string inputLabel, string defaultValue, string confirmLabel = "Kaydet", string cancelLabel = "Vazgeç")
        {
            bool ok = ShowThemedModalDialog(
                title: title ?? "Değer Girin",
                message: "",
                inputLabel: inputLabel ?? "Ad",
                defaultValue: defaultValue ?? "",
                confirmLabel: confirmLabel ?? "Kaydet",
                cancelLabel: cancelLabel ?? "Vazgeç",
                danger: false,
                out string value);
            return ok ? value : null;
        }

        private bool ShowThemedModalDialog(
            string title,
            string message,
            string inputLabel,
            string defaultValue,
            string confirmLabel,
            string cancelLabel,
            bool danger,
            out string inputValue)
        {
            inputValue = null;
            bool isDark = IsSavedWebThemeDark();
            Color bg = isDark ? ColorTranslator.FromHtml("#171923") : ColorTranslator.FromHtml("#f6f5f0");
            Color panelAlt = isDark ? ColorTranslator.FromHtml("#1f2230") : ColorTranslator.FromHtml("#ebe8df");
            Color ink = isDark ? ColorTranslator.FromHtml("#eef0f6") : ColorTranslator.FromHtml("#1c1a17");
            Color muted = isDark ? ColorTranslator.FromHtml("#a5abc0") : ColorTranslator.FromHtml("#5c5850");
            Color line = isDark ? ColorTranslator.FromHtml("#31364a") : ColorTranslator.FromHtml("#d2cdc0");
            Color accent = danger
                ? ColorTranslator.FromHtml("#c2362a")
                : ColorTranslator.FromHtml("#c74b2b");
            Color btnSecBg = isDark ? ColorTranslator.FromHtml("#2a2f42") : ColorTranslator.FromHtml("#ffffff");
            Color inputBg = isDark ? ColorTranslator.FromHtml("#12141c") : ColorTranslator.FromHtml("#ffffff");

            bool isPrompt = inputLabel != null;

            using (var dlg = new Form
            {
                Text = title,
                StartPosition = FormStartPosition.CenterParent,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                MaximizeBox = false,
                MinimizeBox = false,
                ShowInTaskbar = false,
                BackColor = bg,
                ForeColor = ink,
                Icon = Properties.Resources.Icon,
                ClientSize = new Size(460, isPrompt ? 200 : 190),
                Font = new Font("Segoe UI", 9.5f, FontStyle.Regular)
            })
            {
                var bodyPanel = new Panel
                {
                    Dock = DockStyle.Fill,
                    Padding = new Padding(20, 18, 20, 14),
                    BackColor = bg
                };

                var lblTitle = new Label
                {
                    Text = title,
                    AutoSize = false,
                    Dock = DockStyle.Top,
                    Height = 26,
                    Font = new Font("Segoe UI", 11f, FontStyle.Bold),
                    ForeColor = ink
                };

                TextBox txtInput = null;
                if (isPrompt)
                {
                    var lblInput = new Label
                    {
                        Text = inputLabel,
                        AutoSize = false,
                        Dock = DockStyle.Top,
                        Height = 24,
                        Padding = new Padding(0, 4, 0, 0),
                        ForeColor = muted
                    };
                    txtInput = new TextBox
                    {
                        Text = defaultValue ?? "",
                        Dock = DockStyle.Top,
                        Height = 28,
                        BackColor = inputBg,
                        ForeColor = ink,
                        BorderStyle = BorderStyle.FixedSingle,
                        Font = new Font("Segoe UI", 10f, FontStyle.Regular)
                    };
                    bodyPanel.Controls.Add(txtInput);
                    bodyPanel.Controls.Add(lblInput);
                    bodyPanel.Controls.Add(lblTitle);
                }
                else
                {
                    var lblMsg = new Label
                    {
                        Text = message,
                        AutoSize = false,
                        Dock = DockStyle.Fill,
                        Padding = new Padding(0, 8, 0, 0),
                        ForeColor = muted,
                        Font = new Font("Segoe UI", 9.5f, FontStyle.Regular)
                    };
                    bodyPanel.Controls.Add(lblMsg);
                    bodyPanel.Controls.Add(lblTitle);
                }

                var footPanel = new Panel
                {
                    Dock = DockStyle.Bottom,
                    Height = 56,
                    BackColor = panelAlt,
                    Padding = new Padding(16, 10, 16, 10)
                };
                footPanel.Paint += (s, pe) =>
                {
                    using (var pen = new Pen(line, 1f))
                        pe.Graphics.DrawLine(pen, 0, 0, footPanel.Width, 0);
                };

                var btnFlow = new FlowLayoutPanel
                {
                    Dock = DockStyle.Fill,
                    FlowDirection = FlowDirection.RightToLeft,
                    WrapContents = false,
                    BackColor = Color.Transparent
                };

                var btnOk = new Button
                {
                    Text = confirmLabel,
                    AutoSize = true,
                    MinimumSize = new Size(110, 34),
                    Padding = new Padding(12, 0, 12, 0),
                    FlatStyle = FlatStyle.Flat,
                    BackColor = accent,
                    ForeColor = Color.White,
                    Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                    Cursor = Cursors.Hand,
                    DialogResult = DialogResult.OK,
                    Margin = new Padding(8, 0, 0, 0)
                };
                btnOk.FlatAppearance.BorderSize = 0;

                var btnCancel = new Button
                {
                    Text = cancelLabel,
                    AutoSize = true,
                    MinimumSize = new Size(100, 34),
                    Padding = new Padding(12, 0, 12, 0),
                    FlatStyle = FlatStyle.Flat,
                    BackColor = btnSecBg,
                    ForeColor = ink,
                    Font = new Font("Segoe UI", 9.5f, FontStyle.Regular),
                    Cursor = Cursors.Hand,
                    DialogResult = DialogResult.Cancel,
                    Margin = new Padding(0)
                };
                btnCancel.FlatAppearance.BorderColor = line;
                btnCancel.FlatAppearance.BorderSize = 1;

                btnFlow.Controls.Add(btnOk);
                btnFlow.Controls.Add(btnCancel);
                footPanel.Controls.Add(btnFlow);

                dlg.Controls.Add(bodyPanel);
                dlg.Controls.Add(footPanel);
                dlg.AcceptButton = btnOk;
                dlg.CancelButton = btnCancel;

                if (txtInput != null)
                {
                    dlg.Shown += (s, e) =>
                    {
                        txtInput.Focus();
                        txtInput.SelectAll();
                    };
                }

                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    inputValue = txtInput != null ? txtInput.Text : "";
                    return true;
                }
                return false;
            }
        }

        private void EnsureCanvasModeForGenerator()
        {
            if (uiMode == UiMode.Schemas)
                OpenNewSchemaInEditor();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (uiMode != UiMode.All)
            {
                if (keyData == (Keys.Control | Keys.Z) && !isStreaming && fCTBCode.LinesCount > 1)
                {
                    UnDoToolStripMenuItem_Click(this, EventArgs.Empty);
                    return true;
                }
                if ((keyData == (Keys.Control | Keys.Y) || keyData == (Keys.Control | Keys.Shift | Keys.Z)) && !isStreaming)
                {
                    RedoLastTransform();
                    return true;
                }
                if (keyData == (Keys.Control | Keys.S) && fCTBCode.LinesCount > 1)
                {
                    BtnSaveFile_Click(this, EventArgs.Empty);
                    return true;
                }
                if (keyData == (Keys.Control | Keys.O) && !isStreaming)
                {
                    BrowseSourceFileForEditorOrQuick();
                    return true;
                }

                // Onizleme / Calistirma ekraninda 2D kanvas odaktayken ok tuslari + Shift ile surekli jog
                if ((uiMode == UiMode.Run || uiMode == UiMode.Preview) && Grbl.isConnected && !isStreaming &&
                    !(ActiveControl is TextBoxBase) && !(ActiveControl is ComboBox))
                {
                    Keys code = keyData & Keys.KeyCode;
                    if (IsKeyboardJogKey(code))
                    {
                        bool boost = (keyData & Keys.Shift) == Keys.Shift;
                        HandleNativeKeyboardJogDown(code, boost);
                        return true;
                    }
                }
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (_kbJogActive && (e.KeyCode == Keys.ShiftKey || e.KeyCode == Keys.LShiftKey || e.KeyCode == Keys.RShiftKey))
            {
                if (!_kbJogBoost)
                {
                    _kbJogBoost = true;
                    SendNativeKeyboardJogCancel();
                    SendNativeKeyboardJogSlice();
                }
            }
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            base.OnKeyUp(e);
            if (e.KeyCode == Keys.ShiftKey || e.KeyCode == Keys.LShiftKey || e.KeyCode == Keys.RShiftKey)
            {
                if (_kbJogBoost)
                {
                    _kbJogBoost = false;
                    if (_kbJogActive)
                    {
                        SendNativeKeyboardJogCancel();
                        SendNativeKeyboardJogSlice();
                    }
                }
                return;
            }
            if (IsKeyboardJogKey(e.KeyCode) && _kbJogKeys.Remove(e.KeyCode))
            {
                if (_kbJogKeys.Count == 0)
                    StopNativeKeyboardJog();
                else if (_kbJogActive)
                {
                    SendNativeKeyboardJogCancel();
                    SendNativeKeyboardJogSlice();
                }
            }
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            if (_kbJogActive)
                StopNativeKeyboardJog();
        }

        private static bool IsKeyboardJogKey(Keys k)
        {
            return k == Keys.Left || k == Keys.Right || k == Keys.Up || k == Keys.Down ||
                   k == Keys.PageUp || k == Keys.PageDown;
        }

        private static int GetNativeKeyJogIntervalMs(double stepMm)
        {
            if (stepMm >= 40.0) return 320;
            if (stepMm >= 8.0) return 180;
            if (stepMm >= 1.0) return 120;
            return 95;
        }

        private void HandleNativeKeyboardJogDown(Keys key, bool boost)
        {
            bool boostChanged = _kbJogActive && (_kbJogBoost != boost);
            _kbJogBoost = boost;
            bool added = _kbJogKeys.Add(key);

            if (!_kbJogActive)
            {
                _kbJogActive = true;
                if (_kbJogTimer == null)
                {
                    _kbJogTimer = new Timer { Interval = 180 };
                    _kbJogTimer.Tick += (s, a) =>
                    {
                        if (!_kbJogActive || !Grbl.isConnected || isStreaming)
                        {
                            StopNativeKeyboardJog();
                            return;
                        }
                        bool liveShift = (Control.ModifierKeys & Keys.Shift) == Keys.Shift;
                        if (liveShift != _kbJogBoost)
                            _kbJogBoost = liveShift;
                        SendNativeKeyboardJogSlice();
                    };
                }
                SendNativeKeyboardJogSlice();
                _kbJogTimer.Start();
            }
            else if (added || boostChanged)
            {
                SendNativeKeyboardJogCancel();
                SendNativeKeyboardJogSlice();
            }
        }

        private void SendNativeKeyboardJogSlice()
        {
            if (_webrun_bridge == null || !Grbl.isConnected || isStreaming) return;
            int vx = (_kbJogKeys.Contains(Keys.Right) ? 1 : 0) - (_kbJogKeys.Contains(Keys.Left) ? 1 : 0);
            int vy = (_kbJogKeys.Contains(Keys.Up) ? 1 : 0) - (_kbJogKeys.Contains(Keys.Down) ? 1 : 0);
            int vz = (_kbJogKeys.Contains(Keys.PageUp) ? 1 : 0) - (_kbJogKeys.Contains(Keys.PageDown) ? 1 : 0);
            if (vx == 0 && vy == 0 && vz == 0)
            {
                StopNativeKeyboardJog();
                return;
            }
            double baseStep = Math.Max(0.05, _webrun_bridge.StepSizeMm);
            double stepMm = _kbJogBoost ? Math.Min(100.0, baseStep * 2.0) : baseStep;
            double mag = Math.Sqrt(vx * vx + vy * vy + vz * vz);
            double dx = (vx / mag) * stepMm;
            double dy = (vy / mag) * stepMm;
            double dz = (vz / mag) * stepMm * 0.5;
            int feed = stepMm >= 25.0 ? 7500 : (stepMm >= 8.0 ? 4800 : 2400);
            if (_kbJogTimer != null)
                _kbJogTimer.Interval = GetNativeKeyJogIntervalMs(stepMm);

            string payload = string.Format(
                CultureInfo.InvariantCulture,
                "{{\"type\":\"jogStep\",\"dx\":{0:0.###},\"dy\":{1:0.###},\"dz\":{2:0.###},\"feed\":{3}}}",
                dx, dy, dz, feed);
            _webrun_bridge.Handle(payload);
        }

        private void SendNativeKeyboardJogCancel()
        {
            _webrun_bridge?.Handle("{\"type\":\"jogCancel\"}");
        }

        private void StopNativeKeyboardJog()
        {
            bool wasActive = _kbJogActive;
            _kbJogActive = false;
            _kbJogKeys.Clear();
            _kbJogTimer?.Stop();
            if (wasActive)
                SendNativeKeyboardJogCancel();
        }

        private void BrowseSourceFileForEditorOrQuick()
        {
            using (var ofd = new OpenFileDialog
            {
                Title = "Çizim / Kesim Dosyası Aç",
                Filter = "Desteklenen Çizimler (*.svg;*.dxf;*.plt;*.hpgl;*.gbr;*.nc;*.gcode;*.png;*.jpg)|*.svg;*.dxf;*.plt;*.hpgl;*.gbr;*.nc;*.gcode;*.png;*.jpg|Tüm Dosyalar (*.*)|*.*"
            })
            {
                if (ofd.ShowDialog(this) != DialogResult.OK) return;
                DeviceProfile.SelectedDevice = DeviceSelection.Plotter;
                WebUI.SchemaSettingsSnapshot.SyncPlotterDeviceProfileFromMemory();
                string ext = Path.GetExtension(ofd.FileName).ToLowerInvariant();
                bool isDeferredGenerator = (ext == ".png" || ext == ".jpg" || ext == ".jpeg" || ext == ".bmp" || ext == ".gif" || ext == ".txt");
                LoadFile(ofd.FileName);
                if (uiMode == UiMode.Editor && editorBridge != null)
                {
                    if (!isDeferredGenerator || fCTBCode.LinesCount > 1)
                        editorBridge.MarkExternalGraphicLoaded(ofd.FileName, ext.TrimStart('.').ToUpperInvariant());
                }
                else if (previewBridge != null && (!isDeferredGenerator || fCTBCode.LinesCount > 1))
                {
                    previewBridge.LoadAdHocJob(Path.GetFileNameWithoutExtension(ofd.FileName), 1);
                    ApplyMode(UiMode.Preview);
                }
            }
        }

        internal void ExportSchemaToZipDialog(string schemaId)
        {
            if (string.IsNullOrWhiteSpace(schemaId) || !schemaStore.Exists(schemaId)) return;
            JobSchema schema = schemaStore.Load(schemaId);
            using (var sfd = new SaveFileDialog
            {
                Title = "Şemayı .zip Olarak Yedekle",
                Filter = "Şema Paketi (*.zip)|*.zip",
                FileName = schema.Id + ".zip"
            })
            {
                if (sfd.ShowDialog(this) != DialogResult.OK) return;
                schemaStore.ExportZip(schema.Id, sfd.FileName);
                ShowWebNotice("Şema Yedeklendi", "'" + schema.Name + "' paketi kaydedildi.", "ok");
            }
        }

        internal void ExportAllSchemasToZipDialog()
        {
            using (var sfd = new SaveFileDialog
            {
                Title = "Tüm Şemaları .zip Olarak Yedekle",
                Filter = "Şema Arşivi (*.zip)|*.zip",
                FileName = "grblplotter-semalar-" + DateTime.Now.ToString("yyyyMMdd") + ".zip"
            })
            {
                if (sfd.ShowDialog(this) != DialogResult.OK) return;
                schemaStore.ExportAllZip(sfd.FileName);
                ShowWebNotice("Arşiv Hazır", "Tüm şema kütüphaneniz .zip arşivi olarak kaydedildi.", "ok");
            }
        }

        internal void ImportSchemasFromZipDialog()
        {
            using (var ofd = new OpenFileDialog
            {
                Title = "Şema Paketi (.zip) İçe Aktar",
                Filter = "Şema Paketi (*.zip)|*.zip"
            })
            {
                if (ofd.ShowDialog(this) != DialogResult.OK) return;
                var imported = schemaStore.ImportZip(ofd.FileName);
                if (imported.Count > 0 && schemaBridge != null)
                {
                    schemaBridge.SelectedId = imported[0].Id;
                    schemaBridge.PushState();
                }
                ShowWebNotice(
                    "İçe Aktarma Tamamlandı",
                    imported.Count + " adet şema kütüphaneye eklendi.",
                    "ok");
            }
        }
    }
}
