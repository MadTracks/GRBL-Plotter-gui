/*  Cihaz profili: motorun G-code uretirken uydugu cihaza ozgu model.
 *
 *  NEDEN BURADA: bu kod UserControls/UserControl.cs icindeki MyControl'de duruyordu
 *  ve motor ona 38 yerde basvuruyordu. Iki metodu - OverideGcodeSetup ve
 *  ChangeGraphicOptionsDeviceSpecific - uygulama tarafindan motorun IC durumuna
 *  yaziyordu (25 + 12 alan), yani kontrol akisi motor -> uygulama -> motorun kendi
 *  durumu seklinde tersti. Model motorun tarafina alindi; UI artik yalnizca
 *  SelectedDevice gibi girdileri besliyor.
 *
 *  MyControl'de KALANLAR: UI temasi (renkler, panel olculeri), GraphicImported,
 *  GroupBy, SourceType, StartConvert, settingWasChanged. Motor bunlarin hicbirini
 *  kullanmiyor.
 *
 *  Gecis suresince MyControl uzerinde ince yonlendiriciler duruyor; uygulama
 *  tarafindaki 43 cagri yeri boylece degismeden calismaya devam ediyor.
 *
 *  DIKKAT - deger katmanlari (bkz. CLAUDE.md): OverideGcodeSetup 2. katman.
 *  Gcode.GetValuesFromToolList daha sonra calisip bu degerlerin uzerine araÃ§
 *  listesininkileri yaziyor. Sira degistirilmemeli.
 */

using GrblPlotter.Helper;
using System;
using static GrblPlotter.Gcode;
using static GrblPlotter.Graphic;

namespace GrblPlotter
{
    public static class DeviceProfile
    {
        // MyControl'de private idi, tasinmadi - burada kendi kopyasi.
        private static readonly bool log = true;
        private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();

        public static DeviceSelection SelectedDevice { get; set; }

        public static int SelectedPlotterMode { get; set; }

        public static bool ApplyToolList { get; set; }

        /// <summary>Gruplama olcutu. UI seciyor, motor uyguluyor - yani model girdisi.</summary>
        public static GroupOption GroupBy { get; set; }

        /// <summary>
        /// Cihaz secimi ada gore degistiginde uygulamayi haberdar eder (sekme senkronu).
        /// Eskiden burada dogrudan RaiseGuiControlEvent cagriliyordu; motor GUI olayi
        /// yayinlayamaz, o yuzden kanca. Parametre: sekme indeksi.
        /// </summary>
        public static Action<int> SelectionChangedByName { get; set; } = _ => { };

        /// <summary>
        /// Cihaza ozgu secenekler uygulanmadan once calisir. Uygulama burada cok
        /// dosyali yukleme durumunu sifirliyor - motorun bilmesi gereken bir sey degil.
        /// </summary>
        public static Action BeforeApplyDeviceOptions { get; set; } = () => { };

        private static bool LaserInitialized = false;

        private static bool PlotterInitialized = false;

        private static bool RouterInitialized = false;

        public static bool AllDevicesInitialized = false;

        private static int DeviceLaserZPasses = 0;

        private static ToolProperty ToolsProperties = new ToolProperty();//{ get; set; }        


        internal static void SetToolsProperties(DeviceSelection device, ToolProperty p)
        {
            if (device == DeviceSelection.Laser)
            {
                ToolsProperties.Laser = p.Laser.Copy(); LaserInitialized = true;
                if (log) Logger.Trace("●●●●● SetToolsProperties device:{0}  settings:{1}", device, p.Laser.Settings());
            }
            else if (device == DeviceSelection.Plotter)
            {
                ToolsProperties.Plotter = p.Plotter.Copy(); PlotterInitialized = true;
                if (log) Logger.Trace("●●●●● SetToolsProperties device:{0}  settings:{1}", device, p.Plotter.Settings());
            }
            else
            {
                ToolsProperties.Router = p.Router.Copy(); RouterInitialized = true;
                if (log) Logger.Trace("●●●●● SetToolsProperties device:{0}  settings:{1}", device, p.Router.Settings());
            }
            AllDevicesInitialized = LaserInitialized && PlotterInitialized && RouterInitialized;
        }

        internal static ToolProperty GetToolsProperties()
        {
            return ToolsProperties;
        }

        internal static void SetSelectedDevice(int tab)
        {
            if (log) Logger.Trace("SetSelectedDevice  by tab:{0}", tab);
            if (tab == 0)
                SelectedDevice = DeviceSelection.Laser;
            else if (tab == 1)
                SelectedDevice = DeviceSelection.Plotter;
            else if (tab == 2)
                SelectedDevice = DeviceSelection.Router;
            else
                SelectedDevice = DeviceSelection.Individual;
        }

        internal static void SetSelectedDeviceName(string dev)
        {
            int tab = 0;
            if (log) Logger.Trace("SetSelectedDeviceName  by string:{0}", dev);
            if (dev == "Laser")
            { SelectedDevice = DeviceSelection.Laser; tab = 0; }
            else if (dev == "Plotter")
            { SelectedDevice = DeviceSelection.Plotter; tab = 1; }
            else if (dev == "Router")
            { SelectedDevice = DeviceSelection.Router; tab = 2; }

            SelectionChangedByName?.Invoke(tab);
        }

        internal static DeviceToolProperties GetActualDevice()
        {
            if (SelectedDevice == DeviceSelection.Laser)
                return ToolsProperties.Laser;
            else if (SelectedDevice == DeviceSelection.Plotter)
                return ToolsProperties.Plotter;
            else if (SelectedDevice == DeviceSelection.Router)
                return ToolsProperties.Router;

            Logger.Warn("GetActualDevice - no device");
            return new DeviceToolProperties(); ;
        }

        internal static DeviceToolProperties.OptionPropHatchFill GetActualFill()
        {
            if (SelectedDevice == DeviceSelection.Laser)
                return ToolsProperties.Laser.Fill;
            else if (SelectedDevice == DeviceSelection.Plotter)
                return ToolsProperties.Plotter.Fill;
            else if (SelectedDevice == DeviceSelection.Router)
                return ToolsProperties.Router.Fill;

            Logger.Warn("GetActualFill - no device");
            return new DeviceToolProperties.OptionPropHatchFill(); ;
        }

        internal static bool GetActualFillEnable()
        {
            if (SelectedDevice == DeviceSelection.Laser)
                return ToolsProperties.Laser.Fill.Enable;
            else if (SelectedDevice == DeviceSelection.Plotter)
                return ToolsProperties.Plotter.Fill.Enable;
            else if (SelectedDevice == DeviceSelection.Router)
                return ToolsProperties.Router.Fill.Enable;

            Logger.Warn("GetActualFillEnable - no device");
            return Properties.Settings.Default.importGraphicHatchFillEnable;
        }

        internal static double GetActualToolDiameter()
        {
            if (SelectedDevice == DeviceSelection.Laser)
                return (double)Properties.Settings.Default.DeviceLaserToolDiameter;
            else if (SelectedDevice == DeviceSelection.Plotter)
                return (double)Properties.Settings.Default.DevicePlotterToolDiameter;
            else if (SelectedDevice == DeviceSelection.Router)
                return (double)Properties.Settings.Default.DeviceRouterToolDiameter;
            return 0.09;
        }

        internal static string GetSelectedDeviceName()
        {
            if (SelectedDevice == DeviceSelection.Laser)
                return "Laser";
            else if (SelectedDevice == DeviceSelection.Plotter)
                return "Plotter";
            else if (SelectedDevice == DeviceSelection.Router)
                return "Router";
            return "All";
        }

        internal static bool UseSpecificDevice()
        { return !(SelectedDevice == DeviceSelection.Individual); }	//<= 2); }

        /******************************************************************************************************************************
        ***************************************************************
        ** Override import options
		** Last call in Graphi.Init() in GraphicCollectData.cs
        ***************************************************************
        ********************************************************************************************************************************/
        internal static void ChangeGraphicOptionsDeviceSpecific(Graphic.GraphicInformationClass info)
        {
            /* in GraphicCollectData.cs 301 Graphic.Init() */
            DeviceLaserZPasses = 0;

            if (!UseSpecificDevice())
            {
                if (log) Logger.Trace("►►►►►► ChangeGraphicOptionsDeviceSpecific device: {0} UseSpecificDevice: {1}   Nothing to do", GetSelectedDeviceName(), UseSpecificDevice());
                return;
            }
            else
            {
                if (log) Logger.Trace("►►►►►► ChangeGraphicOptionsDeviceSpecific device: {0} UseSpecificDevice: {1}   {2}", GetSelectedDeviceName(), UseSpecificDevice(), GetActualDevice().Settings());
            }
            BeforeApplyDeviceOptions?.Invoke();

            var PropSettings = Properties.Settings.Default;
            info.OptionSpecialDevelopment = false;
            info.OptionSpecialWireBender = false;
            info.OptionSpecialConvertToPolar = false;
            info.OptionClipCode = false;
            info.OptionNodesOnly = false;
            info.OptionTangentialAxis = false;
            info.OptionDragTool = false;
            info.OptionExtendPath = false;
            info.OptionRampOnPenDown = false;
            info.OptionSFromWidth = false;
            info.OptionZFromWidth = false;
            info.ImportDxfConsiderZ = false;
            info.ApplyHatchFillSVG = true;
            info.ConvertArcToLine = false;

            info.GroupOption = GroupBy; //GroupOption.ByColor;
            info.GroupEnable = true;
            info.FigureEnable = true;

            if (ApplyToolList)
                info.SortOption = SortOption.ByToolNr;
            else
                info.SortOption = SortOption.none;

            info.OptionCodeSortDistance = false;
            info.OptionCodeSortDistanceNewStartOnClosedPath = false;
            info.OptionCodeSortDistanceLargestLast = false;
            info.OptionCodeSortDimension = false;
            info.OptionCodeOffset = false;
            info.OptionCodeOffsetLargestLast = false;
            info.OptionCodeOffsetLargestRemove = false;

            info.OptionRepeatCode = false;
            info.OptionRepeatCodeComplete = false;
            info.OptionRepeatCodeZEnable = false;
            info.OptionNoise = false;

            bool useInkFromTablet = (info.SourceType == SourceType.Ink);
            bool useDepthFromWidth = PropSettings.DevicePlotterDepthControl && (SelectedDevice == DeviceSelection.Plotter);
            bool useAddZProfile = PropSettings.DevicePlotterAddZGradientEnable;

            if (useInkFromTablet || useDepthFromWidth)
            {
                info.PenWidthMin = 0;
                info.PenWidthMax = (double)PropSettings.tabletSizePen;
            }

            info.ImportRemoveShortMoves = true;
            info.ImportRemoveShortMovesLimit = 0.001;

            if (info.SourceType == SourceType.Gerber)
                info.ImportRemoveShortMoves = false;

            /*********** Laser **********/
            if (SelectedDevice == DeviceSelection.Laser)
            {
                info.ImportRemoveShortMovesLimit = 0.05;

                info.OptionCodeOffset = PropSettings.DeviceLaserOffsetOrigin;
                ImportPlacement.offsetOriginX = (double)PropSettings.DeviceLaserOffsetOriginX;
                ImportPlacement.offsetOriginY = (double)PropSettings.DeviceLaserOffsetOriginY;
                info.OptionCodeSortDimension = PropSettings.DeviceLaserPathOptimation;

                info.OptionRepeatCode = true;
                info.OptionRepeatCodeNumber = 2; // to call RepeatPaths-function in any case, then check actual tool-passes

                // If preset passes=1 and no use of tool list, no repetitions needed.
                if (!ApplyToolList)
                    info.OptionRepeatCode = PropSettings.DeviceLaserPasses > 1;

                info.OptionExtendPath = PropSettings.importGraphicExtendPathEnable;

                if (Properties.Settings.Default.DeviceLaserZEnable)
                {
                    // add z-info to path data. Rep=1 - Z=0; Rep=2 - Z=0 & Z=max.
                    info.OptionRepeatCodeZEnable = true;
                    info.OptionRepeatCodeZValue = GetActualDevice().FinalZ;
                    info.ImportDxfConsiderZ = true;
                }
                if (useInkFromTablet || useDepthFromWidth)
                {
                    info.OptionSFromWidth = true;
                    info.OptionRepeatCode = false;      // <- important
                    info.OptionCodeSortDistance = false;
                }
            }

            /*********** Plotter **********/
            else if (SelectedDevice == DeviceSelection.Plotter)
            {
                info.ImportRemoveShortMovesLimit = 0.05;

                info.OptionCodeOffset = PropSettings.DevicePlotterOffsetOrigin;
                ImportPlacement.offsetOriginX = (double)PropSettings.DevicePlotterOffsetOriginX;
                ImportPlacement.offsetOriginY = (double)PropSettings.DevicePlotterOffsetOriginY;
                info.OptionCodeSortDimension = PropSettings.DevicePlotterPathOptimation;

                useDepthFromWidth = Properties.Settings.Default.DevicePlotterDepthControl;

                info.OptionNoise = Properties.Settings.Default.importGraphicNoiseEnable;
                info.OptionAddZProfile = Properties.Settings.Default.DevicePlotterAddZGradientEnable;

                info.ConvertArcToLine = Properties.Settings.Default.importGCLineSegmentation;

                //	Properties.Settings.Default.importGCNoArcs;

                if (useInkFromTablet || useDepthFromWidth || info.OptionAddZProfile)
                {
                    info.ConvertArcToLine = true;
                    //    info.OptionCodeSortDistance = false;
                    //    info.OptionCodeSortDistanceNewStartOnClosedPath = false;
                    if (SelectedPlotterMode == 0)               // servo enable
                    {
                        info.OptionSFromWidth = true;
                    }
                    else
                    {
                        info.OptionZFromWidth = true;
                        info.ImportDxfConsiderZ = true;
                    }
                    if (info.OptionAddZProfile)
                    {
                        info.PenWidthMin = 0;
                        info.PenWidthMax = (double)Properties.Settings.Default.DevicePlotterToolDiameter;
                    }
                }

                info.OptionRepeatCodeComplete = false; // Properties.Settings.Default.importRepeatComplete
            }

            /*********** Router **********/
            else if (SelectedDevice == DeviceSelection.Router)
            {
                info.ApplyHatchFillSVG = false;
                info.OptionHatchFill = false;

                info.OptionTangentialAxis = Properties.Settings.Default.importGCTangentialEnable;
                info.OptionDragTool = Properties.Settings.Default.importGCDragKnifeEnable;

                info.OptionCodeOffset = PropSettings.DeviceRouterOffsetOrigin;
                ImportPlacement.offsetOriginX = (double)PropSettings.DeviceRouterOffsetOriginX;
                ImportPlacement.offsetOriginY = (double)PropSettings.DeviceRouterOffsetOriginY;
                info.OptionCodeSortDimension = PropSettings.DeviceRouterPathOptimation;

                if (info.OptionTangentialAxis || info.OptionDragTool)
                {
                    //    info.OptionCodeOffset = Properties.Settings.Default.importGraphicOffsetOrigin;    //true;
                    //    info.OptionCodeOffsetLargestLast = true;
                    //    info.OptionCodeOffsetLargestRemove = false;
                }
                if (useInkFromTablet || useDepthFromWidth)
                {
                    info.OptionZFromWidth = true;
                    info.ImportDxfConsiderZ = true;
                }
            }
            //info.SetConvertArcToLine();
            info.ConvertArcToLine = info.ConvertArcToLine || GetActualFillEnable() || info.OptionNoise || info.OptionAddZProfile || info.OptionDragTool;

            Logger.Trace("►►►►►► Offset  {0}   {1}   ArcToLine:{2}", ImportPlacement.offsetOriginX, ImportPlacement.offsetOriginY, info.ConvertArcToLine);
            if (info.ImportRemoveShortMoves)
                Logger.Trace("► ► ► ► Remove short moves  {0}   ", info.ImportRemoveShortMovesLimit);
        }

        /***************************************************************
		* Override GCode setup
		****************************************************************/
        internal static void OverideGcodeSetup()
        {   /* in Graphoc2GcodeRelated.cs 846 GCode.Setup()*/
            if (!UseSpecificDevice())
            {
                if (log) Logger.Trace("►►►►►► OverideGcodeSetup device: {0} UseToolList: {1}   Nothing to do", GetSelectedDeviceName(), UseSpecificDevice());
                return;
            }
            else
            {
                if (log) Logger.Trace("►►►►►► OverideGcodeSetup device: {0} UseToolList: {1}   {2}", GetSelectedDeviceName(), UseSpecificDevice(), GetActualDevice().Settings());
            }

            Gcode.GcodeXYFeed = GetActualDevice().FeedXY;
            Gcode.Spindle.Speed = GetActualDevice().FinalS;
            Gcode.Spindle.SpindleCmd = GetActualDevice().UseM3 ? "03" : "04";
            Gcode.Spindle.LasermodeEnable = false;

            Gcode.OptionZAxis.Enable = false;	//(SelectedDevice == DeviceSelection.Router) || ((SelectedDevice == DeviceSelection.Plotter) && (SelectedPlotterMode == 1)); //GcodeDefaults.ZEnable;    // Properties.ListSettings.Default.importGCZEnable;            Gcode.Up = GetActualDevice().SaveZ;			//(float)Properties.ListSettings.Default.importGCZUp;
            Gcode.OptionZAxis.Up = GetActualDevice().SaveZ;		//(float)Properties.ListSettings.Default.importGCZDown;
            Gcode.OptionZAxis.Down = GetActualDevice().FinalZ;      //(float)Properties.ListSettings.Default.importGCZDown;
            Gcode.OptionZAxis.finalZ = GetActualDevice().FinalZ;
            Gcode.OptionZAxis.Feed = GetActualDevice().FeedZ;
            Gcode.OptionZAxis.IncrementEnable = false;

            Gcode.OptionPWM.Enable = false;	//((SelectedDevice == DeviceSelection.Plotter) && (SelectedPlotterMode == 0)); //GcodeDefaults.PWMEnable;   // Properties.ListSettings.Default.importGCPWMEnable;
            Gcode.OptionPWM.Up = GetActualDevice().SaveS;           // (float)Properties.ListSettings.Default.importGCPWMUp;
            Gcode.OptionPWM.DlyUp = (float)Properties.Settings.Default.importGCPWMDlyUp;
            Gcode.OptionPWM.Down = GetActualDevice().FinalS;         // (float)Properties.ListSettings.Default.importGCPWMDown;
            Gcode.OptionPWM.DlyDown = (float)Properties.Settings.Default.importGCPWMDlyDown;

            DepthFromWidth.SEnable = false;

            Gcode.ModificationTangential.Enable = false;

            Gcode.Control.GcodeRelative = false;
            Gcode.Control.ToolChangeAddCommand = false;
            Gcode.Control.ToolChangeM0Enable = false;
            Gcode.Control.gcodeNoArcs = false;
            Gcode.Control.AvoidM30AtEnd = false;
            Gcode.ModificationSegmentation.Enable = false;

            bool useInkFromTablet = (Graphic.graphicInformation.SourceType == SourceType.Ink);
            bool useDepthFromWidth = Properties.Settings.Default.DevicePlotterDepthControl;
            bool useAddZProfile = Properties.Settings.Default.DevicePlotterAddZGradientEnable;
            Gcode.Import.SelectedDevice = SelectedDevice;
            Gcode.Import.SelectedPlotterMode = SelectedPlotterMode;

            /*
             * Some values will be overwritten in Graphic2GCodeRelated - GetValuesFromToolList  1869
             * */
            /*********** Laser **********/
            if (SelectedDevice == DeviceSelection.Laser)
            {
                Gcode.Spindle.LasermodeEnable = true;
                if (Properties.Settings.Default.DeviceLaserZEnable)
                {
                    Gcode.OptionZAxis.Enable = true;
                }
                if (useInkFromTablet || useDepthFromWidth)
                {
                    DepthFromWidth.SMin = (float)Properties.Settings.Default.DeviceLaserPowerMin;// Properties.Settings.Default.importGCPWMZero;
                    DepthFromWidth.SMax = (float)Properties.Settings.Default.DeviceLaserPower;
                    DepthFromWidth.SEnable = true;
                }
                Logger.Trace("OverideGcodeSetup Laser");
            }

            /*********** Plotter **********/
            else if (SelectedDevice == DeviceSelection.Plotter)
            {
                Gcode.Spindle.LasermodeEnable = false;
                Gcode.OptionZAxis.PreventSpindle = true;
                Gcode.Control.AvoidM30AtEnd = Properties.Settings.Default.importGCPWMSkipM30;

                if (SelectedPlotterMode == 0)               // servo enable
                {
                    Gcode.OptionPWM.Enable = true;
                    if (useInkFromTablet || useDepthFromWidth || useAddZProfile)
                    {
                        DepthFromWidth.SMin = (float)Properties.Settings.Default.importGCPWMZero;
                        DepthFromWidth.SMax = (float)Properties.Settings.Default.importGCPWMDown;
                        DepthFromWidth.SEnable = true;
                    }
                }
                else                                        //Z-axis
                {
                    Gcode.OptionZAxis.Enable = true;
                    if (useInkFromTablet || useDepthFromWidth || useAddZProfile)
                    {
                        DepthFromWidth.ZMin = (float)0;// Properties.Settings.Default.importGCPWMZero;
                        DepthFromWidth.ZMax = (float)Properties.Settings.Default.DevicePlotterZDown;
                        DepthFromWidth.SEnable = true;
                    }
                }

                Logger.Trace("OverideGcodeSetup Plotter mode:{0}  Z:{1}  PWM:{2}", SelectedPlotterMode, Gcode.OptionZAxis.Enable, Gcode.OptionPWM.Enable);
                if (Properties.Settings.Default.DevicePlotterPenChangeRBManual)
                {
                    Gcode.Control.ToolChangeAddCommand = true;
                    Gcode.Control.ToolChangeM0Enable = true;
                }
                else if (Properties.Settings.Default.DevicePlotterPenChangeRBAutomatic)
                {
                    Gcode.Control.ToolChangeAddCommand = true;              // add 'T' command
                    Gcode.Control.ToolChangeM0Enable = false;
                    Properties.Settings.Default.ctrlToolChange = true;      // insert script-code
                    Properties.Settings.Default.ctrlToolChangeEmpty = true;   // at the end of the code add T0 M6 to empty gripper
                    Properties.Settings.Default.ctrlToolChangeEmptyNr = 0;
                }
                Gcode.ModificationSegmentation.Enable = Properties.Settings.Default.importGCLineSegmentation;
            }

            /*********** Router **********/
            else if (SelectedDevice == DeviceSelection.Router)
            {
            //    Gcode.Spindle.Speed = (float)Properties.Settings.Default.DeviceRouterSpindle;
                Gcode.OptionZAxis.Enable = true;
                Gcode.OptionZAxis.IncrementEnable = Properties.Settings.Default.importGCZIncEnable;
                Gcode.ModificationTangential.Enable = Properties.Settings.Default.importGCTangentialEnable;
                if (useInkFromTablet || useDepthFromWidth)
                {
                    DepthFromWidth.ZMin = (float)0;// Properties.Settings.Default.importGCPWMZero;
                    DepthFromWidth.ZMax = (float)Properties.Settings.Default.DeviceRouterZDown;
                    DepthFromWidth.SEnable = true;
                }
            }
        }

    }
}
