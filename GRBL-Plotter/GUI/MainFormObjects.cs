/*  GRBL-Plotter. Another GCode sender for GRBL.
    This file is part of the GRBL-Plotter application.
   
    Copyright (C) 2015-2026 Sven Hasemann contact: svenhb@web.de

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
/*
 * 2020-03-11 add gui class
 * 2020-05-01 add setDimensionArc
 * 2020-07-26 fix setDimensionCircle line 371
 * 2020-09-30 Preset variable GMIZ and GMAZ with Properties.ListSettings.Default.importGCZUp and -Down
 * 2021-07-27 code clean up / code quality
 * 2021-11-22 change AppDataFolder start-path
 * 2021-11-23 line 688 add check (form != null)
 * 2021-11-29 add SaveEncoding array
 * 2021-12-14 add log path 
 * 2022-01-02 add MakeAbsolutePath (from ControlSetup.cs)
 * 2022-11-24 line 99 InsertVariable check length
 * 2023-03-04 l:68 f:Datapath add path for "data"
 * 2023-03-04 l:68 f:Datapath add path for "filter"
 * 2024-01-20 l:484 f: struct ImgPoint change from float to double
 * 2024-08-24 l:126 f:MakeAbsolutePath add try catch for Path.IsPathRooted
 * 2026-04-09 GUI rework for vers. 1.8.0.0
 * 2026-04-09 Add ColorPalette
 * 2026-06-06 fclinton: Bulk text-from-spreadsheet automation (xlsx import, text size/align/line, verify dimension, goto) #467
*/

using GrblPlotter.Resources;
using Microsoft.Win32;
using NLog;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

namespace GrblPlotter
{

    public static class MyApplication
    {
        private static readonly string VersionAddOn = "";   // ".a"

        internal static bool ESCwasPressed = false;

        public static string GetVersion()
        { return System.Windows.Forms.Application.ProductVersion.ToString() + VersionAddOn; }

        /* date/time of compilation */
        public static string GetCompilationDate()
        { return GetLinkerTimestampUtc(System.Reflection.Assembly.GetExecutingAssembly()).ToString("yyyy-MM-dd"); }
        public static DateTime GetLinkerTimestampUtc(System.Reflection.Assembly assembly)
        {
            var location = assembly.Location;
            if (!string.IsNullOrEmpty(location))
                return GetLinkerTimestampUtc(location);
            else
                return DateTime.MinValue;
        }
        public static DateTime GetLinkerTimestampUtc(string filePath)
        {
            const int peHeaderOffset = 60;
            const int linkerTimestampOffset = 8;
            var bytes = new byte[2048];

            try
            {
                using (var file = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    file.Read(bytes, 0, bytes.Length);
                }
            }
            catch
            { return DateTime.MinValue; }

            var headerPos = BitConverter.ToInt32(bytes, peHeaderOffset);
            var secondsSince1970 = BitConverter.ToInt32(bytes, headerPos + linkerTimestampOffset);
            var dt = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            return dt.AddSeconds(secondsSince1970);
        }

    }

    public static class Datapath
    {
        // Trace, Debug, Info, Warn, Error, Fatal
        private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();
        
        // https://stackoverflow.com/questions/66430190/how-do-i-get-access-to-c-program-files-in-c-sharp
        internal static string Application = System.Windows.Forms.Application.StartupPath;
        //        public static string AppDataFolder = System.IO.Path.GetDirectoryName(System.Windows.Forms.Application.CommonAppDataPath);   // without vers.ToolNr
        // https://stackoverflow.com/questions/10563148/where-is-the-correct-place-to-store-my-application-specific-data#:~:text=AppData%20(maps%20to%20C%3A%5C,their%20save%20games%20into%20Environment.
        // https://docs.microsoft.com/en-us/dotnet/api/system.environment.specialfolder?view=netframework-4.7.2
        internal static string AppDataFolder = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);   // will be changed by MainFormUpdate()-GetAppDataPath
        public static string Automations { get => AppDataFolder + "\\data\\automations"; }
        public static string Fonts { get => AppDataFolder + "\\data\\fonts"; }
        public static string Tools { get => AppDataFolder + "\\data\\tools"; }
        public static string Schemas { get => AppDataFolder + "\\data\\schemas"; }
        public static string ColorPalette { get => AppDataFolder + "\\data\\palettes"; }
        public static string Scripts { get => AppDataFolder + "\\data\\scripts"; }
        public static string Usecases { get => AppDataFolder + "\\data\\usecases"; }
        public static string Examples { get => AppDataFolder + "\\data\\examples"; }
        public static string Extension { get => AppDataFolder + "\\data\\extensions"; }
        public static string Buttons { get => AppDataFolder + "\\data\\buttons"; }
        public static string Jogpath { get => AppDataFolder + "\\data\\jogpaths"; }
        public static string Filter { get => AppDataFolder + "\\data\\filters"; }
        public static string RecentFile { get => AppDataFolder + "\\Recent.txt"; }
        public static string LogFiles { get => AppDataFolder + "\\logfiles"; }
        public static string Data { get => AppDataFolder + "\\data"; }

        public static string Hotkeys { get => AppDataFolder + "\\data\\hotkeys.xml"; }
        public static string Papersize { get => AppDataFolder + "\\data\\papersize.xml"; }

		public static string HelpURL { get => "https://grbl-plotter.de/index.php"; }

        public static string MakeAbsolutePath(string fileName)
        {
            if (fileName.ToLower().StartsWith("http"))
            { return fileName; }
            if (fileName.ToLower().StartsWith("ftp"))
            { return fileName; }

            try
            {
                if (Path.IsPathRooted(fileName))
                { return fileName; }
            }
            catch (Exception Ex)
            {
                Logger.Error(Ex, " MakeAbsolutePath '{0}'", fileName);
                return fileName;
            }
            return Path.Combine(Datapath.AppDataFolder, fileName);
        }
    }

    public static class GuiVariables
    {
        // origin of imported file onload = Properties.ListSettings.Default.importGraphicOffsetOriginX
        /* Yerlestirme imleci GCodeCreation\ImportPlacement.cs'e tasindi - ilerletme
         * mantigi motorda. Bunlar gecis yonlendiricileri; uygulama tarafindaki 19
         * cagri yeri degismeden calissin diye duruyorlar. YENI KOD KULLANMASIN.  */
        internal static double offsetOriginX
        { get => ImportPlacement.offsetOriginX; set => ImportPlacement.offsetOriginX = value; }
        internal static double offsetOriginY
        { get => ImportPlacement.offsetOriginY; set => ImportPlacement.offsetOriginY = value; }

        // Trace, Debug, Info, Warn, Error, Fatal
        private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();

        internal static Encoding[] SaveEncoding = { Encoding.Unicode, Encoding.ASCII, Encoding.UTF8, Encoding.GetEncoding("iso-8859-1") };
        internal static Dictionary<string, double> variable = new Dictionary<string, double>();
        public static string InsertVariable(string line)//, Dictionary<string, double> variable)
        {
            if (!string.IsNullOrEmpty(line) && line.Length > 5)        // min length needed to be replaceable: x#TOLX
            {
                int pos, posold = 0;
                double myvalue;
                string myvar, mykey;
                int safetyExit = 6;
                do
                {
                    pos = line.IndexOf('#', posold);				// not found, pos = -1
                    if (pos > 0)
                    {
                        if (pos <= (line.Length - 5))				// max pos exceeded?
                        {
                            myvar = line.Substring(pos, 5);
                            mykey = myvar.Substring(1);             // get variable

                            if (variable.ContainsKey(mykey))
                            {
                                myvalue = variable[mykey];
                                line = line.Replace(myvar, string.Format("{0:0.000}", myvalue));
                            }
                            else
                            { Logger.Error("⚠⚠⚠ InsertVariable '{0}' not found in '{1}'", mykey, line); }
                        }
                        else
                        { Logger.Error("⚠⚠⚠ InsertVariable pos:{0} string is too short in '{1}'", pos, line); pos = -1; }
                    }
                    posold = pos + 5;
                } while ((pos > 0) && (safetyExit-- > 0));
            }
            return line.Replace(',', '.');
        }
        public static void ResetVariables()	// used in MainForm-sendCommand-376 and MainFormLoadFile-setGcodeVariables 1617
        {
            offsetOriginX = (double)Properties.Settings.Default.importGraphicOffsetOriginX;
            offsetOriginY = (double)Properties.Settings.Default.importGraphicOffsetOriginY;

            variable.Clear();
            variable.Add("GMIX", 0.0); // Graphic Minimum X
            variable.Add("GMAX", 0.0); // Graphic Maximum X
            variable.Add("GCTX", 0.0); // Graphic Center X
            variable.Add("GMIY", 0.0); // Graphic Minimum Y
            variable.Add("GMAY", 0.0); // Graphic Maximum Y
            variable.Add("GCTY", 0.0); // Graphic Center Y
            variable.Add("GMIZ", (double)Properties.Settings.Default.importGCZDown); 	// Graphic Minimum Z
            variable.Add("GMAZ", (double)Properties.Settings.Default.importGCZUp); 		// Graphic Maximum Z
            variable.Add("GCTZ", (double)(Properties.Settings.Default.importGCZDown + Properties.Settings.Default.importGCZUp) / 2); // Graphic Center Z
            variable.Add("GMIS", (double)Properties.Settings.Default.importGCPWMDown);
            variable.Add("GMAS", (double)Properties.Settings.Default.importGCPWMUp);
            variable.Add("GZES", (double)Properties.Settings.Default.importGCPWMZero);
            variable.Add("GCTS", (double)(Properties.Settings.Default.importGCPWMDown + Properties.Settings.Default.importGCPWMUp) / 2);
            WriteDimensionToRegistry();
        }

        public static void WriteDimensionToRegistry()
        {
            const string reg_key0 = "HKEY_CURRENT_USER\\SOFTWARE\\GRBL-Plotter";
            const string reg_key = "HKEY_CURRENT_USER\\SOFTWARE\\GRBL-Plotter\\Dimension";
            try
            {
                Registry.SetValue(reg_key, "GMIX", variable["GMIX"]);
                Registry.SetValue(reg_key, "GMAX", variable["GMAX"]);
                Registry.SetValue(reg_key, "GCTX", variable["GCTX"]);
                Registry.SetValue(reg_key, "GMIY", variable["GMIY"]);
                Registry.SetValue(reg_key, "GMAY", variable["GMAY"]);
                Registry.SetValue(reg_key, "GCTY", variable["GCTY"]);
                Registry.SetValue(reg_key0, "offsetX", "0.0");
                Registry.SetValue(reg_key0, "offsetY", "0.0");
                Registry.SetValue(reg_key0, "rotate", "0.0");
            }
            catch (Exception Ex) { Logger.Error(Ex, "WriteDimensionToRegistry "); };
        }
        public static void WriteSettingsToRegistry()
        {
            const string reg_key0 = "HKEY_CURRENT_USER\\SOFTWARE\\GRBL-Plotter";
            const string reg_key = "HKEY_CURRENT_USER\\SOFTWARE\\GRBL-Plotter\\GCodeSettings";
            try
            {
                Registry.SetValue(reg_key, "DecimalPlaces", Properties.Settings.Default.importGCDecPlaces);
                Registry.SetValue(reg_key, "XY_FeedRate", Properties.Settings.Default.importGCXYFeed);
                Registry.SetValue(reg_key, "Z_FeedRate", Properties.Settings.Default.importGCZFeed);
                Registry.SetValue(reg_key, "Z_Save", Properties.Settings.Default.importGCZUp);
                Registry.SetValue(reg_key, "Z_Engrave", Properties.Settings.Default.importGCZDown);
                Registry.SetValue(reg_key, "SpindleSpeed", Properties.Settings.Default.guiSpindleSpeed);
                Registry.SetValue(reg_key, "SpindleDelay", Properties.Settings.Default.importGCSpindleDelay);
                Registry.SetValue(reg_key, "GcodeHeader", Properties.Settings.Default.importGCHeader);
                Registry.SetValue(reg_key, "GcodeFooter", Properties.Settings.Default.importGCFooter);
                Registry.SetValue(reg_key0, "update", 0, RegistryValueKind.DWord);		// will be checked in MainForm-MainTimer_Tick
                Registry.SetValue(reg_key0, "trigger", 0, RegistryValueKind.DWord);		// will be checked in MainForm-MainTimer_Tick
                Registry.SetValue(reg_key0, "start", 0, RegistryValueKind.DWord);		// will be checked in MainForm-MainTimer_Tick
                Registry.SetValue(reg_key0, "stop", 0, RegistryValueKind.DWord);		// will be checked in MainForm-MainTimer_Tick
            }
            catch (Exception Ex) { Logger.Error(Ex, "WriteSettingsToRegistry "); };
        }
        public static void WritePositionToRegistry()
        {
            //            const string reg_key0 = "HKEY_CURRENT_USER\\SOFTWARE\\GRBL-Plotter";
            const string reg_key = "HKEY_CURRENT_USER\\SOFTWARE\\GRBL-Plotter\\Position";
            try
            {
                Registry.SetValue(reg_key, "Work_X", Grbl.posWork.X);
                Registry.SetValue(reg_key, "Work_Y", Grbl.posWork.Y);
                Registry.SetValue(reg_key, "Work_Z", Grbl.posWork.Z);
                Registry.SetValue(reg_key, "Work_A", Grbl.posWork.A);
                Registry.SetValue(reg_key, "Work_B", Grbl.posWork.B);
                Registry.SetValue(reg_key, "Work_C", Grbl.posWork.C);

                Registry.SetValue(reg_key, "Machine_X", Grbl.posMachine.X);
                Registry.SetValue(reg_key, "Machine_Y", Grbl.posMachine.Y);
                Registry.SetValue(reg_key, "Machine_Z", Grbl.posMachine.Z);
                Registry.SetValue(reg_key, "Machine_A", Grbl.posMachine.A);
                Registry.SetValue(reg_key, "Machine_B", Grbl.posMachine.B);
                Registry.SetValue(reg_key, "Machine_C", Grbl.posMachine.C);
                //                Registry.SetValue(reg_key0, "Update", 0, RegistryValueKind.DWord);
            }
            catch (Exception Ex) { Logger.Error(Ex, "WritePositionToRegistry "); };
        }
    }


    public class ProcessEventArgs : EventArgs
    {
        private readonly string command;
        private readonly string value;
        public ProcessEventArgs(string cmd, string val)
        {
            command = cmd;
            value = val;
        }
        public string Command
        { get { return command; } }
        public string Value
        { get { return value; } }
    }

    public class CmdEventArgs : EventArgs
    {
        private readonly string command;
        public CmdEventArgs(string cmd)
        {
            command = cmd;
        }
        public string Command
        { get { return command; } }
    }

    public class XYEventArgs : EventArgs
    {
        private readonly double angle, scale;
        private XyPoint point;
        private readonly string command;
        internal XYEventArgs(double a, double s, XyPoint p, string cmd)
        {
            angle = a;
            scale = s;
            point = p;
            command = cmd;
        }
        public XYEventArgs(double angl, double px, double py, string cmd)
        {
            angle = angl;
            point.X = px;
            point.Y = py;
            command = cmd;
        }
        public double Angle
        { get { return angle; } }
        public double Scale
        { get { return scale; } }
        internal XyPoint Point
        { get { return point; } }
        public double PosX
        { get { return point.X; } }
        public double PosY
        { get { return point.Y; } }
        public string Command
        { get { return command; } }
    }

    public class XyzEventArgs : EventArgs
    {
        private readonly double? posX, posY, posZ;
        private readonly string command;
        public XyzEventArgs(double? px, double? py, string cmd)
        {
            posX = px;
            posY = py;
            posZ = null;
            command = cmd;
        }
        public XyzEventArgs(double? px, double? py, double? pz, string cmd)
        {
            posX = px;
            posY = py;
            posZ = pz;
            command = cmd;
        }
        public double? PosX
        { get { return posX; } }
        public double? PosY
        { get { return posY; } }
        public double? PosZ
        { get { return posZ; } }
        public string Command
        { get { return command; } }
    }

    public static class UnDo
    {
        private const int MaxHistory = 30;
        private static readonly List<Tuple<string, string>> undoStack = new List<Tuple<string, string>>();
        private static readonly List<Tuple<string, string>> redoStack = new List<Tuple<string, string>>();
        private static MainForm form;

        public static bool CanUndo => undoStack.Count > 0;
        public static bool CanRedo => redoStack.Count > 0;

        public static void Clear()
        {
            undoStack.Clear();
            redoStack.Clear();
            form?.SetUndoText("");
        }

        public static void SetCode(string code, string comment, MainForm mform)
        {
            if (string.IsNullOrEmpty(code)) return;

            string text = code.ToString();
            string label = comment ?? "";
            if (undoStack.Count == 0 || !string.Equals(undoStack[undoStack.Count - 1].Item1, text, StringComparison.Ordinal))
            {
                undoStack.Add(Tuple.Create(text, label));
                while (undoStack.Count > MaxHistory)
                    undoStack.RemoveAt(0);
            }
            redoStack.Clear();

            if (mform != null) form = mform;
            UpdateMenuText();
        }

        public static bool TryUndo(string currentCode, out string restoredCode, out string actionLabel)
        {
            restoredCode = null;
            actionLabel = "";
            if (undoStack.Count == 0) return false;

            Tuple<string, string> top = undoStack[undoStack.Count - 1];
            undoStack.RemoveAt(undoStack.Count - 1);
            if (!string.IsNullOrEmpty(currentCode))
            {
                redoStack.Add(Tuple.Create(currentCode, top.Item2));
                while (redoStack.Count > MaxHistory)
                    redoStack.RemoveAt(0);
            }
            restoredCode = top.Item1;
            actionLabel = top.Item2;
            UpdateMenuText();
            return true;
        }

        public static bool TryRedo(string currentCode, out string restoredCode, out string actionLabel)
        {
            restoredCode = null;
            actionLabel = "";
            if (redoStack.Count == 0) return false;

            Tuple<string, string> top = redoStack[redoStack.Count - 1];
            redoStack.RemoveAt(redoStack.Count - 1);
            if (!string.IsNullOrEmpty(currentCode))
            {
                undoStack.Add(Tuple.Create(currentCode, top.Item2));
                while (undoStack.Count > MaxHistory)
                    undoStack.RemoveAt(0);
            }
            restoredCode = top.Item1;
            actionLabel = top.Item2;
            UpdateMenuText();
            return true;
        }

        /// <summary>Geriye uyumluluk (or. MainFormStreaming gecici fiducial silme/geri yukleme).</summary>
        public static string GetCode()
        {
            if (undoStack.Count == 0)
            {
                UpdateMenuText();
                return "";
            }
            Tuple<string, string> top = undoStack[undoStack.Count - 1];
            undoStack.RemoveAt(undoStack.Count - 1);
            UpdateMenuText();
            return top.Item1;
        }

        private static void UpdateMenuText()
        {
            if (form == null) return;
            if (undoStack.Count > 0)
                form.SetUndoText("Undo '" + undoStack[undoStack.Count - 1].Item2 + "'");
            else
                form.SetUndoText("");
        }
    }

    public static class Localization
    {   // https://www.mycsharp.de/wbb2/thread.php?threadid=61039

        //   private static ResourceManager resMgr;
        private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();

        public static void UpdateLanguage(string langId)
        {
            try
            {       //Set Language  
                Thread.CurrentThread.CurrentUICulture = new CultureInfo(langId);
                Logger.Info("UpdateLanguage {0} {1}", langId, Thread.CurrentThread.CurrentUICulture);
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "UpdateLanguage Set culture info ");
            }
        }

        public static string GetString(String pattern)
        {
            string tmp = " #not found# ";
            try { tmp = ResStrings.ResourceManager.GetString(pattern).Replace("\\r", Environment.NewLine); }
            catch (Exception ex)
            {
                Logger.Error(ex, "GetString String not found '{0}'", pattern);
            }
            return tmp.Replace("\\n", "");
        }

    }
}
