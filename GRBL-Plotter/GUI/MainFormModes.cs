/*  Ana pencerenin calisma kipleri — Sema Tabanli Operator Is Akisi (Faz B–F).
 *
 *  Mevcut "Tumu" (UiMode.All) ve "Hazirlik" (UiMode.Prepare) kiplerini bozmadan
 *  operatorun gunluk kesim/cizim akisini 4 ana ekranda yonetir:
 *    - UiMode.Schemas (Semalar — acilis katalog ekrani)
 *    - UiMode.Editor  (Sema Duzenleyici — yeni sema / mevcut semayi duzenle)
 *    - UiMode.Preview (Onizleme — kopya sayisi, sinir gezdirme, tek seferlik duzenleme)
 *    - UiMode.Run     (Hazirla & Coklu Kopya Calistirma + Analog Joystick)
 *
 *  MainForm.Designer.cs dosyasina DOKUNULMAZ; tum WebView2 yuvalari calisma
 *  zamaninda yerlestirilir ve yalnizca gorunduklerinde tembel (lazy) baslatilir.
 */

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace GrblPlotter
{
    public partial class MainForm : Form
    {
        private enum UiMode
        {
            All = 0,
            Prepare = 1,
            Run = 2,
            Schemas = 3,
            Editor = 4,
            Preview = 5
        }

        private const string NothingLoaded = "Nothing loaded";
        private const float ModernRightColumnWidth = 308f;

        private UiMode uiMode = UiMode.Schemas;

        private WebUI.WebPanel topBar;
        private WebUI.TopBarBridge topBarBridge;
        private readonly Dictionary<int, float> tLPLinksRowHeights = new Dictionary<int, float>();

        private const int RowStreaming = 0;
        private const int RowOverrides = 1;
        private const int RowFlowControl = 2;
        private const int RowSetOffset = 3;

        /* Mevcut Hazirlik yuvalari */
        private WebUI.PrepareBridge prepareBridge;
        private WebUI.WebPanel leftDock;
        private WebUI.WebPanel rightDock;
        private bool prepareDocksStarted;

        /* Calistirma sol + sag (Analog Joystick) yuvalari */
        private WebUI.WebPanel runDock;
        private WebUI.WebPanel runRightDock;
        private bool runDockStarted;
        private bool runRightDockStarted;

        /* Sema Tabanli Operator Yuvalari & Kopruleri */
        private SchemaStore schemaStore;
        private WebUI.SchemaBridge schemaBridge;
        private WebUI.WebPanel schemasDock;
        private bool schemasDockStarted;

        private WebUI.SchemaEditorBridge editorBridge;
        private WebUI.WebPanel editorHeaderDock;
        private WebUI.WebPanel editorToolbarDock;
        private WebUI.WebPanel editorLeftDock;
        private WebUI.WebPanel editorRightDock;
        private bool editorDocksStarted;

        private WebUI.PreviewBridge previewBridge;
        private WebUI.WebPanel previewLeftDock;
        private WebUI.WebPanel previewRightDock;
        private WebUI.WebPanel previewFooterDock;
        private bool previewDocksStarted;

        /* Baglanti Penceresi & Baglanti Kapisi */
        private WebUI.ConnectionBridge connectionBridge;
        private WebUI.WebPanelForm _webconnect_form;
        private bool pendingTransitionToRun;
        private bool lastKnownGrblConnected;
        private bool suppressDirtyOnInternalLoad;

        /* Dinamik kapsayicilar */
        private Panel canvasHostPanel;
        private Panel modernRightHost;

        private float toolBandHeight;
        private Image promoBackground;
        private bool promoHidden;

        private const double LeftDockShare = 0.55;
        private const int LeftDockMinHeight = 220;
        private const double RightDockShare = 0.55;
        private const int RightDockMinHeight = 260;

        private void InstallModeSwitch()
        {
            LoadPersistedWebTheme();
            LoadBasicModePreference();

            foreach (KeyValuePair<int, float> row in new Dictionary<int, float> {
                { RowStreaming, 0 }, { RowOverrides, 0 }, { RowFlowControl, 0 }, { RowSetOffset, 0 } })
            {
                tLPLinksRowHeights[row.Key] = tLPLinks.RowStyles[row.Key].Height;
            }

            toolBandHeight = tLPRechts.RowStyles[0].Height;
            promoBackground = pictureBox1.BackgroundImage;
            lastKnownGrblConnected = Grbl.isConnected;

            schemaStore = new SchemaStore();
            try { schemaStore.EnsureRoot(); } catch { }
            try { ToolTypeCatalog.LoadUserDefaults(GetToolDefaultsFilePath()); } catch { }

            InstallDynamicHostContainers();
            InstallConnectionBridge();

            topBarBridge = new WebUI.TopBarBridge { Theme = ActiveWebTheme, BasicMode = IsBasicMode };
            topBarBridge.ModeChanged += (s, mode) => HandleTopBarModeRequest(ParseMode(mode));
            topBarBridge.BasicModeChanged += (s, on) => SetBasicMode(on);
            topBarBridge.OpenConnectionRequested += (s, e) => FormOpenWebConnect(null);
            topBarBridge.OpenToolsRequested += (s, e) => FormOpenWebTools();
            topBarBridge.ThemeChanged += (s, theme) =>
            {
                SavePersistedWebTheme(theme);
                GraphicPropertiesSetup();
                pictureBox1.Invalidate();
                BroadcastThemeToWebPanels(theme);
                RefreshTopBar();
            };

            topBarBridge.DeviceChanged += (s, index) =>
            {
                if (index >= 0 && index < tC_RouterPlotterLaser.TabCount)
                    tC_RouterPlotterLaser.SelectedIndex = index;
                RefreshTopBar();
            };

            topBar = new WebUI.WebPanel("main/topbar.html")
            {
                Dock = DockStyle.Top,
                Height = 54
            };
            topBarBridge.StateChanged += (s, payload) => topBar.Post(payload);
            topBar.MessageReceived += (s, json) =>
            {
                string reply = topBarBridge.Handle(json);
                if (reply != null) topBar.Post(reply);
            };
            topBar.RuntimeMissing += (s, err) =>
            {
                Logger.Warn(err, "Ust bant yuklenemedi - WebView2 Runtime yok");
                topBar.Visible = false;
            };

            InstallPrepareDocks();
            InstallRunDock();
            InstallSchemasDock();
            InstallEditorDocks();
            InstallPreviewDocks();
            InstallOperatorMenuCleanup();

            /* Ana pencere Ust/Alt kenar siralama garantisi:
             * Koleksiyonun SONUNDAKI kontrol en dis kenari alir. */
            Controls.Add(editorHeaderDock);
            Controls.Add(topBar);
            Controls.Add(previewFooterDock);
            Controls.Add(schemasDock);

            menuStrip1.SendToBack();
            statusStrip1.SendToBack();
            schemasDock.BringToFront();
            splitContainer1.BringToFront();

            int savedModeInt = Properties.Settings.Default.guiMainMode;
            UiMode startupMode = Enum.IsDefined(typeof(UiMode), savedModeInt)
                ? (UiMode)savedModeInt
                : UiMode.Schemas;

            /* Ilk kurulumda (varsayilan 0) dogrudan Semalar acilis ekranina gir */
            if (startupMode == UiMode.All && !HasExplicitClassicModePreference())
                startupMode = UiMode.Schemas;

            ApplyMode(startupMode);

            _ = topBar.StartAsync();

            /* Acilista sessiz arka plan otomatik baglanti denemesi */
            if (!Grbl.isConnected && connectionBridge != null)
                _ = connectionBridge.TrySilentAutoConnectAsync(2200);
        }

        private string ClassicModePrefPath => Path.Combine(Datapath.AppDataFolder, "ui_mode_pref.txt");

        private bool HasExplicitClassicModePreference()
        {
            try
            {
                return File.Exists(ClassicModePrefPath) &&
                       string.Equals(File.ReadAllText(ClassicModePrefPath).Trim(), "classic", StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        private void SaveClassicModePreference(bool classic)
        {
            try
            {
                File.WriteAllText(ClassicModePrefPath, classic ? "classic" : "operator");
            }
            catch { }
        }

        internal bool IsBasicMode { get; private set; }

        private static string BasicModePrefPath => Path.Combine(Datapath.Data, "basic-mode.txt");

        private void LoadBasicModePreference()
        {
            try
            {
                if (File.Exists(BasicModePrefPath))
                {
                    string raw = (File.ReadAllText(BasicModePrefPath) ?? "").Trim();
                    IsBasicMode = string.Equals(raw, "basic", StringComparison.OrdinalIgnoreCase);
                }
            }
            catch { IsBasicMode = false; }
        }

        private void SetBasicMode(bool basic)
        {
            IsBasicMode = basic;
            try
            {
                Directory.CreateDirectory(Datapath.Data);
                File.WriteAllText(BasicModePrefPath, basic ? "basic" : "advanced");
            }
            catch { }

            if (basic && uiMode == UiMode.Preview)
            {
                StartBatchRunFromPreview();
                BeginInvoke((Action)OpenCameraInBasicAlignFlow);
            }

            _camera_form?.SetBasicMode(basic);
            if (_webrun_bridge != null)
            {
                _webrun_bridge.BasicMode = basic;
                _webrun_bridge.PushState();
            }
            if (editorBridge != null)
            {
                editorBridge.BasicMode = basic;
                editorBridge.PushState();
            }
            RefreshTopBar();
        }

        private void OpenCameraInBasicAlignFlow()
        {
            CameraToolStripMenuItem_Click(this, EventArgs.Empty);
            if (_camera_form != null)
            {
                _camera_form.SetBasicMode(true);
                _camera_form.PrepareForBasicCameraAlign();
            }
        }

        private void RestartRunFlowFromCamera()
        {
            // Onceki tabakanin kompanzasyonu uygulanmis G-code'unu temizlemek icin semanin orijinal G-code + regmarklarini geri yukle
            string activeId = _webrun_bridge?.ActiveSchemaId ?? "";
            if (!string.IsNullOrEmpty(activeId) && schemaStore.Exists(activeId))
            {
                suppressDirtyOnInternalLoad = true;
                try
                {
                    VisuGCode.fiducialsCenter.Clear();
                    previewBridge.LoadSchema(activeId);
                    pictureBox1.Invalidate();
                }
                finally
                {
                    suppressDirtyOnInternalLoad = false;
                }
            }

            BeginInvoke((Action)(() =>
            {
                CameraToolStripMenuItem_Click(this, EventArgs.Empty);
                if (_camera_form != null)
                {
                    _camera_form.SetBasicMode(IsBasicMode);
                    _camera_form.ResetAlignmentForNewSheet();
                    if (IsBasicMode)
                        _camera_form.PrepareForBasicCameraAlign();
                }
            }));
        }

        private void InstallDynamicHostContainers()
        {
            /* 1. pictureBox1 ustune Duzenleyici Donusum Cubugu yerlestirmek icin sarmalayici */
            canvasHostPanel = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0) };
            tLPMitteUnten.Controls.Remove(pictureBox1);
            pictureBox1.Dock = DockStyle.Fill;
            canvasHostPanel.Controls.Add(pictureBox1);
            tLPMitteUnten.Controls.Add(canvasHostPanel, 0, 0);

            /* 2. Sag sutun icin 308px genisliginde modern WebView2 yuvasi sutunu */
            modernRightHost = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0), Visible = false };
            tLPRechtsUnten.ColumnCount = 3;
            while (tLPRechtsUnten.ColumnStyles.Count < 3)
                tLPRechtsUnten.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 0f));
            tLPRechtsUnten.Controls.Add(modernRightHost, 2, 0);
        }

        private void InstallConnectionBridge()
        {
            var backend = new WebUI.SerialFormConnectionBackend(() => _serial_form);
            connectionBridge = new WebUI.ConnectionBridge(backend);
            connectionBridge.ConnectedSuccessfully += (s, e) => OnOperatorConnectionSucceeded();
            connectionBridge.CloseRequested += (s, e) => _webconnect_form?.Close();
            connectionBridge.StateChanged += (s, payload) => _webconnect_form?.Post(payload);
        }

        internal void FormOpenWebConnect(string gateMessage = null)
        {
            if (connectionBridge == null) InstallConnectionBridge();
            connectionBridge.PendingGateMessage = gateMessage ?? "";

            if (_webconnect_form == null)
            {
                _webconnect_form = new WebUI.WebPanelForm("Makine Bağlantısı", "connect/index.html")
                {
                    Size = new Size(500, 470),
                    StartPosition = FormStartPosition.CenterParent
                };
                _webconnect_form.FormClosed += (s, a) =>
                {
                    if (!Grbl.isConnected)
                        pendingTransitionToRun = false;
                    connectionBridge.PendingGateMessage = "";
                    _webconnect_form = null;
                };
                _webconnect_form.MessageReceived += (s, json) =>
                {
                    string reply = connectionBridge?.Handle(json);
                    if (reply != null) _webconnect_form?.Post(reply);
                };
                _webconnect_form.Show(this);
            }
            else
            {
                _webconnect_form.Visible = true;
                _webconnect_form.WindowState = FormWindowState.Normal;
                _webconnect_form.BringToFront();
                connectionBridge.PushState();
            }
        }

        private void OnOperatorConnectionSucceeded()
        {
            lastKnownGrblConnected = true;
            RefreshTopBar();
            previewBridge?.PushState();
            editorBridge?.PushState();
            _webrun_bridge?.PushState();
            _webgrbl_bridge?.PushState();
            _webconsole_bridge?.PushState();

            if (pendingTransitionToRun)
            {
                pendingTransitionToRun = false;
                connectionBridge.PendingGateMessage = "";
                _webconnect_form?.Close();
                StartBatchRunFromPreview();
            }
        }

        internal void NotifyConnectionStateTick()
        {
            bool nowConnected = Grbl.isConnected;
            if (nowConnected == lastKnownGrblConnected) return;

            lastKnownGrblConnected = nowConnected;
            if (nowConnected)
            {
                OnOperatorConnectionSucceeded();
            }
            else
            {
                _webrun_bridge?.NotifyConnectionLost();
                previewBridge?.PushState();
                editorBridge?.PushState();
                connectionBridge?.PushState();
                _webgrbl_bridge?.PushState();
                _webconsole_bridge?.PushState();
            }
        }

        private void HandleTopBarModeRequest(UiMode requested)
        {
            if (requested == UiMode.Run && uiMode != UiMode.Run)
            {
                RequestTransitionToRun();
                return;
            }
            if (requested == UiMode.All)
                SaveClassicModePreference(true);
            else if (requested == UiMode.Schemas)
                SaveClassicModePreference(false);

            ApplyMode(requested);
        }

        private void RequestTransitionToRun()
        {
            if (!Grbl.isConnected)
            {
                pendingTransitionToRun = true;
                FormOpenWebConnect("Çalıştırma adımına geçmek için makineye bağlanın — bağlantı kurulduğunda otomatik devam edilecek.");
                return;
            }
            StartBatchRunFromPreview();
        }

        private void StartBatchRunFromPreview()
        {
            EnsureRunBridge();
            string schemaId = previewBridge?.CurrentSchema?.Id ?? "";
            string title = previewBridge?.CurrentSchema?.Name
                ?? (!string.IsNullOrEmpty(previewBridge?.AdHocTitle) ? previewBridge.AdHocTitle : ShortJobTitle());
            int copies = previewBridge != null ? Math.Max(1, previewBridge.PlannedCopies) : 1;
            bool vacuumEnabled = previewBridge?.CurrentSchema?.VacuumEnabled ?? true;

            _webrun_bridge.BasicMode = IsBasicMode;
            _webrun_bridge.BeginBatch(schemaId, title, copies, schemaStore, vacuumEnabled);
            FeedWebRunFlow();
            ApplyMode(UiMode.Run);
        }

        private string ShortJobTitle()
        {
            string path = (lastLoadFile ?? "").Trim();
            if (!string.IsNullOrEmpty(path) && path != NothingLoaded)
            {
                try { return Path.GetFileNameWithoutExtension(path); }
                catch { return path; }
            }
            return !string.IsNullOrEmpty(lastLoadSource) && lastLoadSource != NothingLoaded
                ? lastLoadSource
                : "Üretim İşi";
        }

        /* ---------------- SEMALAR (KUTUPHANE) YUVASI ---------------- */
        private void InstallSchemasDock()
        {
            schemaBridge = new WebUI.SchemaBridge(schemaStore);
            schemaBridge.StateChanged += (s, payload) => schemasDock?.Post(payload);

            schemaBridge.SchemaSelected += (s, id) => OpenSchemaInPreview(id);
            schemaBridge.SchemaEditRequested += (s, id) => OpenExistingSchemaInEditor(id);
            schemaBridge.NewSchemaRequested += (s, e) => OpenNewSchemaInEditor();
            schemaBridge.OpenQuickFileRequested += (s, e) => OpenQuickAdHocFile();
            schemaBridge.ImportZipRequested += (s, e) => ImportSchemasFromZipDialog();
            schemaBridge.ExportZipRequested += (s, id) => ExportSchemaToZipDialog(id);
            schemaBridge.ImportQrRequested += (s, e) => BeginInvoke((Action)(() => FormOpenWebSchemaQr("scan", null)));
            schemaBridge.ExportQrRequested += (s, id) => BeginInvoke((Action)(() => FormOpenWebSchemaQr("export", id)));

            schemasDock = new WebUI.WebPanel("schemas/index.html")
            {
                Dock = DockStyle.Fill,
                Visible = false
            };
            schemasDock.MessageReceived += (s, json) =>
            {
                string reply = schemaBridge?.Handle(json);
                if (reply != null) schemasDock?.Post(reply);
            };
            schemasDock.RuntimeMissing += (s, err) =>
            {
                Logger.Warn(err, "Semalar yuvasi yuklenemedi - WebView2 Runtime yok");
                schemasDock.Visible = false;
            };
        }

        private void ShowSchemasDock(bool visible)
        {
            if (schemasDock == null) return;
            schemasDock.Visible = visible;
            if (!visible) return;

            schemasDock.BringToFront();
            if (schemasDockStarted) { schemaBridge?.PushState(); return; }
            schemasDockStarted = true;
            _ = schemasDock.StartAsync();
        }

        internal void OpenNewSchemaInEditor()
        {
            suppressDirtyOnInternalLoad = true;
            try
            {
                ClearWorkspace();
                editorBridge.BeginNew("Yeni Şema");
            }
            finally
            {
                suppressDirtyOnInternalLoad = false;
            }
            ApplyMode(UiMode.Editor);
        }

        internal void OpenExistingSchemaInEditor(string schemaId)
        {
            if (string.IsNullOrWhiteSpace(schemaId) || !schemaStore.Exists(schemaId))
            {
                OpenNewSchemaInEditor();
                return;
            }

            suppressDirtyOnInternalLoad = true;
            try
            {
                JobSchema schema = editorBridge.BeginEdit(schemaId);
                string gcode = schemaStore.ReadGCode(schema.Id);
                LoadGCodeStringDirect(gcode, schema.Name);
                // NewCodeEnd() icindeki GCodeAnalyze fiducialsCenter'i sifirladigi icin
                // semada kayitli ozel regmark listesini ve sirasini yuklemeden SONRA geri yukle!
                if (schema.Regmarks != null && schema.Regmarks.Count > 0)
                {
                    VisuGCode.fiducialsCenter.Clear();
                    foreach (SchemaRegmarkPoint rm in schema.Regmarks)
                        VisuGCode.fiducialsCenter.Add(new XyPoint(rm.X, rm.Y));
                    pictureBox1.Invalidate();
                }
            }
            finally
            {
                suppressDirtyOnInternalLoad = false;
            }
            editorBridge.IsDirty = false;
            ApplyMode(UiMode.Editor);
        }

        internal void OpenSchemaInPreview(string schemaId)
        {
            suppressDirtyOnInternalLoad = true;
            try
            {
                VisuGCode.fiducialsCenter.Clear();
                previewBridge.LoadSchema(schemaId);
                pictureBox1.Invalidate();
            }
            finally
            {
                suppressDirtyOnInternalLoad = false;
            }

            if (IsBasicMode)
            {
                StartBatchRunFromPreview();
                BeginInvoke((Action)OpenCameraInBasicAlignFlow);
            }
            else
            {
                ApplyMode(UiMode.Preview);
            }

            if (!Grbl.isConnected && connectionBridge != null)
                _ = connectionBridge.TrySilentAutoConnectAsync(2000);
        }

        private void OpenQuickAdHocFile()
        {
            using (var ofd = new OpenFileDialog
            {
                Title = "Tek Seferlik Çizim / Kesim Dosyası Aç",
                Filter = "Desteklenen Çizimler (*.svg;*.dxf;*.plt;*.hpgl;*.gbr;*.nc;*.gcode;*.png;*.jpg)|*.svg;*.dxf;*.plt;*.hpgl;*.gbr;*.nc;*.gcode;*.png;*.jpg|Tüm Dosyalar (*.*)|*.*"
            })
            {
                if (ofd.ShowDialog(this) != DialogResult.OK) return;
                SchemaSettingsSnapshotForQuickFile();
                string ext = Path.GetExtension(ofd.FileName).ToLowerInvariant();
                bool isDeferredGenerator = (ext == ".png" || ext == ".jpg" || ext == ".jpeg" || ext == ".bmp" || ext == ".gif" || ext == ".txt");
                bool prevUseToolList = Properties.Settings.Default.importGCToolListUse;
                Properties.Settings.Default.importGCToolListUse = false;
                try
                {
                    LoadFile(ofd.FileName);
                }
                finally
                {
                    Properties.Settings.Default.importGCToolListUse = prevUseToolList;
                }
                ucToolList?.SyncToolListFromGraphicImmediate();
                ControlCameraForm.SyncDesignRegmarksFromLoadedDrawing(onlyExplicitRegmarks: true);
                pictureBox1.Invalidate();
                if (!isDeferredGenerator || fCTBCode.LinesCount > 1)
                {
                    previewBridge.LoadAdHocJob(Path.GetFileNameWithoutExtension(ofd.FileName), 1);
                    if (IsBasicMode)
                    {
                        StartBatchRunFromPreview();
                        BeginInvoke((Action)OpenCameraInBasicAlignFlow);
                    }
                    else
                    {
                        ApplyMode(UiMode.Preview);
                    }
                }
            }
        }

        private static void SchemaSettingsSnapshotForQuickFile()
        {
            DeviceProfile.SelectedDevice = DeviceSelection.Plotter;
            WebUI.SchemaSettingsSnapshot.SyncPlotterDeviceProfileFromMemory();
        }

        /* ---------------- SEMA DUZENLEYICI YUVALARI ---------------- */
        private void InstallEditorDocks()
        {
            editorBridge = new WebUI.SchemaEditorBridge(schemaStore)
            {
                BasicMode = IsBasicMode,
                ReadCurrentGCode = () => fCTBCode.Text ?? "",
                CaptureThumbnailPng = CaptureCanvasThumbnailPng,
                ReadEstimatedSeconds = () => VisuGCode.gcodeExecutionSeconds,
                AutoDetectRegmarks = () => ControlCameraForm.SyncDesignRegmarksFromLoadedDrawing(onlyExplicitRegmarks: false),
                ReadSelectedCanvasPoint = ReadSelectedRegmarkCandidateFromCanvas
            };

            editorBridge.StateChanged += (s, payload) => PostToEditorDocks(payload);
            editorBridge.RegmarksChanged += (s, e) => pictureBox1.Invalidate();
            editorBridge.AssignSelectedFigureToRegmarkRequested += (s, rmTool) => AssignSelectedFigureToToolInGCode(rmTool);
            editorBridge.UnassignRegmarkFigureRequested += (s, pt) => UnassignRegmarkFigureAtPointInGCode(pt);
            editorBridge.BrowseSourceFileRequested += (s, e) => BrowseSourceFileForEditor();
            editorBridge.OpenGeneratorRequested += (s, kind) => OpenWebGeneratorByKind(kind);
            editorBridge.ReimportRequested += (s, e) => ReimportInEditor();
            editorBridge.TransformRequested += (s, req) => ExecuteSchemaTransform(req);
            editorBridge.ViewToggleRequested += (s, target) => Toggle2DViewOption(target);
            editorBridge.MachineCommandRequested += (s, cmd) => SendCommandsLines(cmd);
            editorBridge.SchemaSaved += (s, saved) =>
            {
                schemaBridge.SelectedId = saved.Id;
                ApplyMode(UiMode.Schemas);
            };
            editorBridge.Cancelled += (s, e) => ApplyMode(UiMode.Schemas);
            editorBridge.ConfirmDiscardRequested += (s, e) =>
            {
                BeginInvoke((Action)(() =>
                {
                    if (ShowWebConfirmDialog(
                        "Kaydedilmemiş Değişiklikler",
                        "Bu şemada kaydedilmemiş değişiklikler var. Kaydetmeden çıkarsanız yaptığınız değişiklikler geri alınacak.",
                        "Değişiklikleri At ve Çık",
                        "Düzenlemeye Devam Et",
                        danger: true))
                    {
                        editorBridge.IsDirty = false;
                        ApplyMode(UiMode.Schemas);
                    }
                }));
            };
            editorBridge.OpenToolDefaultsRequested += (s, e) => BeginInvoke((Action)FormOpenWebToolDefaults);
            editorBridge.PromptSaveAsRequested += (s, suggested) =>
            {
                BeginInvoke((Action)(() =>
                {
                    string chosen = ShowWebPromptDialog(
                        "Yeni Şema Olarak Kaydet",
                        "Yeni Şema Adı",
                        suggested,
                        "Kaydet",
                        "Vazgeç");
                    if (!string.IsNullOrWhiteSpace(chosen))
                    {
                        JobSchema saved = editorBridge.SaveToStore(saveAsNew: true, overrideName: chosen.Trim());
                        if (saved != null)
                        {
                            schemaBridge.SelectedId = saved.Id;
                            ApplyMode(UiMode.Schemas);
                        }
                    }
                }));
            };

            editorHeaderDock = NewEditorDock("header", DockStyle.Top, 46);
            editorToolbarDock = NewEditorDock("toolbar", DockStyle.Top, 42);
            editorLeftDock = NewEditorDock("left", DockStyle.Fill, 0);
            editorRightDock = NewEditorDock("right", DockStyle.Fill, 0);

            canvasHostPanel.Controls.Add(editorToolbarDock);
            pictureBox1.BringToFront();

            splitContainer1.Panel1.Controls.Add(editorLeftDock);
            modernRightHost.Controls.Add(editorRightDock);
        }

        private WebUI.WebPanel NewEditorDock(string panel, DockStyle dockStyle, int height)
        {
            var dock = new WebUI.WebPanel("editor/index.html?panel=" + panel)
            {
                Dock = dockStyle,
                Visible = false
            };
            if (height > 0) dock.Height = height;

            dock.MessageReceived += (s, json) =>
            {
                string reply = editorBridge?.Handle(json);
                if (reply != null) PostToEditorDocks(reply);
                RefreshTopBar();
            };
            dock.RuntimeMissing += (s, err) =>
            {
                Logger.Warn(err, "Duzenleyici yuvasi yuklenemedi ({0})", panel);
                dock.Visible = false;
            };
            return dock;
        }

        private void PostToEditorDocks(string payload)
        {
            editorHeaderDock?.Post(payload);
            editorToolbarDock?.Post(payload);
            editorLeftDock?.Post(payload);
            editorRightDock?.Post(payload);
        }

        private void ShowEditorDocks(bool visible)
        {
            if (editorLeftDock == null) return;

            editorHeaderDock.Visible = visible;
            editorToolbarDock.Visible = visible;
            editorLeftDock.Visible = visible;
            editorRightDock.Visible = visible;

            if (visible)
            {
                editorLeftDock.BringToFront();
                editorRightDock.BringToFront();
                pictureBox1.BringToFront();
            }

            if (!visible) return;

            if (editorDocksStarted) { editorBridge?.PushState(); return; }
            editorDocksStarted = true;
            _ = editorHeaderDock.StartAsync();
            _ = editorToolbarDock.StartAsync();
            _ = editorLeftDock.StartAsync();
            _ = editorRightDock.StartAsync();
        }

        private void BrowseSourceFileForEditor()
        {
            using (var ofd = new OpenFileDialog
            {
                Title = "Şema Kaynak Dosyasını Seç",
                Filter = "Vektör & Çizim (*.svg;*.dxf;*.plt;*.hpgl;*.gbr;*.drl;*.csv;*.png;*.jpg;*.bmp;*.nc;*.gcode)|*.svg;*.dxf;*.plt;*.hpgl;*.gbr;*.drl;*.csv;*.png;*.jpg;*.bmp;*.nc;*.gcode|Tüm Dosyalar (*.*)|*.*"
            })
            {
                if (ofd.ShowDialog(this) != DialogResult.OK) return;
                string selected = ofd.FileName;
                editorBridge.SourceFilePath = selected;
                editorBridge.SourceTypeLabel = Path.GetExtension(selected).TrimStart('.').ToUpperInvariant();
                if (string.IsNullOrWhiteSpace(editorBridge.SchemaName) || editorBridge.SchemaName == "Yeni Şema")
                    editorBridge.SchemaName = Path.GetFileNameWithoutExtension(selected);

                WebUI.SchemaSettingsSnapshot.SyncPlotterDeviceProfileFromMemory();
                // Yeni dosya yuklenirken eski tek-aracli listeye sikistirmamasi icin
                // importGCToolListUse gecici kapatilir ve XML gruplarindan tum katmanlar aninda olusturulur.
                bool prevUseToolList = Properties.Settings.Default.importGCToolListUse;
                Properties.Settings.Default.importGCToolListUse = false;
                try
                {
                    LoadFile(selected);
                }
                finally
                {
                    Properties.Settings.Default.importGCToolListUse = prevUseToolList;
                }
                ucToolList?.SyncToolListFromGraphicImmediate();
                editorBridge.MarkExternalGraphicLoaded(selected, editorBridge.SourceTypeLabel);
                ControlCameraForm.SyncDesignRegmarksFromLoadedDrawing(onlyExplicitRegmarks: true);
                pictureBox1.Invalidate();
                editorBridge.IsDirty = true;
                editorBridge.PushState();
                RefreshTopBar();
            }
        }

        private void ReimportInEditor()
        {
            var preservedRegmarks = editorBridge.HasManualRegmarkEdits
                ? new List<XyPoint>(VisuGCode.fiducialsCenter)
                : null;
            string previousCode = fCTBCode.Text ?? "";
            List<string> preservedGroups = WebUI.GeneratorLayerHelper.ExtractAddedGeneratorGroups(previousCode);

            if (!string.IsNullOrWhiteSpace(editorBridge.SourceFilePath) && File.Exists(editorBridge.SourceFilePath))
            {
                LoadFile(editorBridge.SourceFilePath);
            }
            else if (!string.IsNullOrWhiteSpace(lastLoadFile) && File.Exists(lastLoadFile))
            {
                ReStartConvertFileFromSetup(this, EventArgs.Empty);
            }
            else if (fCTBCode.LinesCount > 1)
            {
                // Kaynak cizim dosyasi olmayan (yalnizca sekil/G-code) semalarda
                // katman renklerini mevcut G-code uzerinde guncelle.
                string recolored = WebUI.GeneratorLayerHelper.SyncToolColorsInGCode(previousCode);
                if (!string.Equals(recolored, previousCode, StringComparison.Ordinal))
                {
                    SetFctbCodeText(recolored);
                    NewCodeEnd();
                }
                editorBridge.PushState();
                return;
            }
            else
            {
                ShowWebNotice(
                    "Kaynak Çizim Dosyası Yok",
                    "Bu şemanın kayıtlı kaynak çizim dosyası bulunmuyor (örneğin yalnızca G-code olarak veya eski bir kayıtla oluşturulmuş olabilir). Ayarları yeni bir çizime uygulamak için 'Dosya Seç' düğmesini kullanın.",
                    "warning");
                editorBridge.PushState();
                return;
            }

            // Yeniden ice aktarma sonrasinda:
            // 1) Sonradan eklenmis Sekil/Metin/Barkod gruplarini geri koy (silinmesin)
            // 2) Katman renk degisikliklerini 2D kanvas PenColor etiketlerine yansit
            string currentCode = fCTBCode.Text ?? "";
            string merged = preservedGroups.Count > 0
                ? WebUI.GeneratorLayerHelper.ReinsertGeneratorGroups(currentCode, preservedGroups)
                : currentCode;
            merged = WebUI.GeneratorLayerHelper.SyncToolColorsInGCode(merged);

            if (!string.Equals(merged, currentCode, StringComparison.Ordinal))
            {
                SetFctbCodeText(merged);
                NewCodeEnd();
            }

            if (preservedRegmarks != null)
            {
                VisuGCode.fiducialsCenter = preservedRegmarks;
            }
            else if (!editorBridge.HasManualRegmarkEdits)
            {
                ControlCameraForm.SyncDesignRegmarksFromLoadedDrawing(onlyExplicitRegmarks: true);
            }
            pictureBox1.Invalidate();
            editorBridge.PushState();
        }

        private void OpenWebGeneratorByKind(string kind)
        {
            switch (kind)
            {
                case "text": FormOpenWebText(this, EventArgs.Empty); break;
                case "barcode": FormOpenWebBarcode(this, EventArgs.Empty); break;
                case "shape": FormOpenWebShape(this, EventArgs.Empty); break;
                case "image": FormOpenWebImage(this, EventArgs.Empty); break;
            }
        }

        /* ---------------- ONIZLEME YUVALARI ---------------- */
        private void InstallPreviewDocks()
        {
            previewBridge = new WebUI.PreviewBridge(schemaStore)
            {
                ReadCurrentGCode = () => fCTBCode.Text ?? "",
                CaptureThumbnailPng = CaptureCanvasThumbnailPng,
                ReadEstimatedSeconds = () => VisuGCode.gcodeExecutionSeconds
            };

            previewBridge.StateChanged += (s, payload) => PostToPreviewDocks(payload);
            previewBridge.BackToSchemasRequested += (s, e) => ApplyMode(UiMode.Schemas);
            previewBridge.EditInEditorRequested += (s, schemaId) =>
            {
                if (!string.IsNullOrEmpty(schemaId) && schemaStore.Exists(schemaId))
                    OpenExistingSchemaInEditor(schemaId);
                else
                {
                    editorBridge.BeginNew(previewBridge.AdHocTitle);
                    ApplyMode(UiMode.Editor);
                }
            };
            previewBridge.OpenConnectionRequested += (s, e) => FormOpenWebConnect(null);
            previewBridge.OpenCameraRequested += (s, e) => CameraToolStripMenuItem_Click(this, EventArgs.Empty);
            previewBridge.OpenMachineLimitsRequested += (s, e) => BeginInvoke((Action)FormOpenWebMachineLimits);
            WebUI.SettingsBridge.MachineLimitsChanged += (s, e) =>
            {
                if (IsDisposed) return;
                BeginInvoke((Action)(() =>
                {
                    UpdateMenuChecker();
                    VisuGCode.DrawMachineLimit();
                    pictureBox1.Invalidate();
                    previewBridge?.PushState();
                    _webrun_bridge?.PushState();
                }));
            };
            previewBridge.ProceedToRunRequested += (s, e) => RequestTransitionToRun();
            previewBridge.GCodeReloadedFromSchema += (s, code) =>
            {
                LoadGCodeStringDirect(code, previewBridge.CurrentSchema?.Name ?? "Şema");
            };
            previewBridge.MachineCommandRequested += (s, cmd) => SendCommandsLines(cmd);
            previewBridge.QuickTransformRequested += (s, act) =>
            {
                ExecuteSchemaTransform(new WebUI.SchemaTransformRequest { Action = act });
                previewBridge.PushState();
            };

            previewLeftDock = NewPreviewDock("left", DockStyle.Fill, 0);
            previewRightDock = NewPreviewDock("right", DockStyle.Fill, 0);
            previewFooterDock = NewPreviewDock("footer", DockStyle.Bottom, 52);

            splitContainer1.Panel1.Controls.Add(previewLeftDock);
            modernRightHost.Controls.Add(previewRightDock);
        }

        private WebUI.WebPanel NewPreviewDock(string panel, DockStyle dockStyle, int height)
        {
            var dock = new WebUI.WebPanel("preview/index.html?panel=" + panel)
            {
                Dock = dockStyle,
                Visible = false
            };
            if (height > 0) dock.Height = height;

            dock.MessageReceived += (s, json) =>
            {
                string reply = previewBridge?.Handle(json);
                if (reply != null) PostToPreviewDocks(reply);
                RefreshTopBar();
            };
            dock.RuntimeMissing += (s, err) =>
            {
                Logger.Warn(err, "Onizleme yuvasi yuklenemedi ({0})", panel);
                dock.Visible = false;
            };
            return dock;
        }

        private void PostToPreviewDocks(string payload)
        {
            previewLeftDock?.Post(payload);
            previewRightDock?.Post(payload);
            previewFooterDock?.Post(payload);
        }

        private void ShowPreviewDocks(bool visible)
        {
            if (previewLeftDock == null) return;

            previewLeftDock.Visible = visible;
            previewRightDock.Visible = visible;
            previewFooterDock.Visible = visible;

            if (visible)
            {
                previewLeftDock.BringToFront();
                previewRightDock.BringToFront();
            }

            if (!visible) return;

            if (previewDocksStarted) { previewBridge?.PushState(); return; }
            previewDocksStarted = true;
            _ = previewLeftDock.StartAsync();
            _ = previewRightDock.StartAsync();
            _ = previewFooterDock.StartAsync();
        }

        /* ---------------- HAZIRLIK & CALISTIRMA YUVALARI ---------------- */
        private void InstallPrepareDocks()
        {
            prepareBridge = new WebUI.PrepareBridge();
            prepareBridge.ReimportNeeded += ReStartConvertFileFromSetup;
            prepareBridge.SwitchToRun += (s, e) => RequestTransitionToRun();
            prepareBridge.StateChanged += (s, payload) => PostToPrepareDocks(payload);

            leftDock = NewPrepareDock("layers");
            rightDock = NewPrepareDock("properties");

            splitContainer1.Panel1.Controls.Add(leftDock);

            tLPRechtsUntenRechts.RowCount += 1;
            tLPRechtsUntenRechts.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            tLPRechtsUntenRechts.Controls.Add(rightDock, 0, tLPRechtsUntenRechts.RowCount - 1);

            splitContainer1.Panel1.Resize += (s, e) => SizePrepareDocks();
            tLPRechtsUnten.Resize += (s, e) => SizePrepareDocks();
            SizePrepareDocks();
        }

        private WebUI.WebPanel NewPrepareDock(string panel)
        {
            WebUI.WebPanel dock = new WebUI.WebPanel(
                "prepare/index.html?embed=1&panel=" + panel)
            {
                Dock = DockStyle.Top,
                Visible = false
            };

            dock.MessageReceived += (s, json) =>
            {
                string reply = prepareBridge?.Handle(json);
                if (reply != null) PostToPrepareDocks(reply);
            };
            dock.RuntimeMissing += (s, err) =>
            {
                Logger.Warn(err, "Hazirlik yuvasi yuklenemedi ({0}) - WebView2 Runtime yok", panel);
                dock.Visible = false;
            };
            return dock;
        }

        private void PostToPrepareDocks(string payload)
        {
            leftDock?.Post(payload);
            rightDock?.Post(payload);
        }

        private void ShowPrepareDocks(bool visible)
        {
            if (leftDock == null) return;

            leftDock.Visible = rightDock.Visible = visible;
            if (!visible) return;

            SizePrepareDocks();
            if (prepareDocksStarted) { RefreshPrepareDocks(); return; }

            prepareDocksStarted = true;
            _ = leftDock.StartAsync();
            _ = rightDock.StartAsync();
        }

        internal void RefreshPrepareDocks()
        {
            if (leftDock == null || !leftDock.Visible || !prepareDocksStarted) return;
            prepareBridge?.PushState();
        }

        private void SizePrepareDocks()
        {
            if (leftDock == null) return;

            SetHeight(leftDock, Math.Max(LeftDockMinHeight,
                (int)(splitContainer1.Panel1.ClientSize.Height * LeftDockShare)));
            SetHeight(rightDock, Math.Max(RightDockMinHeight,
                (int)(tLPRechtsUnten.ClientSize.Height * RightDockShare)));
        }

        private static void SetHeight(Control control, int height)
        {
            if (control.Height != height) control.Height = height;
        }

        private void InstallRunDock()
        {
            EnsureRunBridge();

            _webrun_bridge.BackToSchemasRequested += (s, e) => ApplyMode(UiMode.Schemas);
            _webrun_bridge.BackToPreviewRequested += (s, e) => ApplyMode(UiMode.Preview);
            _webrun_bridge.OpenConnectionRequested += (s, e) => FormOpenWebConnect(null);
            _webrun_bridge.OpenCameraRequested += (s, e) =>
            {
                CameraToolStripMenuItem_Click(this, EventArgs.Empty);
                if (IsBasicMode && _camera_form != null)
                {
                    _camera_form.SetBasicMode(true);
                    _camera_form.PrepareForBasicCameraAlign();
                }
            };
            _webrun_bridge.RestartBatchRequested += (s, e) => RestartRunFlowFromCamera();
            _webrun_bridge.AdaptiveRegistrationRequested += (s, markCount) =>
            {
                CameraToolStripMenuItem_Click(this, EventArgs.Empty);
                _camera_form?.TriggerAdaptiveAlignment(markCount);
            };

            runDock = new WebUI.WebPanel("run/index.html?panel=left")
            {
                Dock = DockStyle.Fill,
                Visible = false
            };
            runDock.MessageReceived += (s, json) =>
            {
                string reply = _webrun_bridge?.Handle(json);
                if (reply != null) PostToRunDocks(reply);
            };
            runDock.RuntimeMissing += (s, err) =>
            {
                Logger.Warn(err, "Calistirma sol yuvasi yuklenemedi");
                runDock.Visible = false;
            };

            runRightDock = new WebUI.WebPanel("run/index.html?panel=right")
            {
                Dock = DockStyle.Fill,
                Visible = false
            };
            runRightDock.MessageReceived += (s, json) =>
            {
                string reply = _webrun_bridge?.Handle(json);
                if (reply != null) PostToRunDocks(reply);
            };
            runRightDock.RuntimeMissing += (s, err) =>
            {
                Logger.Warn(err, "Calistirma joystick yuvasi yuklenemedi");
                runRightDock.Visible = false;
            };

            splitContainer1.Panel1.Controls.Add(runDock);
            modernRightHost.Controls.Add(runRightDock);
        }

        internal void PostToRunDocks(string payload)
        {
            _webrun_form?.Post(payload);
            runDock?.Post(payload);
            runRightDock?.Post(payload);
        }

        private void ShowRunDock(bool visible)
        {
            if (runDock == null) return;

            runDock.Visible = visible;
            runRightDock.Visible = visible;

            if (visible)
            {
                runDock.BringToFront();
                runRightDock.BringToFront();
            }

            if (!visible) return;

            FeedWebRunFlow();

            if (!runDockStarted)
            {
                runDockStarted = true;
                _ = runDock.StartAsync();
            }
            if (!runRightDockStarted)
            {
                runRightDockStarted = true;
                _ = runRightDock.StartAsync();
            }
            if (runDockStarted && runRightDockStarted)
                _webrun_bridge?.PushState();
        }

        /* ---------------- YARDIMCI ISLEMLER (G-CODE, DONUSUM, KUCUK RESIM) ---------------- */
        private void LoadGCodeStringDirect(string gcode, string label)
        {
            UnDo.Clear();
            NewCodeStart(false);
            SetFctbCodeText(gcode ?? "");
            lastLoaded = label ?? "Şema";
            lastLoadSource = label ?? "Şema";
            lastLoadFile = "";
            showPaths = true;
            NewCodeEnd();
            if (VisuGCode.fiducialsCenter.Count == 0)
                ControlCameraForm.SyncDesignRegmarksFromLoadedDrawing(onlyExplicitRegmarks: true);
            fCTBCode.Refresh();
            FoldBlocks1();
            ZoomToFitCanvas();
            pictureBox1.Invalidate();
        }

        private static bool TryGetFigureCenter(XmlMarker.BlockData fig, out XyPoint center)
        {
            center = new XyPoint();
            if (fig == null || fig.LineStart <= 0 || fig.LineEnd < fig.LineStart) return false;

            var dim = new Helper.Dimensions();
            XyPoint? arcCenter = null;
            foreach (CoordByLine cl in VisuGCode.coordList)
            {
                if (cl.lineNumber < fig.LineStart || cl.lineNumber > fig.LineEnd) continue;
                if (cl.actualG == 0) continue;
                dim.SetDimensionXY(cl.actualPos.X, cl.actualPos.Y);
                if (cl.isArc && !arcCenter.HasValue)
                {
                    foreach (CenterByLine cbl in VisuGCode.centerList)
                    {
                        if (cbl.lineNumber == cl.lineNumber)
                        {
                            arcCenter = (XyPoint)cbl.center;
                            break;
                        }
                    }
                }
            }

            if (arcCenter.HasValue)
            {
                center = arcCenter.Value;
                return true;
            }
            if (dim.IsXYSet())
            {
                center = dim.GetCenter();
                return true;
            }
            return false;
        }

        private XyPoint? ReadSelectedRegmarkCandidateFromCanvas()
        {
            // Eger 2D kanvasta bir sekil (<Figure>) seciliyse tam merkezini don (G2/G3 tam dairelerde arc merkezi!);
            // degilse tiklanan PosMarker'i don
            XmlMarker.BlockData fig = XmlMarker.lastFigure;
            if (fig != null && VisuGCode.selectedFigureInfo.Length > 0 && TryGetFigureCenter(fig, out XyPoint c))
                return c;
            return new XyPoint(Grbl.PosMarker.X, Grbl.PosMarker.Y);
        }

        private void AssignSelectedFigureToToolInGCode(ToolProperty rmTool)
        {
            if (rmTool == null || fCTBCode.LinesCount <= 1) return;
            XmlMarker.BlockData fig = XmlMarker.lastFigure;
            if (fig == null || fig.LineStart <= 0 || fig.LineStart >= fCTBCode.LinesCount || VisuGCode.selectedFigureInfo.Length == 0)
                return;

            string hex = ColorTranslator.ToHtml(rmTool.GroupColor).TrimStart('#');
            string line = fCTBCode.GetLineText(fig.LineStart);
            if (line.IndexOf("<Figure", StringComparison.OrdinalIgnoreCase) < 0) return;

            string updated = ReplaceOrInsertXmlAttr(line, "PenColor", hex);
            updated = ReplaceOrInsertXmlAttr(updated, "Layer", "Regmark");
            if (!string.Equals(updated, line, StringComparison.Ordinal))
            {
                string[] allLines = fCTBCode.Text.Replace("\r\n", "\n").Split('\n');
                if (fig.LineStart < allLines.Length)
                {
                    var savedMarks = new List<XyPoint>(VisuGCode.fiducialsCenter);
                    allLines[fig.LineStart] = updated;
                    SetFctbCodeText(string.Join("\r\n", allLines));
                    NewCodeEnd();
                    VisuGCode.fiducialsCenter = savedMarks;
                    pictureBox1.Invalidate();
                }
            }
        }

        private void UnassignRegmarkFigureAtPointInGCode(XyPoint targetPt)
        {
            if (fCTBCode.LinesCount <= 1) return;
            ToolProperty fallbackTool = null;
            foreach (ToolProperty tp in ToolList.toolListArray)
            {
                if (tp != null && !string.Equals(tp.ToolType, "regmark", StringComparison.OrdinalIgnoreCase))
                { fallbackTool = tp; break; }
            }
            string fallbackHex = fallbackTool != null ? ColorTranslator.ToHtml(fallbackTool.GroupColor).TrimStart('#') : "1f1e1c";

            string[] allLines = fCTBCode.Text.Replace("\r\n", "\n").Split('\n');
            bool changed = false;
            foreach (XmlMarker.BlockData fig in XmlMarker.listFigures)
            {
                if (fig == null || fig.LineStart <= 0 || fig.LineStart >= allLines.Length) continue;
                if (!TryGetFigureCenter(fig, out XyPoint c)) continue;
                if (Math.Abs(c.X - targetPt.X) > 1.0 || Math.Abs(c.Y - targetPt.Y) > 1.0) continue;

                string line = allLines[fig.LineStart];
                if (line.IndexOf("<Figure", StringComparison.OrdinalIgnoreCase) < 0) continue;
                string updated = ReplaceOrInsertXmlAttr(line, "PenColor", fallbackHex);
                updated = ReplaceOrInsertXmlAttr(updated, "Layer", fallbackTool != null ? fallbackTool.ToolName : "Cut");
                if (!string.Equals(updated, line, StringComparison.Ordinal))
                {
                    allLines[fig.LineStart] = updated;
                    changed = true;
                }
            }
            if (changed)
            {
                var savedMarks = new List<XyPoint>(VisuGCode.fiducialsCenter);
                SetFctbCodeText(string.Join("\r\n", allLines));
                NewCodeEnd();
                VisuGCode.fiducialsCenter = savedMarks;
                pictureBox1.Invalidate();
            }
        }

        private static string ReplaceOrInsertXmlAttr(string line, string attrName, string attrVal)
        {
            string pattern = attrName + "=\"[^\"]*\"";
            if (System.Text.RegularExpressions.Regex.IsMatch(line, pattern, System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                return System.Text.RegularExpressions.Regex.Replace(line, pattern, attrName + "=\"" + attrVal + "\"", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            int idx = line.LastIndexOf('>');
            if (idx > 0)
                return line.Insert(idx, " " + attrName + "=\"" + attrVal + "\" ");
            return line;
        }

        private void SendCommandsLines(string rawCommands)
        {
            if (string.IsNullOrWhiteSpace(rawCommands) || !Grbl.isConnected) return;
            foreach (string part in rawCommands.Split(new[] { ';', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string cmd = part.Trim();
                if (cmd.Length > 0) SendCommand(cmd);
            }
        }

        private void ExecuteSchemaTransform(WebUI.SchemaTransformRequest req)
        {
            if (req == null || isStreaming) return;
            if (req.Action == "fit")
            {
                ZoomToFitCanvas();
                return;
            }
            if (fCTBCode.LinesCount <= 1) return;

            switch (req.Action)
            {
                case "undo":
                    UnDoToolStripMenuItem_Click(this, EventArgs.Empty);
                    break;
                case "redo":
                    RedoLastTransform();
                    break;
                case "mirrorX":
                    MirrorXToolStripMenuItem_Click(this, EventArgs.Empty);
                    break;
                case "mirrorY":
                    MirrorYToolStripMenuItem_Click(this, EventArgs.Empty);
                    break;
                case "rotCW":
                    Rotate90ToolStripMenuItem_Click(this, EventArgs.Empty);
                    break;
                case "rotCCW":
                    Rotate90ToolStripMenuItem1_Click(this, EventArgs.Empty);
                    break;
                case "rot180":
                    Rotate180ToolStripMenuItem_Click(this, EventArgs.Empty);
                    break;
                case "scaleMm":
                    {
                        double oldW = VisuGCode.xyzSize.dimx;
                        double oldH = VisuGCode.xyzSize.dimy;
                        if (oldW > 0.001 && oldH > 0.001 && req.ValueX > 0 && req.ValueY > 0)
                        {
                            double pctX = 100.0 * req.ValueX / oldW;
                            double pctY = 100.0 * req.ValueY / oldH;
                            if (VisuGCode.ContainsG2G3Command() && Math.Abs(pctX - pctY) > 0.05)
                            {
                                TransformStart("Replace G2 / G3");
                                fCTBCode.Text = VisuGCode.ReplaceG23();
                                TransformEnd();
                            }
                            TransformStart("Scale");
                            fCTBCode.Text = VisuGCode.TransformGCodeScale(pctX, pctY, useOrigin.Checked);
                            TransformEnd();
                        }
                        break;
                    }
                case "origin":
                    if (req.OriginCorner >= 1 && req.OriginCorner <= 9)
                    {
                        TransformStart("Apply Offset");
                        zoomFactor = 1;
                        double refX = (double)Properties.Settings.Default.importGraphicOffsetOriginX;
                        double refY = (double)Properties.Settings.Default.importGraphicOffsetOriginY;
                        fCTBCode.Text = VisuGCode.TransformGCodeOffset(-refX, -refY, VisuGCode.GetTranslate(req.OriginCorner));
                        TransformEnd();
                    }
                    break;
            }

            ControlCameraForm.SyncDesignRegmarksFromLoadedDrawing(onlyExplicitRegmarks: true);
            pictureBox1.Invalidate();
        }

        private void Toggle2DViewOption(string target)
        {
            switch (target)
            {
                case "ruler":
                    toolStripViewRuler.Checked = !toolStripViewRuler.Checked;
                    UpdatePathDisplay(this, EventArgs.Empty);
                    break;
                case "penup":
                    toolStripViewPenUp.Checked = !toolStripViewPenUp.Checked;
                    UpdatePathDisplay(this, EventArgs.Empty);
                    break;
                case "limits":
                    toolStripViewMachine.Checked = !toolStripViewMachine.Checked;
                    UpdatePathDisplay(this, EventArgs.Empty);
                    break;
                case "fit":
                    ZoomToFitCanvas();
                    break;
            }
        }

        private void ZoomToFitCanvas()
        {
            zoomFactor = 1.00f;
            pBoxTransform.Reset();
            pictureBox1.Invalidate();
        }

        internal byte[] CaptureCanvasThumbnailPng()
        {
            try
            {
                int srcW = Math.Max(64, pictureBox1.Width);
                int srcH = Math.Max(64, pictureBox1.Height);
                using (var full = new Bitmap(srcW, srcH))
                {
                    pictureBox1.DrawToBitmap(full, new Rectangle(0, 0, srcW, srcH));
                    const int thumbW = 360;
                    const int thumbH = 220;
                    using (var scaled = new Bitmap(thumbW, thumbH))
                    using (Graphics g = Graphics.FromImage(scaled))
                    using (var ms = new MemoryStream())
                    {
                        g.Clear(TokenBg);
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.SmoothingMode = SmoothingMode.HighQuality;

                        float ratio = Math.Min((float)thumbW / srcW, (float)thumbH / srcH);
                        int drawW = Math.Max(1, (int)(srcW * ratio));
                        int drawH = Math.Max(1, (int)(srcH * ratio));
                        int offX = (thumbW - drawW) / 2;
                        int offY = (thumbH - drawH) / 2;

                        g.DrawImage(full, new Rectangle(offX, offY, drawW, drawH));
                        scaled.Save(ms, ImageFormat.Png);
                        return ms.ToArray();
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "Kucuk resim uretilemedi");
                return null;
            }
        }

        internal void RefreshOperatorDocksAfterCodeChange()
        {
            if (!suppressDirtyOnInternalLoad)
            {
                if (uiMode == UiMode.Editor && editorBridge != null)
                {
                    editorBridge.IsDirty = true;
                    editorBridge.PushState();
                }
                else if (uiMode == UiMode.Preview && previewBridge != null)
                {
                    previewBridge.MarkTemporaryChange();
                }
            }
            else
            {
                editorBridge?.PushState();
                previewBridge?.PushState();
            }
            RefreshTopBar();
        }

        private void BroadcastThemeToWebPanels(string theme)
        {
            string payload = "{\"type\":\"theme\",\"theme\":\"" + (theme == "dark" ? "dark" : "te") + "\"}";
            topBar?.Post(payload);
            schemasDock?.Post(payload);
            PostToEditorDocks(payload);
            PostToPreviewDocks(payload);
            PostToPrepareDocks(payload);
            PostToRunDocks(payload);
            _webconnect_form?.Post(payload);
            _webtools_form?.Post(payload);
            _webgrbl_form?.Post(payload);
            _webconsole_form?.Post(payload);
            _webimage_form?.Post(payload);
            _webtext_form?.Post(payload);
            _webbarcode_form?.Post(payload);
            _webshape_form?.Post(payload);
            _webcoords_form?.Post(payload);
            _websettings_form?.Post(payload);
        }

        /* ---------------- KIP UYGULAMA VE UST BANT SENKRONU ---------------- */
        private static UiMode ParseMode(string mode)
        {
            switch (mode)
            {
                case "schemas": return UiMode.Schemas;
                case "editor": return UiMode.Editor;
                case "preview": return UiMode.Preview;
                case "prepare": return UiMode.Prepare;
                case "run": return UiMode.Run;
                default: return UiMode.All;
            }
        }

        private static string ModeName(UiMode mode)
        {
            switch (mode)
            {
                case UiMode.Schemas: return "schemas";
                case UiMode.Editor: return "editor";
                case UiMode.Preview: return "preview";
                case UiMode.Prepare: return "prepare";
                case UiMode.Run: return "run";
                default: return "all";
            }
        }

        internal void RefreshTopBar()
        {
            if (topBarBridge == null) return;
            topBarBridge.Mode = ModeName(uiMode);
            topBarBridge.BasicMode = IsBasicMode;
            topBarBridge.Theme = ActiveWebTheme;
            topBarBridge.ConnectionEndpoint = _serial_form != null ? _serial_form.CurrentEndpointSummary : "";

            List<string> devices = new List<string>();
            foreach (TabPage page in tC_RouterPlotterLaser.TabPages)
                devices.Add(page.Text.Trim().Trim('-').Trim());

            topBarBridge.Devices = devices;
            topBarBridge.DeviceIndex = tC_RouterPlotterLaser.SelectedIndex;

            string path = (lastLoadFile ?? "").Trim();
            topBarBridge.FilePath = string.IsNullOrEmpty(lastLoaded) ? null
                : (path.Length > 0 && path != NothingLoaded) ? path : lastLoadSource;

            if (uiMode == UiMode.Editor && editorBridge != null)
            {
                topBarBridge.ActiveSchemaId = editorBridge.EditingSchemaId;
                topBarBridge.ActiveSchemaName = editorBridge.SchemaName;
                topBarBridge.IsDirty = editorBridge.IsDirty;
            }
            else if ((uiMode == UiMode.Preview || uiMode == UiMode.Run) && previewBridge != null)
            {
                topBarBridge.ActiveSchemaId = previewBridge.CurrentSchema?.Id ?? "";
                topBarBridge.ActiveSchemaName = previewBridge.CurrentSchema?.Name ?? previewBridge.AdHocTitle;
                topBarBridge.IsDirty = previewBridge.HasTemporaryChanges;
            }
            else
            {
                topBarBridge.ActiveSchemaId = "";
                topBarBridge.ActiveSchemaName = "";
                topBarBridge.IsDirty = false;
            }

            topBarBridge.CanPreview = fCTBCode.LinesCount > 1 || previewBridge?.CurrentSchema != null;
            topBarBridge.PushState();
        }

        private void ApplyMode(UiMode mode)
        {
            uiMode = mode;
            Properties.Settings.Default.guiMainMode = (int)mode;

            bool isAll = mode == UiMode.All;
            bool isPrepare = mode == UiMode.Prepare;
            bool isSchemas = mode == UiMode.Schemas;
            bool isEditor = mode == UiMode.Editor;
            bool isPreview = mode == UiMode.Preview;
            bool isRun = mode == UiMode.Run;
            bool usesModernRight = isEditor || isPreview || isRun;

            SuspendLayout();
            try
            {
                /* Ust eski WinForms menuStrip1 ve alt eski statusStrip1 ("Check for new...")
                 * modern operator gorunumlerinde tamamen gizlenir; yalnizca Klasik (Tumu) kipte aciktir. */
                menuStrip1.Visible = isAll;
                statusStrip1.Visible = isAll;
                pictureBox1.ContextMenuStrip = isAll ? cmsPictureBox : null;

                /* 1. Tam ekran Semalar katalog kipi vs Calisma alani */
                splitContainer1.Visible = !isSchemas;
                ShowSchemasDock(isSchemas);

                /* 2. Sol sutun: modern yuvalarda native tLPLinks gizlenir */
                bool showNativeLeft = isAll || isPrepare;
                tLPLinks.Visible = showNativeLeft;
                SetLeftRow(RowStreaming, ucStreaming, isAll);
                SetLeftRow(RowOverrides, ucOverrides, isAll);
                SetLeftRow(RowFlowControl, ucFlowControl, isAll);
                SetLeftRow(RowSetOffset, ucSetOffset, isAll || isPrepare);

                ShowPrepareDocks(isPrepare);
                ShowEditorDocks(isEditor);
                ShowPreviewDocks(isPreview);
                ShowRunDock(isRun);

                /* 3. Ust Serit (tLPRechtsOben) & Tanitim Resmi */
                bool toolBand = isAll;
                if (!toolBand && ReferenceEquals(pictureBox1.BackgroundImage, promoBackground)
                    && promoBackground != null)
                {
                    pictureBox1.BackgroundImage = null;
                    promoHidden = true;
                }
                else if (toolBand && promoHidden)
                {
                    if (string.IsNullOrEmpty(lastLoaded) && (zundBedBgImage == null || !Properties.Settings.Default.machineLimitsShow))
                        pictureBox1.BackgroundImage = promoBackground;
                    promoHidden = false;
                }
                tLPRechtsOben.Visible = toolBand;
                tLPRechts.RowStyles[0].Height = toolBand ? toolBandHeight : 0;

                /* 4. Orta Kanvas altindaki eski radyolar / URL satiri yalnizca Tumu'de */
                tLPMitteUnten1Zeile.Visible = isAll;
                CbAddGraphic.Visible = isAll;
                tBURL.Visible = isAll;

                /* 5. Sag sutun: Editor / Preview / Run kiplerinde pencere genisligine duyarli sutun acilir */
                tLPRechtsUntenRechts.Visible = isAll || isPrepare;
                modernRightHost.Visible = usesModernRight;
                AdaptModernColumnWidths();

                ucdro.Visible = toolBand;
                ucJogControlAll.Visible = isAll;
                ucMoveToZero.Visible = isAll;
                ucSetCoordinateSystem.Visible = isAll;
                ucMoveToGraphic.Visible = isAll || isPrepare;

                UpdateMenuVisibilityForMode(mode);

                GraphicPropertiesSetup();
                pictureBox1.Invalidate();
                RefreshTopBar();
            }
            finally
            {
                ResumeLayout(true);
            }

            Logger.Info("Arayuz kipi: {0}", mode);
        }

        private void SetLeftRow(int row, Control control, bool visible)
        {
            control.Visible = visible;
            tLPLinks.RowStyles[row].Height = visible ? tLPLinksRowHeights[row] : 0;
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (uiMode != UiMode.All && IsHandleCreated && WindowState != FormWindowState.Minimized)
            {
                AdaptModernColumnWidths();
            }
        }

        private void AdaptModernColumnWidths()
        {
            bool usesModernRight = (uiMode == UiMode.Editor || uiMode == UiMode.Preview || uiMode == UiMode.Run);
            int totalW = Math.Max(800, ClientSize.Width);

            float rightW = 0f;
            if (usesModernRight)
            {
                if (totalW < 1080) rightW = 262f;
                else if (totalW < 1340) rightW = 290f;
                else rightW = 312f;
            }

            if (tLPRechtsUnten != null && tLPRechtsUnten.ColumnStyles.Count >= 3)
            {
                tLPRechtsUnten.ColumnStyles[2].SizeType = SizeType.Absolute;
                if (Math.Abs(tLPRechtsUnten.ColumnStyles[2].Width - rightW) > 0.5f)
                    tLPRechtsUnten.ColumnStyles[2].Width = rightW;
            }

            if (usesModernRight && splitContainer1 != null && splitContainer1.Width > 620)
            {
                int minLeft = totalW < 1080 ? 236 : 264;
                int maxLeft = Math.Max(minLeft + 10, (int)(totalW * 0.28));
                int current = splitContainer1.SplitterDistance;
                int target = Math.Max(minLeft, Math.Min(maxLeft, current));
                if (Math.Abs(current - target) > 6)
                {
                    try { splitContainer1.SplitterDistance = target; } catch { }
                }
            }
        }
    }
}
