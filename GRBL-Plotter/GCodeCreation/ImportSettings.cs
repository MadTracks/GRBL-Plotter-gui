/*  Import hattinin okudugu ayarlarin anlik goruntusu (snapshot).
 *
 *  NEDEN SNAPSHOT: bugun motor Properties.Settings.Default'u dogrudan okuyor,
 *  yani import ortasinda bir ayar degisirse cikti degisebiliyor. Anlik goruntu
 *  alarak import'u tanimi geregi saf hale getiriyoruz - IdempotencyTests'te
 *  belgelenen ToolList sizintisiyla ayni aileden hatalari oldurur.
 *
 *  NEDEN camelCase: property adlari ayar adlariyla birebir ayni. C# konvansiyonuna
 *  aykiri ama donusumu saf metin degistirmeye indirgiyor. PascalCase'e cevirmek,
 *  golden testler yerinde oldugu icin sonradan guvenli ve mekanik bir refactor.
 *
 *  Bu dosya WinForms'a ve Properties.Settings'e BAGIMLI DEGIL - GrblPlotter.Core'a
 *  tasinacak. Doldurma isi Provider uzerinden uygulama tarafinda yapilir.
 *
 *  Bu dosya uretildi: scratchpad/gen-import-settings.ps1
 */

using System;

namespace GrblPlotter
{
    public class ImportSettings
    {
        /// <summary>
        /// Anlik goruntuyu ureten fabrika. Uygulama tarafi Properties.Settings'ten
        /// dolduran bir delegate atar; testler kendi degerlerini verebilir.
        /// Atanmazsa tum ayarlar tip varsayilaninda kalir.
        /// </summary>
        public static Func<ImportSettings> Provider { get; set; } = () => new ImportSettings();

        /// <summary>Yurutulmekte olan import'un ayarlari.</summary>
        public static ImportSettings Current { get; private set; } = new ImportSettings();

        /// <summary>Import basinda cagrilir - o andan itibaren ayarlar donmez.</summary>
        public static void Refresh()
        {
            Current = Provider() ?? new ImportSettings();
        }

        public string colorPaletteLastLoaded { get; set; }
        public decimal createTextHersheySmoothCurveFittingError { get; set; }
        public string ctrl4thName { get; set; }
        public bool ctrl4thUse { get; set; }
        public bool ctrlLineEndEnable { get; set; }
        public string ctrlLineEndText { get; set; }
        public bool ctrlLineNumbers { get; set; }
        public bool ctrlToolChange { get; set; }
        public bool ctrlToolChangeEmpty { get; set; }
        public decimal ctrlToolChangeEmptyNr { get; set; }
        public string ctrlToolCommandGripperClose { get; set; }
        public string ctrlToolCommandGripperOpen { get; set; }
        public decimal ctrlToolScriptDelay { get; set; }
        public string ctrlToolScriptGet { get; set; }
        public string ctrlToolScriptProbe { get; set; }
        public string ctrlToolScriptPut { get; set; }
        public string ctrlToolScriptSelect { get; set; }
        public string DeviceLaserCmndAirOff { get; set; }
        public string DeviceLaserCmndAirOn { get; set; }
        public bool DeviceLaserOffsetOrigin { get; set; }
        public decimal DeviceLaserOffsetOriginX { get; set; }
        public decimal DeviceLaserOffsetOriginY { get; set; }
        public decimal DeviceLaserPasses { get; set; }
        public bool DeviceLaserPathOptimation { get; set; }
        public decimal DeviceLaserPower { get; set; }
        public decimal DeviceLaserPowerMin { get; set; }
        public decimal DeviceLaserToolDiameter { get; set; }
        public bool DeviceLaserZEnable { get; set; }
        public bool DevicePlotterAddZGradientEnable { get; set; }
        public decimal DevicePlotterAddZGradientRampLength { get; set; }
        public decimal DevicePlotterAddZGradientStepWidth { get; set; }
        public bool DevicePlotterDepthControl { get; set; }
        public bool DevicePlotterOffsetOrigin { get; set; }
        public decimal DevicePlotterOffsetOriginX { get; set; }
        public decimal DevicePlotterOffsetOriginY { get; set; }
        public bool DevicePlotterPathOptimation { get; set; }
        public bool DevicePlotterPenChangeRBAutomatic { get; set; }
        public bool DevicePlotterPenChangeRBManual { get; set; }
        public decimal DevicePlotterToolDiameter { get; set; }
        public decimal DevicePlotterZDown { get; set; }
        public decimal DevicePlotterZP93 { get; set; }
        public decimal DevicePlotterZP94 { get; set; }
        public bool DeviceRouterOffsetOrigin { get; set; }
        public decimal DeviceRouterOffsetOriginX { get; set; }
        public decimal DeviceRouterOffsetOriginY { get; set; }
        public bool DeviceRouterPathOptimation { get; set; }
        public decimal DeviceRouterSpindle { get; set; }
        public decimal DeviceRouterToolDiameter { get; set; }
        public decimal DeviceRouterZDown { get; set; }
        public bool guiExtendedLoggingEnabled { get; set; }
        public decimal importAssumeAsEqualDistance { get; set; }
        public decimal importBezierLineSegmentsCnt { get; set; }
        public string importCircleToDotScript { get; set; }
        public decimal importCircleToDotScriptCount { get; set; }
        public bool importCSVAutomatic { get; set; }
        public decimal importCSVColumnX { get; set; }
        public decimal importCSVColumnY { get; set; }
        public decimal importCSVColumnZ { get; set; }
        public string importCSVDelimeter { get; set; }
        public bool importCSVProzessAsLine { get; set; }
        public bool importCSVProzessZ { get; set; }
        public decimal importCSVScaleX { get; set; }
        public decimal importCSVScaleY { get; set; }
        public decimal importCSVScaleZ { get; set; }
        public decimal importCSVStartLine { get; set; }
        public bool importDepthFromWidth { get; set; }
        public decimal importDepthFromWidthMax { get; set; }
        public decimal importDepthFromWidthMin { get; set; }
        public bool importDepthFromWidthRamp { get; set; }
        public bool importDXFDontPlot { get; set; }
        public bool importDXFSwitchWhite { get; set; }
        public bool importDXFToolIndex { get; set; }
        public bool importDXFUseZ { get; set; }
        public decimal importFigureMaxAmount { get; set; }
        public bool importGCAddComments { get; set; }
        public string importGCAux1Axis { get; set; }
        public bool importGCAux1Enable { get; set; }
        public decimal importGCAux1Factor { get; set; }
        public bool importGCAux1SumUp { get; set; }
        public decimal importGCAux1ZFactor { get; set; }
        public int importGCAux1ZMode { get; set; }
        public bool importGCAux1ZUse { get; set; }
        public string importGCAux2Axis { get; set; }
        public bool importGCAux2Enable { get; set; }
        public decimal importGCAux2Factor { get; set; }
        public bool importGCAux2SumUp { get; set; }
        public decimal importGCAux2ZFactor { get; set; }
        public int importGCAux2ZMode { get; set; }
        public bool importGCAux2ZUse { get; set; }
        public bool importGCCompress { get; set; }
        public bool importGCConvertToPolar { get; set; }
        public decimal importGCDecPlaces { get; set; }
        public decimal importGCDragKnifeAngle { get; set; }
        public bool importGCDragKnifeEnable { get; set; }
        public decimal importGCDragKnifeLength { get; set; }
        public decimal importGCDragKnifePercent { get; set; }
        public bool importGCDragKnifePercentEnable { get; set; }
        public bool importGCDragKnifeUse { get; set; }
        public string importGCFooter { get; set; }
        public string importGCHeader { get; set; }
        public bool importGCIndEnable { get; set; }
        public string importGCIndPenDown { get; set; }
        public string importGCIndPenUp { get; set; }
        public bool importGCLineSegmentation { get; set; }
        public bool importGCLineSegmentEquidistant { get; set; }
        public decimal importGCLineSegmentLength { get; set; }
        public bool importGCNoArcs { get; set; }
        public decimal importGCPWMDlyDown { get; set; }
        public decimal importGCPWMDlyP93 { get; set; }
        public decimal importGCPWMDlyP94 { get; set; }
        public decimal importGCPWMDlyUp { get; set; }
        public decimal importGCPWMDown { get; set; }
        public bool importGCPWMEnable { get; set; }
        public decimal importGCPWMP93 { get; set; }
        public decimal importGCPWMP94 { get; set; }
        public bool importGCPWMSkipM30 { get; set; }
        public string importGCPWMTextP93 { get; set; }
        public string importGCPWMTextP94 { get; set; }
        public decimal importGCPWMUp { get; set; }
        public decimal importGCPWMZero { get; set; }
        public bool importGCRelative { get; set; }
        public bool importGCSDirM3 { get; set; }
        public decimal importGCSegment { get; set; }
        public decimal importGCSpindleDelay { get; set; }
        public bool importGCSpindleToggle { get; set; }
        public bool importGCSpindleToggleLaser { get; set; }
        public decimal importGCSSpeed { get; set; }
        public bool importGCSubEnable { get; set; }
        public bool importGCSubFirst { get; set; }
        public bool importGCSubPenUpDown { get; set; }
        public string importGCSubroutine { get; set; }
        public decimal importGCTangentialAngle { get; set; }
        public decimal importGCTangentialAngleDevi { get; set; }
        public string importGCTangentialAxis { get; set; }
        public bool importGCTangentialEnable { get; set; }
        public bool importGCTangentialRange { get; set; }
        public decimal importGCTangentialShortening { get; set; }
        public bool importGCTangentialShorteningEnable { get; set; }
        public decimal importGCTangentialTurn { get; set; }
        public bool importGCTool { get; set; }
        public decimal importGCToolDefNr { get; set; }
        public bool importGCToolDefNrUse { get; set; }
        public bool importGCToolListUse { get; set; }
        public bool importGCToolM0 { get; set; }
        public bool importGCTTSSpeed { get; set; }
        public bool importGCTTXYFeed { get; set; }
        public bool importGCTTZAxis { get; set; }
        public decimal importGCXYFeed { get; set; }
        public decimal importGCZDown { get; set; }
        public bool importGCZEnable { get; set; }
        public decimal importGCZFeed { get; set; }
        public bool importGCZIncEnable { get; set; }
        public bool importGCZIncNoZUp { get; set; }
        public decimal importGCZIncrement { get; set; }
        public bool importGCZIncStartZero { get; set; }
        public bool importGCZPreventSpindle { get; set; }
        public decimal importGCZUp { get; set; }
        public bool importGerberFillEnable { get; set; }
        public decimal importGerberFillToolDiameter { get; set; }
        public bool importGerberTypeEnable { get; set; }
        public string importGerberTypeKnife { get; set; }
        public string importGerberTypeM19 { get; set; }
        public string importGerberTypePen { get; set; }
        public bool importGraphicAddFrameApplyRadius { get; set; }
        public decimal importGraphicAddFrameDistance { get; set; }
        public bool importGraphicAddFrameEnable { get; set; }
        public string importGraphicAddFramePenColor { get; set; }
        public string importGraphicAddFramePenLayer { get; set; }
        public decimal importGraphicAddFramePenWidth { get; set; }
        public bool importGraphicClip { get; set; }
        public decimal importGraphicClipAngle { get; set; }
        public bool importGraphicClipAngleEnable { get; set; }
        public bool importGraphicClipEnable { get; set; }
        public string importGraphicClipGCode { get; set; }
        public bool importGraphicClipGetDimAuto { get; set; }
        public bool importGraphicClipOffsetApply { get; set; }
        public decimal importGraphicClipOffsetX { get; set; }
        public decimal importGraphicClipOffsetY { get; set; }
        public bool importGraphicClipSkipCode { get; set; }
        public bool importGraphicDevelopmentEnable { get; set; }
        public decimal importGraphicDevelopmentFeedAfter { get; set; }
        public bool importGraphicDevelopmentFeedInvert { get; set; }
        public bool importGraphicDevelopmentFeedX { get; set; }
        public bool importGraphicDevelopmentNoCurve { get; set; }
        public decimal importGraphicDevelopmentNotchDistance { get; set; }
        public bool importGraphicDevelopmentNotchLift { get; set; }
        public decimal importGraphicDevelopmentNotchWidth { get; set; }
        public decimal importGraphicDevelopmentNotchZCut { get; set; }
        public decimal importGraphicDevelopmentNotchZNotch { get; set; }
        public decimal importGraphicDevelopmentToolAngle { get; set; }
        public bool importGraphicExtendPathEnable { get; set; }
        public decimal importGraphicExtendPathValue { get; set; }
        public bool importGraphicFilterChoiceRemove { get; set; }
        public bool importGraphicFilterEnable { get; set; }
        public string importGraphicFilterListKeep { get; set; }
        public string importGraphicFilterListRemove { get; set; }
        public decimal importGraphicHatchFillAngle { get; set; }
        public decimal importGraphicHatchFillAngle2 { get; set; }
        public bool importGraphicHatchFillAngleInc { get; set; }
        public bool importGraphicHatchFillCross { get; set; }
        public bool importGraphicHatchFillDash { get; set; }
        public bool importGraphicHatchFillDeletePath { get; set; }
        public decimal importGraphicHatchFillDistance { get; set; }
        public bool importGraphicHatchFillEnable { get; set; }
        public decimal importGraphicHatchFillInset { get; set; }
        public bool importGraphicHatchFillInsetEnable { get; set; }
        public bool importGraphicHatchFillInsetEnable2 { get; set; }
        public bool importGraphicHatchFillNoise { get; set; }
        public decimal importGraphicHatchFillOffset { get; set; }
        public bool importGraphicHatchFillOffsetInc { get; set; }
        public bool importGraphicLargestLast { get; set; }
        public decimal importGraphicLeadInDistance { get; set; }
        public bool importGraphicLeadInEnable { get; set; }
        public bool importGraphicLeadTopZUp { get; set; }
        public decimal importGraphicMultiplyGraphicsDimX { get; set; }
        public decimal importGraphicMultiplyGraphicsDimY { get; set; }
        public decimal importGraphicMultiplyGraphicsDistance { get; set; }
        public bool importGraphicMultiplyGraphicsEnable { get; set; }
        public decimal importGraphicNoiseAmplitude { get; set; }
        public decimal importGraphicNoiseDensity { get; set; }
        public bool importGraphicNoiseEnable { get; set; }
        public bool importGraphicOffsetLargestLast { get; set; }
        public bool importGraphicOffsetLargestRemove { get; set; }
        public bool importGraphicOffsetOrigin { get; set; }
        public decimal importGraphicOffsetOriginX { get; set; }
        public decimal importGraphicOffsetOriginY { get; set; }
        public bool importGraphicSortDimension { get; set; }
        public bool importGraphicSortDistance { get; set; }
        public bool importGraphicSortDistanceAllowRotate { get; set; }
        public int importGraphicSortDistanceStart { get; set; }
        public decimal importGraphicTileAddOnX { get; set; }
        public decimal importGraphicTileX { get; set; }
        public decimal importGraphicTileY { get; set; }
        public bool importGraphicWireBenderAngleAbsolute { get; set; }
        public decimal importGraphicWireBenderAngleAddOn { get; set; }
        public string importGraphicWireBenderCodeCut { get; set; }
        public string importGraphicWireBenderCodePegOff { get; set; }
        public string importGraphicWireBenderCodePegOn { get; set; }
        public bool importGraphicWireBenderEnable { get; set; }
        public decimal importGraphicWireBenderRadius { get; set; }
        public int importGroupItem { get; set; }
        public bool importGroupObjects { get; set; }
        public int importGroupSort { get; set; }
        public bool importGroupSortInvert { get; set; }
        public decimal importImageSMax { get; set; }
        public decimal importImageSMin { get; set; }
        public bool importLineDashPattern { get; set; }
        public bool importLineDashPatternG0 { get; set; }
        public uint importLoggerSettings { get; set; }
        public bool importPauseElement { get; set; }
        public bool importPausePenDown { get; set; }
        public decimal importPDNDpi { get; set; }
        public bool importPDNLayerVisible { get; set; }
        public decimal importPDNWidth { get; set; }
        public bool importPWMFromWidth { get; set; }
        public bool importRemoveShortMovesEnable { get; set; }
        public decimal importRemoveShortMovesLimit { get; set; }
        public decimal importRepeatCnt { get; set; }
        public bool importRepeatComplete { get; set; }
        public bool importRepeatEnable { get; set; }
        public bool importRepeatEnableAll { get; set; }
        public bool importSVGAddComments { get; set; }
        public bool importSVGAddOnEnable { get; set; }
        public string importSVGAddOnFile { get; set; }
        public int importSVGAddOnPosition { get; set; }
        public decimal importSVGAddOnScale { get; set; }
        public bool importSVGApplyFill { get; set; }
        public bool importSVGCircleToDot { get; set; }
        public bool importSVGCircleToDotS { get; set; }
        public bool importSVGCircleToDotZ { get; set; }
        public bool importSVGDontPlot { get; set; }
        public bool importSVGDPI96 { get; set; }
        public decimal importSVGMaxSize { get; set; }
        public bool importSVGMetaData { get; set; }
        public bool importSVGNodesOnly { get; set; }
        public bool importSVGPathNewFigure { get; set; }
        public bool importSVGRezise { get; set; }
        public bool importUnitGCode { get; set; }
        public bool importUnitmm { get; set; }
        public bool importVectorizeAlgorithmPoTrace { get; set; }
        public bool importVectorizeAutomatic { get; set; }
        public bool importVectorizeDetectTransparency { get; set; }
        public bool importVectorizeDpiFromImage { get; set; }
        public bool importVectorizeInvertResult { get; set; }
        public bool importVectorizeOptimize1 { get; set; }
        public bool importVectorizeOptimize2 { get; set; }
        public decimal importVectorizePoTraceAlphamax { get; set; }
        public bool importVectorizePoTraceCurveoptimizing { get; set; }
        public decimal importVectorizePoTraceOpttolerance { get; set; }
        public decimal importVectorizePoTraceTurdsize { get; set; }
        public bool importVectorizeSetWidthOfImage { get; set; }
        public decimal importVectorizeSmoothCycles { get; set; }
        public decimal importVectorizeThreshold { get; set; }
        public decimal machineLimitsHomeX { get; set; }
        public decimal machineLimitsHomeY { get; set; }
        public decimal machineLimitsRangeX { get; set; }
        public decimal machineLimitsRangeY { get; set; }
        public bool multipleLoadByX { get; set; }
        public decimal multipleLoadGap { get; set; }
        public bool multipleLoadLimitNo { get; set; }
        public decimal tabletSizePen { get; set; }
        public string toolTableLastLoaded { get; set; }
        public decimal toolTableOffsetA { get; set; }
        public decimal toolTableOffsetX { get; set; }
        public decimal toolTableOffsetY { get; set; }
        public decimal toolTableOffsetZ { get; set; }
        public string useCaseLastLoaded { get; set; }
    }
}
