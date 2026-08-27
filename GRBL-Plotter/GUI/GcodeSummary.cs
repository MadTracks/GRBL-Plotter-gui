/*  Import ozeti (kullaniciya gosterilen yerellestirilmis HTML raporu).
 *
 *  NEDEN BURADA: bu bir SUNUM isi, motor degil. Graphic2GCodeRelated.cs icinden
 *  buraya tasindi cunku G-code uretim yolunun ona sifir referansi var - sadece
 *  MainFormLoadFile kullaniyor. Tasinmasi Core adayindan ~55 Localization.GetString
 *  cagrisini, Grbl.GetSetting ve MessageText bagimliligini birden kaldirdi.
 *
 *  Core'a tasinmayacak; GcodeDefaults ve ImportSettings'i okumasi sorun degil,
 *  bagimlilik yonu GUI -> Core seklinde dogru.
 */

using GrblPlotter.UserControls;   // MyControl - cihaz secimi ozette gosteriliyor
using System;
using System.IO;
using System.Text;

namespace GrblPlotter
{
    public static class GcodeSummary
    {
        //   private static string Summary = "";
        private static readonly StringBuilder Summary = new StringBuilder();

        //	private static readonly string highlightWarn = "style='background-color:yellow;'";
        //	private static readonly string highlightError = "style='background-color:pink;'";
        //    private static readonly string highlightGood = "style='background-color:lightgreen;'";
        //    private static readonly string highlightInfo = "style='background-color:lightyellow;'";

        private static readonly string highlightWarn = " class='highlightWarn'";
        private static readonly string highlightError = " class='highlightError'";
        private static readonly string highlightGood = " class='highlightGood'";
        private static readonly string highlightInfo = " class='highlightInfo'";
        private static readonly string highlightInfo2 = " class='highlightInfo line2'";
        private static readonly string fromTable = "<td class = 'highlightWarn'>" + Localization.GetString("importMessageSourceTooltable") + "</td>";
        private static readonly string fromMetadata = "<td class = 'highlightWarn'>" + Localization.GetString("importMessageSourceMetadata") + "</td>";
        public static string Filename = "";
        public static string Metadata = "";
        public static bool MetadataUse = false;

        public static bool SetFeedXY = false;
        public static bool SetFeedZ = false;
        public static bool SetZEnable = false;
        public static bool SetZUp = false;
        public static bool SetZDown = false;
        public static bool SetPWMEnable = false;
        public static bool SetPWMUp = false;
        public static bool SetPWMZero = false;
        public static bool SetPWMDown = false;
        public static bool SetSpindleEnable = false;
        public static bool SetSpindleSpeed = false;
        public static bool SetLaserEnable = false;


        public static void Reset()
        {
            Filename = "";
            Metadata = "";
            SetFeedXY = SetFeedZ = SetZEnable = SetZUp = SetZDown = false;
            SetPWMEnable = SetPWMUp = SetPWMZero = SetPWMDown = false;
            SetSpindleEnable = SetSpindleSpeed = SetLaserEnable = false;
        }
        public static string Get()
        {
            string tmpWarn;
            string tmpTT;
            string tmpMetadata;
            string tmpHL;
            string background;
            bool useValueFromToolTable = ImportSettings.Current.importGCToolListUse;
            bool connected = Grbl.isConnected;
            int span;

            Summary.Clear();
            Summary.Append(MessageText.HtmlHeader);
            Summary.AppendFormat("<body>\r\n");
            Summary.AppendFormat("<h2>{0}</h2>\r\n", Localization.GetString("importMessageTitle"));
            Summary.AppendFormat("{0} {1}<br>", Localization.GetString("importMessageFileName"), Path.GetFileName(Filename));
            Summary.AppendFormat("{0} {1}<br>", Localization.GetString("importMessageFilePath"), Path.GetDirectoryName(Filename));

            if (Metadata != "")
            {
                if (GcodeDefaults.ErrorsFound > 0)
                    Summary.AppendFormat("<span {0}>{1} Errors:{2}<br>{3}</span><br>\r\n", highlightError, Metadata, GcodeDefaults.ErrorsFound, GcodeDefaults.Errors);
                else
                    Summary.AppendFormat("<span {0}>{1}</span><br>\r\n", highlightWarn, Metadata);
            }
            if (ImportSettings.Current.importGCRelative)
                Summary.AppendFormat("<p {0}>{1}</p>", highlightWarn, Localization.GetString("importMessageRelMovement"));

            if (LoadProperties.MultipleImportFromForm)
            {
                Summary.AppendFormat("<span {0}>{1}</span>\r\n", highlightWarn, Localization.GetString("importMessageAddGraphic"));
            }
            if (useValueFromToolTable)
            {
                Summary.AppendFormat("<span {0}>{1} {2}</span>\r\n", highlightWarn, Localization.GetString("importMessageToolTableNeeded"), Path.GetFileName(ImportSettings.Current.toolTableLastLoaded));
            }


            /* Start general settings */
            Summary.AppendFormat("<br><table class='optlist'>\r\n");
            Summary.AppendFormat(MessageText.HtmlColgroup3);

            string title = Localization.GetString("importMessageGeneralSettings");
            if (MyControl.UseSpecificDevice())
                title += " Device: " + MyControl.GetSelectedDeviceName();
            Summary.AppendFormat("<tr><th colspan='3'>{0}</td></tr>\r\n", title);

            tmpMetadata = "<td></td>"; tmpHL = "";
            if (SetFeedXY) { tmpMetadata = fromMetadata; tmpHL = highlightInfo; }
            tmpTT = (useValueFromToolTable && ImportSettings.Current.importGCTTXYFeed) ? fromTable : tmpMetadata;
            Summary.AppendFormat("<tr{0}><td>{1}</td><td>{2}</td>{3}</tr>\r\n", tmpHL, Localization.GetString("importMessageXYFeed"), GcodeDefaults.FeedXY, tmpTT);
            if (connected)
            {
                background = ((GcodeDefaults.FeedXY > Grbl.GetSetting(110)) || (GcodeDefaults.FeedXY > Grbl.GetSetting(111))) ? highlightError : highlightGood;
                Summary.AppendFormat("<tr{0}><td colspan='3'><a href='https://github.com/gnea/grbl/wiki/Grbl-v1.1-Configuration#110-111-and-112--xyz-max-rate-mmmin' title='Link to grbl on GitHub' target='_blank'>{1}</a> {2} / {3}</td></tr>\r\n", background, Localization.GetString("importMessageMaxXYFeed"), Grbl.GetSetting(110), Grbl.GetSetting(111));
            }
            Summary.AppendFormat("<tr class='line2'><td>{0}</td><td colspan='2'>{1}</td></tr>\r\n", Localization.GetString("importMessageGcodeHeader"), ImportSettings.Current.importGCHeader);
            Summary.AppendFormat("<tr><td>{0}</td><td colspan='2'>{1}</td></tr>\r\n", Localization.GetString("importMessageGcodeFooter"), ImportSettings.Current.importGCFooter);

            tmpMetadata = "<td></td>"; tmpHL = " class='line2'";
            if (SetSpindleSpeed) { tmpMetadata = fromMetadata; tmpHL = highlightInfo2; }
            tmpTT = (useValueFromToolTable && ImportSettings.Current.importGCTTSSpeed) ? fromTable : tmpMetadata;
            string speedPower = SetLaserEnable ? Localization.GetString("importMessageLaserPower") : Localization.GetString("importMessageSpindleSpeed");

            Summary.AppendFormat("<tr{0}><td>{1}</td><td>{2}</td>{3}</tr>\r\n", tmpHL, speedPower, GcodeDefaults.SpindleSpeed, tmpTT);
            if (connected)
            {
                background = (GcodeDefaults.SpindleSpeed > Grbl.GetSetting(30)) ? highlightError : highlightGood;
                Summary.AppendFormat("<tr{0}><td colspan='3'><a href='https://github.com/gnea/grbl/wiki/Grbl-v1.1-Configuration#30---max-spindle-speed-rpm' title='Link to grbl on GitHub' target='_blank'>{1}</a> ($30):{2}</td></tr>\r\n", background, Localization.GetString("importMessageSpindleSpeedMax"), Grbl.GetSetting(30));
            }
            if (GcodeDefaults.LaserEnable)
            {
                Summary.AppendFormat("<tr style='background-color:yellow;'><td colspan='3'>{0}</td></tr>\r\n", Localization.GetString("importMessageLaserMode"));
                tmpMetadata = ImportSettings.Current.importGCSDirM3 ? Localization.GetString("importMessageSpindleDirectionM3") : Localization.GetString("importMessageSpindleDirectionM4");
                Summary.AppendFormat("<tr><td><a href='https://github.com/gnea/grbl/wiki/Grbl-v1.1-Laser-Mode#laser-mode-operation' title='Link to grbl on GitHub' target='_blank'>{0}</a></td><td colspan='2'>{1}</td></tr>\r\n", Localization.GetString("importMessageSpindleDirection"), tmpMetadata);
                if (connected && (Grbl.GetSetting(32) < 1))
                    Summary.AppendFormat("<tr style='background-color:yellow;'><td colspan='3'><a href='https://github.com/gnea/grbl/wiki/Grbl-v1.1-Laser-Mode' title='Link to grbl on GitHub' target='_blank'>{0}</a></td></tr>\r\n", Localization.GetString("importMessageLaserModeNok"));
            }
            Summary.AppendFormat("</table>\r\n");
            /* End general settings */

            /* Start Pen up/down translation */
            Summary.AppendFormat("<br><table class='optlist'>\r\n");
            Summary.AppendFormat(MessageText.HtmlColgroup3);
            Summary.AppendFormat("<tr><th colspan='3'><h2>{0}</h2></th></tr>\r\n", Localization.GetString("importMessagePUD"));
            if (GcodeDefaults.ZEnable)
            {
                tmpMetadata = ""; tmpHL = ""; span = 3;
                if (SetZEnable) { tmpMetadata = fromMetadata; tmpHL = highlightInfo; span = 2; }
                Summary.AppendFormat("<tr{0}><th colspan='{1}' align='left'>{2}</th>{3}</tr>\r\n", tmpHL, span, Localization.GetString("importMessagePUDZ"), tmpMetadata);
                if (ImportSettings.Current.importGCZPreventSpindle)
                {
                    Summary.AppendFormat("<tr style='background-color:yellow;'><td colspan='3'>{0}</td></tr>\r\n", Localization.GetString("importMessagePUDZNoSpindle"));
                }
                tmpMetadata = "<td></td>"; tmpHL = "";
                if (SetFeedZ) { tmpMetadata = fromMetadata; tmpHL = highlightInfo; }
                tmpTT = (useValueFromToolTable && ImportSettings.Current.importGCTTZAxis) ? fromTable : tmpMetadata;
                Summary.AppendFormat("<tr{0}><td>{1}</td><td>{2}</td>{3}</td>\r\n", tmpHL, Localization.GetString("importMessagePUDZFeed"), GcodeDefaults.FeedZ, tmpTT);

                tmpMetadata = "<td></td>"; tmpHL = " class='line2'";
                if (SetZUp) { tmpMetadata = fromMetadata; tmpHL = highlightInfo2; }
                tmpTT = (useValueFromToolTable && ImportSettings.Current.importGCTTZAxis) ? fromTable : tmpMetadata;
                Summary.AppendFormat("<tr{0}><td>{1}</td><td>{2}</td>{3}</tr>\r\n", tmpHL, Localization.GetString("importMessagePUDZUp"), GcodeDefaults.ZUp, tmpTT);

                tmpMetadata = "<td></td>"; tmpHL = "";
                if (SetZDown) { tmpMetadata = fromMetadata; tmpHL = highlightInfo; }
                tmpTT = (useValueFromToolTable && ImportSettings.Current.importGCTTZAxis) ? fromTable : tmpMetadata;
                Summary.AppendFormat("<tr{0}><td>{1}</td><td>{2}</td>{3}</tr>\r\n", tmpHL, Localization.GetString("importMessagePUDZDown"), GcodeDefaults.ZDown, tmpTT);
                if (ImportSettings.Current.importGCZIncEnable)
                {
                    Summary.AppendFormat("<tr class='line2'><td>{0}</td><td>{1}</td>{2}</tr>\r\n", Localization.GetString("importMessagePUDZDepthPass"), ImportSettings.Current.importGCZIncrement, tmpTT);
                    if (ImportSettings.Current.importGCZIncNoZUp)
                    {
                        Summary.AppendFormat("<tr style='background-color:yellow;'><td colspan='3'>{0}</td></tr>\r\n", Localization.GetString("importMessagePUDZDepthPassNoZUp"));
                    }
                }
                if (connected)
                {
                    background = (GcodeDefaults.FeedZ > Grbl.GetSetting(112)) ? highlightWarn : highlightGood;
                    Summary.AppendFormat("<tr{0}><td colspan='3'><a href='https://github.com/gnea/grbl/wiki/Grbl-v1.1-Configuration#30---max-spindle-speed-rpm' title='Link to grbl on GitHub' target='_blank'>{1}</a> {2}</td></tr>\r\n", background, Localization.GetString("importMessagePUDZFeedMax"), Grbl.GetSetting(112));
                }
            }
            if (GcodeDefaults.PWMEnable)
            {
                tmpMetadata = ""; tmpHL = ""; span = 3;
                if (SetPWMEnable) { tmpMetadata = fromMetadata; tmpHL = highlightInfo; span = 2; }
                Summary.AppendFormat("<tr{0}><th colspan='{1}'>{2}</th>{3}</tr>\r\n", tmpHL, span, Localization.GetString("importMessagePUDPWM"), tmpMetadata);
                tmpMetadata = "<td></td>"; tmpHL = "";
                if (SetPWMUp) { tmpMetadata = fromMetadata; tmpHL = highlightInfo; }
                Summary.AppendFormat("<tr{0}><td>{1}</td><td>{2}</td>{3}</tr>\r\n", tmpHL, Localization.GetString("importMessagePUDPWMUp"), GcodeDefaults.PWMUp, tmpMetadata);
                tmpMetadata = "<td></td>"; tmpHL = " class='line2'";
                if (SetPWMZero) { tmpMetadata = fromMetadata; tmpHL = highlightInfo2; }
                Summary.AppendFormat("<tr{0}><td>{1}</td><td>{2}</td>{3}</tr>\r\n", tmpHL, Localization.GetString("importMessagePUDPWMZero"), GcodeDefaults.PWMZero, tmpMetadata);
                tmpMetadata = "<td></td>"; tmpHL = "";
                if (SetPWMDown) { tmpMetadata = fromMetadata; tmpHL = highlightInfo; }
                Summary.AppendFormat("<tr{0}><td>{1}</td><td>{2}</td>{3}</tr>\r\n", tmpHL, Localization.GetString("importMessagePUDPWMDown"), GcodeDefaults.PWMDown, tmpMetadata);
                if (connected)
                {
                    tmpWarn = ((Math.Min(GcodeDefaults.PWMUp, GcodeDefaults.PWMDown) < Grbl.GetSetting(31)) ||
                        (Math.Max(GcodeDefaults.PWMUp, GcodeDefaults.PWMDown) > Grbl.GetSetting(30))) ? highlightWarn : highlightGood;
                    Summary.AppendFormat("<tr{0}><td colspan='3'><a href='https://grbl-plotter.de/index.php?id=quick-guide&setlang=en#pwm' title='Link to grbl-Plotter website' target='_blank'>grbl PWM</a> Min.($31):{1}  Max.($30):{2}</td></tr>\r\n", tmpWarn, Grbl.GetSetting(31), Grbl.GetSetting(30));
                }
            }
            if (GcodeDefaults.SpindleEnable)
            {
                tmpMetadata = ""; tmpHL = ""; span = 3;
                if (SetSpindleEnable) { tmpMetadata = fromMetadata; tmpHL = highlightInfo; span = 2; }
                Summary.AppendFormat("<tr{0}><th colspan='{1}'>{2}</th>{3}</tr>\r\n", tmpHL, span, Localization.GetString("importMessagePUDSpindle"), tmpMetadata);
                Summary.AppendFormat("<tr><td colspan='3'>-</td></tr>\r\n");
            }
            if (ImportSettings.Current.importGCIndEnable)
            {
                Summary.AppendFormat("<tr><th colspan='3' align='left'>{0}</th></tr>\r\n", Localization.GetString("importMessagePUDIndividual"));
                Summary.AppendFormat("<tr><td>{0}</td><td colspan='2'>{1}</td></tr>\r\n", Localization.GetString("importMessagePUDPenUp"), ImportSettings.Current.importGCIndPenUp);
                Summary.AppendFormat("<tr><td>{0}</td><td colspan='2'>{1}</td></tr>\r\n", Localization.GetString("importMessagePUDPenDown"), ImportSettings.Current.importGCIndPenDown);
            }
            Summary.AppendFormat("</table>\r\n");
            /* End Pen up/down translation */

            /* Start options1 */
            Summary.AppendFormat("<br><table class='optlist'>\r\n");

            StringBuilder options = new StringBuilder();
            if (ImportSettings.Current.importSVGNodesOnly) options.AppendFormat("<li>{0}</li>\r\n", Localization.GetString("importMessageOptionNodesOnly"));
            if (ImportSettings.Current.importDepthFromWidth)
            { options.AppendFormat("<li>{0} (Z {1} - {2})</li>\r\n", Localization.GetString("importMessageOptionZFromWidth"), ImportSettings.Current.importDepthFromWidthMin, ImportSettings.Current.importDepthFromWidthMax); }
            if (ImportSettings.Current.importPWMFromWidth)
            { options.AppendFormat("<li>{0} (S {1} - {2})</li>\r\n", Localization.GetString("importMessageOptionSFromWidth"), ImportSettings.Current.importImageSMin, ImportSettings.Current.importImageSMax); }
            if (ImportSettings.Current.importSVGCircleToDot) options.AppendFormat("<li>{0}</li>\r\n", Localization.GetString("importMessageOptionCircleToDot"));
            if (ImportSettings.Current.importSVGCircleToDotZ) options.AppendFormat("<li>{0}</li>\r\n", Localization.GetString("importMessageOptionCircleRadiusToZ"));
            if (ImportSettings.Current.importSVGCircleToDotS) options.AppendFormat("<li>{0}</li>\r\n", Localization.GetString("importMessageOptionCircleRadiusToS"));
            if (options.Length > 3)
            {
                Summary.AppendFormat("<tr><th>{0}</th></tr>\r\n", Localization.GetString("importMessageOption1"));
                Summary.Append("<tr><td align='left'>\r\n");
                Summary.Append("<ul>\r\n");
                Summary.Append(options);
                Summary.Append("</ul>\r\n");
                Summary.Append("</td></tr>\r\n");
            }
            else
                Summary.AppendFormat("<tr><th><a href='https://grbl-plotter.de/index.php?id=form-setup#pathinterpretation' title='Link to grbl-Plotter website' target='_blank'>{0}</a></th></tr>\r\n", Localization.GetString("importMessageOption1Link"));

            Summary.AppendFormat("</table>\r\n");

            /* Start options2 */
            Summary.AppendFormat("<br><table class='optlist'>\r\n");

            options.Clear();
            if (ImportSettings.Current.importGraphicFilterEnable) options.AppendFormat("<li>{0}</li>\r\n", Localization.GetString("importMessageOptionFilter"));
            if (ImportSettings.Current.importGraphicHatchFillEnable ||
                ImportSettings.Current.importSVGApplyFill)
            { options.AppendFormat("<li>{0} ({1} units)</li>\r\n", Localization.GetString("importMessageOptionHatchFill"), ImportSettings.Current.importGraphicHatchFillDistance); }
            if (ImportSettings.Current.importGraphicClipEnable) options.AppendFormat("<li>{0}</li>\r\n", Localization.GetString("importMessageOptionClip"));
            if (ImportSettings.Current.importGCTangentialEnable) options.AppendFormat("<li>{0}</li>\r\n", Localization.GetString("importMessageOptionTangential"));
            if (ImportSettings.Current.importGCDragKnifeEnable) options.AppendFormat("<li>{0}</li>\r\n", Localization.GetString("importMessageOptionDragTool"));
            if (ImportSettings.Current.importGraphicExtendPathEnable)
            { options.AppendFormat("<li>{0} ({1} units)</li>\r\n", Localization.GetString("importMessageOptionExtend"), ImportSettings.Current.importGraphicExtendPathValue); }
            if (ImportSettings.Current.importGraphicDevelopmentEnable) options.AppendFormat("<li>{0}</li>\r\n", Localization.GetString("importMessageOptionOutlineDevelop"));
            if (ImportSettings.Current.importGraphicWireBenderEnable) options.AppendFormat("<li>{0}</li>\r\n", Localization.GetString("importMessageOptionWireBender"));
            if (options.Length > 3)
            {
                Summary.AppendFormat("<tr><th>{0}</th></tr>\r\n", Localization.GetString("importMessageOption2"));
                Summary.Append("<tr><td align='left'>\r\n");
                Summary.Append("<ul>\r\n");
                Summary.Append(options);
                Summary.Append("</ul>\r\n");
                Summary.Append("</td></tr>\r\n");
            }
            else
                Summary.AppendFormat("<tr><th><a href='https://grbl-plotter.de/index.php?id=form-setup#pathmodification' title='Link to grbl-Plotter website' target='_blank'>{0}</a></th></tr>\r\n", Localization.GetString("importMessageOption2Link"));


            Summary.Append("</table><br>\r\n");
            Summary.Append(MessageText.GetStreamingOptions());
            //        Summary.Append("<br>\r\n");
            Summary.Append(MessageText.GetGrblSettings());
            //       Summary.Append("<br>\r\n");
            Summary.Append("<br><br></body></html>\r\n");
            return Summary.ToString();
        }
    }
}
