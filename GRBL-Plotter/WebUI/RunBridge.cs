/*  Ana pencerenin HAZIRLA & CALISTIRMA kipi ile makine arasindaki kopru.
 *
 *  Mevcut tekli akis, konum, makro, hata ve override ozelliklerinin TAMAMINI korur;
 *  uzerine Faz F yeteneklerini ekler:
 *    1. Hazirla alt adimi (baslangic noktasi sifirlama, sadece bu kopya icin gecici
 *       referans ofseti + kopya sonunda otomatik geri yukleme, cizim siniri gezdirme,
 *       motorlari serbest birakma, kalem kaldir/indir)
 *    2. C# JogWatchdog korumali adimsal ve surekli (analog joystick) jog
 *    3. Coklu kopya dongusu (Kopya n/N, kopya arasi onay, hatali kopyayi tekrar basma,
 *       uretim sayaclarini SchemaStore'a kaydetme ve baglanti kopmasi guvenligi).
 *
 *  DIKKAT: Sayfa serbest G-code gonderemez; yalnizca adlandirilmis ve dogrulanmis
 *  parametrelerle istek yapar. "jog" ham mesaj tipi bilerek tanimsiz birakilmistir
 *  (mevcut RunBridgeTests.Unknown_message_type_is_ignored testi icin); jog mesajlari
 *  "jogStep", "jogHold", "jogHeartbeat" ve "jogCancel" adlarini tasiyor.
 */

using System;
using System.Collections.Generic;
using System.Configuration;
using System.Globalization;
using System.Web.Script.Serialization;
using GrblPlotter.Helper;
using GrblPlotter.UserControls;

namespace GrblPlotter.WebUI
{
    internal sealed class RunBridge : IDisposable
    {
        private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();

        public const byte JogCancelByte = 0x85;

        public event EventHandler<UserControlGuiControlEventArgs> GuiAction;
        public event EventHandler<int> CustomButton;
        public event EventHandler<CmdEventArgs> CommandReady;
        public event EventHandler<string> StateChanged;
        public event EventHandler<UserControlCmdEventArgs> RealtimeCommand;
        public event EventHandler BackToSchemasRequested;
        public event EventHandler BackToPreviewRequested;
        public event EventHandler OpenConnectionRequested;
        public event EventHandler OpenCameraRequested;
        public event EventHandler RestartBatchRequested;
        public event EventHandler<int> AdaptiveRegistrationRequested;

        private readonly JavaScriptSerializer js = new JavaScriptSerializer();
        private readonly JogWatchdog watchdog;
        private SchemaStore schemaStore;

        /* --- Mevcut Akis Durumu --- */
        public bool Streaming { get; set; }
        public bool Paused { get; set; }
        public int ProgressPercent { get; set; }
        public int LineSent { get; set; }
        public int LineTotal { get; set; }
        public TimeSpan Elapsed { get; set; }
        public string ErrorMessage { get; set; }
        public int ErrorLine { get; set; } = -1;

        /* --- Coklu Kopya & Hazirla Durumu --- */
        public string ActiveSchemaId { get; set; } = "";
        public string JobTitle { get; set; } = "";
        public string Phase { get; set; } = "prepare"; // "prepare" | "running" | "betweenCopies" | "completed"
        public int CurrentCopy { get; set; } = 1;
        public int TotalCopies { get; set; } = 1;
        public int CopiesProduced { get; set; }
        public int CopiesRejected { get; set; }
        public double StepSizeMm { get; set; } = 10.0;
        public bool MotorsUnlocked { get; set; }
        public bool BasicMode { get; set; }
        public bool VacuumEnabled { get; set; } = true;
        public bool VacuumActive { get; private set; }
        public bool RunRecorded { get; private set; }
        /// <summary>Adaptif Kamera Hizalama kipi: "off" | "firstOnly" | "firstFullThen2Corners".</summary>
        public string AdaptiveRegistrationMode { get; set; } = "off";

        /* --- Gecici Kopya Referansi (Sadece Bu Kopya Baslangic Noktasi) --- */
        public bool HasTemporaryCopyOrigin { get; private set; }
        private double savedWcoX;
        private double savedWcoY;

        /* --- M0 Baslik / Kalem Degisimi Durumu --- */
        public bool ToolChangePending { get; private set; }
        public string ToolChangeLabel { get; private set; } = "";
        public string ToolChangeColorHex { get; private set; } = "";

        public RunBridge(
            int watchdogTimeoutMs = 350,
            Func<long> watchdogClockMs = null,
            bool enableWatchdogTimer = true)
        {
            watchdog = new JogWatchdog(
                cancelJogCallback: () => Realtime(JogCancelByte),
                watchdogTimeoutMs: watchdogTimeoutMs,
                monotonicClockMs: watchdogClockMs,
                enableBackgroundTimer: enableWatchdogTimer);
        }

        internal JogWatchdog Watchdog => watchdog;

        public void BeginBatch(string schemaId, string title, int totalCopies, SchemaStore store = null, bool vacuumEnabled = true)
        {
            schemaStore = store;
            ActiveSchemaId = schemaId ?? "";
            JobTitle = title ?? "";
            TotalCopies = Math.Max(1, totalCopies);
            CurrentCopy = 1;
            CopiesProduced = 0;
            CopiesRejected = 0;
            HasTemporaryCopyOrigin = false;
            MotorsUnlocked = false;
            VacuumEnabled = vacuumEnabled;
            VacuumActive = false;
            ToolChangePending = false;
            ToolChangeLabel = "";
            ToolChangeColorHex = "";
            RunRecorded = false;
            Phase = "prepare";
            ClearError();
        }

        /// <summary>M0 takim/kalem degisim duraklamasinda eski MessageForm yerine WebUI kartini tetikler.</summary>
        public void NotifyToolChangeRequired(string toolLabel, string colorHex = "")
        {
            ToolChangePending = true;
            ToolChangeLabel = string.IsNullOrWhiteSpace(toolLabel) ? "Yeni başlık / kalem" : toolLabel.Trim();
            ToolChangeColorHex = colorHex ?? "";
            Paused = true;
            PushState();
        }

        /// <summary>Bir kopyanin G-code akisi hatasiz bittiginde MainForm tarafindan cagrilir.</summary>
        public void NotifyCopyFinishedCleanly()
        {
            watchdog.Disarm(sendCancel: false);
            Streaming = false;
            Paused = false;
            ToolChangePending = false;

            RestoreTemporaryOriginIfNeeded();
            TurnVacuumOffIfActive();

            CopiesProduced++;
            if (CurrentCopy < TotalCopies)
            {
                Phase = "betweenCopies";
            }
            else
            {
                Phase = "completed";
                RecordSchemaRunOnce();
            }
            PushState();
        }

        /// <summary>Is sirasinda makine baglantisi koptugunda guvenli durus uygular.</summary>
        public void NotifyConnectionLost()
        {
            watchdog.Disarm(sendCancel: false);
            TurnVacuumOffIfActive(sendCommand: false);
            if (Streaming || Phase == "running")
            {
                Streaming = false;
                Paused = false;
                ErrorMessage = "Makine bağlantısı kesildi! İş güvenli şekilde durduruldu — kabloyu veya ağı kontrol edip yeniden bağlanın.";
                ErrorLine = LineSent > 0 ? (LineSent - 1) : -1;
                Phase = "prepare";
            }
            PushState();
        }

        private void RestoreTemporaryOriginIfNeeded()
        {
            if (!HasTemporaryCopyOrigin) return;
            HasTemporaryCopyOrigin = false;

            if (Grbl.isConnected)
            {
                double restoredWorkX = Grbl.posMachine.X - savedWcoX;
                double restoredWorkY = Grbl.posMachine.Y - savedWcoY;
                string cmd = string.Format(
                    CultureInfo.InvariantCulture,
                    "G10 L20 P0 X{0:0.###} Y{1:0.###}",
                    restoredWorkX,
                    restoredWorkY);
                CommandReady?.Invoke(this, new CmdEventArgs(cmd));
            }
        }

        private void RecordSchemaRunOnce()
        {
            if (RunRecorded) return;
            RunRecorded = true;
            if (string.IsNullOrWhiteSpace(ActiveSchemaId)) return;

            try
            {
                SchemaStore store = schemaStore ?? new SchemaStore();
                if (store.Exists(ActiveSchemaId))
                    store.RecordRun(ActiveSchemaId, CopiesProduced, CopiesRejected);
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "Şema üretim sayacı güncellenemedi: {0}", ActiveSchemaId);
            }
        }

        public void ClearError()
        {
            ErrorMessage = null;
            ErrorLine = -1;
        }

        public void PushState()
        {
            StateChanged?.Invoke(this, js.Serialize(BuildState()));
        }

        public string Handle(string json)
        {
            Dictionary<string, object> msg;
            try { msg = js.Deserialize<Dictionary<string, object>>(json); }
            catch (Exception err) { Logger.Warn(err, "Cozulemeyen mesaj: {0}", json); return null; }

            if (msg == null || !msg.TryGetValue("type", out object type)) return null;

            switch (Text(type))
            {
                case "load":
                    return js.Serialize(BuildState());

                case "action":
                    return js.Serialize(Act(Text(Get(msg, "name"))));

                case "custom":
                    return js.Serialize(Custom((int)Num(msg, "index", -1)));

                case "setStep":
                    {
                        double s = Num(msg, "step", StepSizeMm);
                        if (s > 0 && s <= 500) StepSizeMm = s;
                        return js.Serialize(BuildState());
                    }

                case "jogStep":
                    return js.Serialize(HandleJogStep(msg));

                case "jogHold":
                    return js.Serialize(HandleJogHold(msg));

                case "jogHeartbeat":
                    if (Grbl.isConnected && watchdog.IsArmed)
                        watchdog.ArmOrRefresh();
                    return null;

                case "jogCancel":
                    watchdog.Disarm(sendCancel: Grbl.isConnected);
                    return js.Serialize(BuildState());

                case "setOrigin":
                    return js.Serialize(HandleSetOrigin(Text(Get(msg, "scope"))));

                case "batch":
                    return js.Serialize(HandleBatchCommand(Text(Get(msg, "cmd"))));

                case "setAdaptiveReg":
                    {
                        string m = Text(Get(msg, "mode"));
                        AdaptiveRegistrationMode = (m == "firstOnly" || m == "firstFullThen2Corners") ? m : "off";
                        return js.Serialize(BuildState());
                    }

                case "nav":
                    {
                        string to = Text(Get(msg, "to"));
                        if (to == "schemas")
                        {
                            if (CopiesProduced > 0) RecordSchemaRunOnce();
                            BackToSchemasRequested?.Invoke(this, EventArgs.Empty);
                        }
                        else if (to == "preview")
                        {
                            BackToPreviewRequested?.Invoke(this, EventArgs.Empty);
                        }
                        else if (to == "connect")
                        {
                            OpenConnectionRequested?.Invoke(this, EventArgs.Empty);
                        }
                        else if (to == "camera")
                        {
                            OpenCameraRequested?.Invoke(this, EventArgs.Empty);
                        }
                        return js.Serialize(BuildState());
                    }

                default:
                    return null;
            }
        }

        private Dictionary<string, object> HandleJogStep(Dictionary<string, object> msg)
        {
            if (!Grbl.isConnected)
                return Failed("makine bağlı değil");
            if (Streaming)
                return Failed("iş çalışırken elle hareket ettirilemez");

            double dx = Clamp(Num(msg, "dx", 0), -500, 500);
            double dy = Clamp(Num(msg, "dy", 0), -500, 500);
            double dz = Clamp(Num(msg, "dz", 0), -100, 100);
            int feed = (int)Clamp(Num(msg, "feed", 2400), 50, 15000);

            if (Math.Abs(dx) < 0.0001 && Math.Abs(dy) < 0.0001 && Math.Abs(dz) < 0.0001)
                return BuildState();

            var parts = new List<string> { "$J=G91" };
            if (Math.Abs(dx) >= 0.0001) parts.Add(string.Format(CultureInfo.InvariantCulture, "X{0:0.###}", dx));
            if (Math.Abs(dy) >= 0.0001) parts.Add(string.Format(CultureInfo.InvariantCulture, "Y{0:0.###}", dy));
            if (Math.Abs(dz) >= 0.0001) parts.Add(string.Format(CultureInfo.InvariantCulture, "Z{0:0.###}", dz));
            parts.Add(string.Format(CultureInfo.InvariantCulture, "F{0}", feed));

            MotorsUnlocked = false;
            CommandReady?.Invoke(this, new CmdEventArgs(string.Join(" ", parts)));
            return BuildState();
        }

        private Dictionary<string, object> HandleJogHold(Dictionary<string, object> msg)
        {
            if (!Grbl.isConnected)
                return Failed("makine bağlı değil");
            if (Streaming)
                return Failed("iş çalışırken elle hareket ettirilemez");

            double vx = Clamp(Num(msg, "vx", 0), -1.0, 1.0);
            double vy = Clamp(Num(msg, "vy", 0), -1.0, 1.0);
            double vz = Clamp(Num(msg, "vz", 0), -1.0, 1.0);
            double mag = Math.Sqrt(vx * vx + vy * vy + vz * vz);

            if (mag < 0.08)
            {
                watchdog.Disarm(sendCancel: true);
                return BuildState();
            }

            // 50 ms tikle 1:1 eslenmis kisa dilimler + C# bekcisi: tampon tasmasi (overshoot) olmadan akici jog.
            bool boost = msg.TryGetValue("boost", out object boostObj) &&
                (boostObj is bool bVal ? bVal : string.Equals(Convert.ToString(boostObj, CultureInfo.InvariantCulture), "true", StringComparison.OrdinalIgnoreCase));
            double baseFeed = Math.Max(300.0, (double)Properties.Settings.Default.DevicePlotterSpeed);
            double effectiveMaxFeed = boost ? Math.Min(12000.0, baseFeed * 2.5) : baseFeed;
            int scaledFeed = (int)Clamp(effectiveMaxFeed * Math.Min(1.0, mag), 120, 12000);
            double sliceDist = Math.Max(0.25, (scaledFeed / 60.0) * 0.055); // ~55ms dilim (50ms JS tiki ile 1:1)

            var parts = new List<string> { "$J=G91" };
            if (Math.Abs(vx) >= 0.05) parts.Add(string.Format(CultureInfo.InvariantCulture, "X{0:0.###}", (vx / mag) * sliceDist));
            if (Math.Abs(vy) >= 0.05) parts.Add(string.Format(CultureInfo.InvariantCulture, "Y{0:0.###}", (vy / mag) * sliceDist));
            if (Math.Abs(vz) >= 0.05) parts.Add(string.Format(CultureInfo.InvariantCulture, "Z{0:0.###}", (vz / mag) * sliceDist * 0.4));
            parts.Add(string.Format(CultureInfo.InvariantCulture, "F{0}", scaledFeed));

            MotorsUnlocked = false;
            watchdog.ArmOrRefresh();
            CommandReady?.Invoke(this, new CmdEventArgs(string.Join(" ", parts)));
            return BuildState();
        }

        private Dictionary<string, object> HandleSetOrigin(string scope)
        {
            if (!Grbl.isConnected)
                return Failed("makine bağlı değil");

            if (string.Equals(scope, "singleCopy", StringComparison.OrdinalIgnoreCase))
            {
                if (!HasTemporaryCopyOrigin)
                {
                    savedWcoX = Grbl.posMachine.X - Grbl.posWork.X;
                    savedWcoY = Grbl.posMachine.Y - Grbl.posWork.Y;
                }
                HasTemporaryCopyOrigin = true;
            }
            else
            {
                HasTemporaryCopyOrigin = false;
            }

            CommandReady?.Invoke(this, new CmdEventArgs("G10 L20 P0 X0 Y0"));
            return BuildState();
        }

        private Dictionary<string, object> HandleBatchCommand(string cmd)
        {
            switch (cmd)
            {
                case "enterPrepare":
                    if (!Streaming) Phase = "prepare";
                    return BuildState();

                case "startCopy":
                    if (!Grbl.isConnected) return Failed("makine bağlı değil");
                    if (LineTotal <= 1) return Failed("yüklü kod yok");
                    ClearError();
                    EnsureVacuumForCut();
                    Phase = "running";
                    Raise(GuiControl.streamStart);
                    return BuildState();

                case "startNextCopy":
                    if (!Grbl.isConnected) return Failed("makine bağlı değil");
                    if (LineTotal <= 1) return Failed("yüklü kod yok");
                    if (CurrentCopy < TotalCopies) CurrentCopy++;
                    ClearError();
                    EnsureVacuumForCut();
                    Phase = "running";
                    Raise(GuiControl.streamStart);
                    return BuildState();

                case "prepareNextCopy":
                    if (CurrentCopy < TotalCopies) CurrentCopy++;
                    Phase = "prepare";
                    return BuildState();

                case "repeatFailedCopy":
                    if (CopiesProduced > 0) CopiesProduced--;
                    CopiesRejected++;
                    Phase = "prepare";
                    return BuildState();

                case "restartBatch":
                    CurrentCopy = 1;
                    CopiesProduced = 0;
                    CopiesRejected = 0;
                    RunRecorded = false;
                    Phase = "prepare";
                    RestartBatchRequested?.Invoke(this, EventArgs.Empty);
                    return BuildState();

                case "finishBatch":
                    RestoreTemporaryOriginIfNeeded();
                    TurnVacuumOffIfActive();
                    Phase = "completed";
                    RecordSchemaRunOnce();
                    return BuildState();

                case "runAdaptiveAlign":
                    {
                        int markCount = (AdaptiveRegistrationMode == "firstFullThen2Corners" && CurrentCopy > 1) ? 2 : 4;
                        AdaptiveRegistrationRequested?.Invoke(this, markCount);
                        return BuildState();
                    }

                default:
                    return Failed("bilinmeyen kopya komutu: " + cmd);
            }
        }

        private Dictionary<string, object> BuildState()
        {
            return new Dictionary<string, object>
            {
                { "type", "state" },
                { "basicMode", BasicMode },
                { "connected", Grbl.isConnected },
                { "machineState", Grbl.Status.ToString() },
                { "stateLabel", StateNames.Label(Grbl.Status) },
                { "stateTone", StateNames.Tone(Grbl.Status) },
                { "work", Coord(Grbl.posWork) },
                { "machine", Coord(Grbl.posMachine) },
                { "buttons", CustomButtons() },
                { "error", Error() },
                { "flow", Flow() },
                { "override", Override() },
                { "toolChange", new Dictionary<string, object>
                    {
                        { "pending", ToolChangePending },
                        { "label", ToolChangeLabel ?? "" },
                        { "colorHex", ToolChangeColorHex ?? "" }
                    }
                },
                { "batch", new Dictionary<string, object>
                    {
                        { "schemaId", ActiveSchemaId ?? "" },
                        { "jobTitle", JobTitle ?? "" },
                        { "phase", Streaming ? "running" : Phase },
                        { "currentCopy", CurrentCopy },
                        { "totalCopies", TotalCopies },
                        { "produced", CopiesProduced },
                        { "rejected", CopiesRejected },
                        { "stepMm", StepSizeMm },
                        { "tempOrigin", HasTemporaryCopyOrigin },
                        { "motorsUnlocked", MotorsUnlocked },
                        { "vacuumEnabled", VacuumEnabled },
                        { "vacuumActive", VacuumActive },
                        { "adaptiveReg", AdaptiveRegistrationMode ?? "off" },
                        { "plotterMode", Properties.Settings.Default.DevicePlotterControlIndex == 1 ? "z" : "servo" },
                        { "refOriginX", Math.Round((double)Properties.Settings.Default.importGraphicOffsetOriginX, 2) },
                        { "refOriginY", Math.Round((double)Properties.Settings.Default.importGraphicOffsetOriginY, 2) }
                    }
                }
            };
        }

        private Dictionary<string, object> Flow()
        {
            return new Dictionary<string, object>
            {
                { "streaming", Streaming },
                { "paused", Paused },
                { "percent", ProgressPercent },
                { "line", LineSent },
                { "total", LineTotal },
                { "elapsed", (int)Elapsed.TotalSeconds },
                { "remaining", RemainingSeconds() }
            };
        }

        private int? RemainingSeconds()
        {
            if (!Streaming || ProgressPercent < 1 || ProgressPercent >= 100) return null;
            return (int)(Elapsed.TotalSeconds * (100.0 / ProgressPercent - 1.0));
        }

        private static Dictionary<string, object> Override()
        {
            int[] ov = Numbers(Grbl.StatMsg.Ov, 3);
            int[] fs = Numbers(Grbl.StatMsg.FS, 2);

            return new Dictionary<string, object>
            {
                { "feed", ov[0] }, { "rapid", ov[1] }, { "spindle", ov[2] },
                { "currentFeed", fs[0] }, { "currentSpindle", fs[1] }
            };
        }

        private static int[] Numbers(string raw, int count)
        {
            int[] values = new int[count];
            if (string.IsNullOrEmpty(raw)) return values;

            string[] parts = raw.Split(',');
            for (int i = 0; i < count && i < parts.Length; i++)
            {
                if (int.TryParse(parts[i].Trim(), NumberStyles.Integer,
                                 CultureInfo.InvariantCulture, out int parsed))
                { values[i] = parsed; }
            }
            return values;
        }

        private Dictionary<string, object> Act(string name)
        {
            if (!Known(name))
            {
                Logger.Warn("Bilinmeyen eylem: {0}", name);
                return Failed("bilinmeyen eylem: " + name);
            }

            if (!Grbl.isConnected)
                return Failed("makine bağlı değil");

            if ((name == "start" || name == "check") && LineTotal <= 1)
                return Failed("yüklü kod yok");

            var s = Properties.Settings.Default;

            switch (name)
            {
                case "start":
                    ClearError();
                    ToolChangePending = false;
                    EnsureVacuumForCut();
                    Phase = "running";
                    Raise(GuiControl.streamStart);
                    break;
                case "confirmToolChange":
                    ToolChangePending = false;
                    Paused = false;
                    Phase = "running";
                    Raise(GuiControl.streamStart);
                    break;
                case "pause": Raise(GuiControl.streamPause); break;
                case "stop":
                    watchdog.Disarm(sendCancel: false);
                    ToolChangePending = false;
                    Raise(GuiControl.streamStop);
                    TurnVacuumOffIfActive();
                    if (Phase == "running") Phase = "prepare";
                    break;
                case "check": Raise(GuiControl.streamCheck); break;

                case "zeroXY":
                    HasTemporaryCopyOrigin = false;
                    CommandReady?.Invoke(this, new CmdEventArgs("G10 L20 P0 X0 Y0"));
                    break;

                case "zeroZ":
                    CommandReady?.Invoke(this, new CmdEventArgs("G10 L20 P0 Z0"));
                    break;

                case "gotoZero":
                    {
                        string up = s.DevicePlotterControlIndex == 1
                            ? string.Format(CultureInfo.InvariantCulture, "G90 G0 Z{0:0.###}", s.DevicePlotterZUp)
                            : string.Format(CultureInfo.InvariantCulture, "M3 S{0:0.###}", s.importGCPWMUp);
                        double refX = (double)s.importGraphicOffsetOriginX;
                        double refY = (double)s.importGraphicOffsetOriginY;
                        CommandReady?.Invoke(this, new CmdEventArgs(up));
                        CommandReady?.Invoke(this, new CmdEventArgs(string.Format(CultureInfo.InvariantCulture, "G90 G0 X{0:0.###} Y{1:0.###}", refX, refY)));
                    }
                    break;

                case "penUp":
                    CommandReady?.Invoke(this, new CmdEventArgs(
                        s.DevicePlotterControlIndex == 1
                            ? string.Format(CultureInfo.InvariantCulture, "G90 G0 Z{0:0.###}", s.DevicePlotterZUp)
                            : string.Format(CultureInfo.InvariantCulture, "M3 S{0:0.###}", s.importGCPWMUp)));
                    break;

                case "penDown":
                    CommandReady?.Invoke(this, new CmdEventArgs(
                        s.DevicePlotterControlIndex == 1
                            ? string.Format(CultureInfo.InvariantCulture, "G90 G1 Z{0:0.###} F{1:0}", s.DevicePlotterZDown, s.DevicePlotterSpeedZ)
                            : string.Format(CultureInfo.InvariantCulture, "M3 S{0:0.###}", s.importGCPWMDown)));
                    break;

                case "frameRect":
                    EmitFrameRectangle();
                    break;

                case "toggleMotors":
                    if (!MotorsUnlocked)
                    {
                        CommandReady?.Invoke(this, new CmdEventArgs("$SLP"));
                        MotorsUnlocked = true;
                    }
                    else
                    {
                        Realtime(0x18); // soft reset wakes GRBL from $SLP sleep
                        MotorsUnlocked = false;
                    }
                    break;

                case "toggleVacuum":
                    if (!VacuumActive)
                    {
                        CommandReady?.Invoke(this, new CmdEventArgs("M8"));
                        VacuumActive = true;
                    }
                    else
                    {
                        CommandReady?.Invoke(this, new CmdEventArgs("M9"));
                        VacuumActive = false;
                    }
                    break;

                case "home":
                    CommandReady?.Invoke(this, new CmdEventArgs("$H"));
                    break;

                case "killAlarm":
                    CommandReady?.Invoke(this, new CmdEventArgs("$X"));
                    break;

                default:
                    Realtime(RealtimeByte(name));
                    break;
            }

            Dictionary<string, object> reply = BuildState();
            if (!IsFlowAction(name)) reply["sent"] = name;
            return reply;
        }

        private void EmitFrameRectangle()
        {
            Dimensions d = VisuGCode.xyzSize;
            if (d.dimx <= 0 && d.dimy <= 0) return;

            var s = Properties.Settings.Default;
            string up = s.DevicePlotterControlIndex == 1
                ? string.Format(CultureInfo.InvariantCulture, "G90 G0 Z{0:0.###}", s.DevicePlotterZUp)
                : string.Format(CultureInfo.InvariantCulture, "M3 S{0:0.###}", s.importGCPWMUp);
            CommandReady?.Invoke(this, new CmdEventArgs(up));

            double[] xs = { d.minx, d.minx, d.maxx, d.maxx, d.minx };
            double[] ys = { d.miny, d.maxy, d.maxy, d.miny, d.miny };
            for (int i = 0; i < xs.Length; i++)
            {
                CommandReady?.Invoke(this, new CmdEventArgs(
                    string.Format(CultureInfo.InvariantCulture, "$J=G90 X{0:0.###} Y{1:0.###} F3000", xs[i], ys[i])));
            }
        }

        private static bool IsFlowAction(string name)
        {
            return name == "start" || name == "pause"
                || name == "stop" || name == "check" || name == "confirmToolChange";
        }

        private static bool Known(string name)
        {
            switch (name)
            {
                case "start":
                case "confirmToolChange":
                case "pause":
                case "stop":
                case "check":
                case "zeroXY":
                case "zeroZ":
                case "gotoZero":
                case "penUp":
                case "penDown":
                case "frameRect":
                case "toggleMotors":
                case "toggleVacuum":
                case "home":
                case "killAlarm":
                    return true;
                default:
                    return RealtimeByte(name) != 0;
            }
        }

        internal static byte RealtimeByte(string name)
        {
            switch (name)
            {
                case "feedUp": return 0x91;
                case "feedDown": return 0x92;
                case "feedReset": return 0x90;

                case "spindleUp": return 0x9A;
                case "spindleDown": return 0x9B;
                case "spindleReset": return 0x99;

                case "feedHold": return 0x21;
                case "resume": return 0x7E;
                case "safetyDoor": return 0x84;
                case "softReset": return 0x18;

                default: return 0;
            }
        }

        private void EnsureVacuumForCut()
        {
            if (VacuumEnabled && !VacuumActive && Grbl.isConnected)
            {
                CommandReady?.Invoke(this, new CmdEventArgs("M8"));
                VacuumActive = true;
            }
        }

        private void TurnVacuumOffIfActive(bool sendCommand = true)
        {
            if (!VacuumActive) return;
            if (sendCommand && Grbl.isConnected)
                CommandReady?.Invoke(this, new CmdEventArgs("M9"));
            VacuumActive = false;
        }

        /// <summary>Kamera acildiginda vakumu (M8) hemen acar ve Run ekranindaki dugmeyi gunceller.</summary>
        public void TurnVacuumOnNow()
        {
            if (!Grbl.isConnected) return;
            if (!VacuumActive)
            {
                CommandReady?.Invoke(this, new CmdEventArgs("M8"));
                VacuumActive = true;
                PushState();
            }
        }

        private void Realtime(byte code)
        {
            RealtimeCommand?.Invoke(this,
                new UserControlCmdEventArgs("", code, this, EventArgs.Empty));
        }

        private const int FirstCustomButton = 1;
        private const int LastCustomButton = 16;

        private static List<Dictionary<string, object>> CustomButtons()
        {
            List<Dictionary<string, object>> list = new List<Dictionary<string, object>>();

            for (int i = FirstCustomButton; i <= LastCustomButton; i++)
            {
                string raw = Setting(i);
                if (string.IsNullOrEmpty(raw) || !raw.Contains("|")) continue;

                string[] parts = raw.Split('|');
                if (parts[0].Trim().Length == 0) continue;

                list.Add(new Dictionary<string, object> {
                    { "index", i },
                    { "label", parts[0] },
                    { "tip", parts.Length > 1 ? parts[0] + "\n" + parts[1].Replace(";", "\n") : parts[0] },
                    { "color", parts.Length > 2 && parts[2].Length > 3 ? parts[2] : null } });
            }
            return list;
        }

        private static string Setting(int index)
        {
            try
            {
                return Convert.ToString(
                    Properties.Settings.Default["guiCustomBtn" + index.ToString(CultureInfo.InvariantCulture)],
                    CultureInfo.InvariantCulture);
            }
            catch (SettingsPropertyNotFoundException) { return null; }
        }

        private Dictionary<string, object> Custom(int index)
        {
            if (index < FirstCustomButton || index > LastCustomButton)
            {
                Logger.Warn("Gecersiz ozel dugme: {0}", index);
                return Failed("geçersiz düğme: " + index);
            }

            if (!Grbl.isConnected)
                return Failed("makine bağlı değil");

            CustomButton?.Invoke(this, index);
            return BuildState();
        }

        private void Raise(GuiControl control)
        {
            GuiAction?.Invoke(this, new UserControlGuiControlEventArgs(control));
        }

        private Dictionary<string, object> Error()
        {
            if (string.IsNullOrEmpty(ErrorMessage)) return null;

            return new Dictionary<string, object> {
                { "message", ErrorMessage },
                { "line", ErrorLine >= 0 ? (object)(ErrorLine + 1) : null } };
        }

        private static Dictionary<string, object> Coord(XyzPoint p)
        {
            return new Dictionary<string, object> {
                { "x", p.X }, { "y", p.Y }, { "z", p.Z } };
        }

        private static Dictionary<string, object> Failed(string reason)
        {
            return new Dictionary<string, object> {
                { "type", "error" }, { "reason", reason } };
        }

        private static object Get(Dictionary<string, object> p, string key)
        {
            return p.TryGetValue(key, out object value) ? value : null;
        }

        private static double Num(Dictionary<string, object> p, string key, double fallback)
        {
            object raw = Get(p, key);
            if (raw == null) return fallback;
            if (StoredNumber.TryParse(Text(raw), out decimal dec)) return (double)dec;
            return double.TryParse(Text(raw), NumberStyles.Float,
                                   CultureInfo.InvariantCulture, out double parsed) ? parsed : fallback;
        }

        private static double Clamp(double val, double min, double max)
        {
            if (val < min) return min;
            if (val > max) return max;
            return val;
        }

        private static string Text(object raw, string fallback = "")
        {
            if (raw == null) return fallback;
            return Convert.ToString(raw, CultureInfo.InvariantCulture);
        }

        public void Dispose()
        {
            watchdog.Dispose();
        }
    }
}
