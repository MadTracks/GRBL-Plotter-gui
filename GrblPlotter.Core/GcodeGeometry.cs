/*  G-code geometrisi ve matematigi - motorun cekirdek tipleri.
 *
 *  NEDEN BURADA: ucu de yanlis klasordeydi. GcodeMath ve XyzabcuvwPoint
 *  MachineControl/GCodeParser.cs icinde, XyzPoint ise GUI/MainFormObjects.cs
 *  icindeki cop torbasindaydi - ama hicbirinin UI ile ilgisi yok ve motor
 *  onlara 42 yerde basvuruyor.
 *
 *  XyzPoint'in ToString'i 4. eksen adini ayarlardan okuyordu; o iki okuma
 *  ImportSettings.Current'a cevrildi (bkz. ctrl4thUse / ctrl4thName).
 *
 *  Not: MachineControl'deki PathData, Vertex, Vector2 ve Translate tasinmadi -
 *  motorun onlara bagi oldugu sanilmisti ama hepsi yanlis eslesmeydi
 *  (yerel degisken adi, DXFLib ozelligi, System.Numerics tipi, string icerigi).
 */

using System;
using System.Drawing;      // PointF
using System.Globalization;

namespace GrblPlotter
{
    internal struct XyzPoint
    {
        public double X, Y, Z, A, B, C;
        public XyzPoint(XyzPoint xy)
        { X = xy.X; Y = xy.Y; Z = xy.Z; A = xy.A; B = xy.B; C = xy.C; }
        public XyzPoint(XyPoint xy, double z)
        { X = xy.X; Y = xy.Y; Z = z; A = 0; B = 0; C = 0; }
        public XyzPoint(XyPoint xy, double z, double a)
        { X = xy.X; Y = xy.Y; Z = z; A = a; B = 0; C = 0; }
        public XyzPoint(double x, double y, double z)
        { X = x; Y = y; Z = z; A = 0; B = 0; C = 0; }
        public XyzPoint(double x, double y, double z, double a)
        { X = x; Y = y; Z = z; A = a; B = 0; C = 0; }
        public XyzPoint(double x, double y, double z, double a, double b, double c)
        { X = x; Y = y; Z = z; A = a; B = b; C = c; }
        // Overload + operator 
        public static XyzPoint operator +(XyzPoint b, XyzPoint c)
        {
            XyzPoint a = new XyzPoint
            {
                X = b.X + c.X,
                Y = b.Y + c.Y,
                Z = b.Z + c.Z,
                A = b.A + c.A,
                B = b.B + c.B,
                C = b.C + c.C
            };
            return a;
        }
        public static XyzPoint operator -(XyzPoint b, XyzPoint c)
        {
            XyzPoint a = new XyzPoint
            {
                X = b.X - c.X,
                Y = b.Y - c.Y,
                Z = b.Z - c.Z,
                A = b.A - c.A,
                B = b.B - c.B,
                C = b.C - c.C
            };
            return a;
        }
        public static bool AlmostEqual(XyzPoint a, XyzPoint b)
        {
            //     return (Math.Abs(a.X - b.X) <= grbl.resolution) && (Math.Abs(a.Y - b.Y) <= grbl.resolution) && (Math.Abs(a.Z - b.Z) <= grbl.resolution);
            return (Gcode.IsEqual(a.X, b.X) && Gcode.IsEqual(a.Y, b.Y) && Gcode.IsEqual(a.Z, b.Z));
        }
        public PointF ToPointF()
        { return new PointF((float)X, (float)Y); }


        public string Print(bool singleLines, bool full)
        {
            bool ctrl4thUse = ImportSettings.Current.ctrl4thUse;
            string ctrl4thName = ImportSettings.Current.ctrl4thName;

            if (!full)
            {
                if (ctrl4thUse || ImportHost.MachineHasAxisA())
                    if (singleLines)
                        return string.Format("X={0,9:0.000}\rY={1,9:0.000}\rZ={2,9:0.000}\r{3}={4,9:0.000}", X, Y, Z, ctrl4thName, A);
                    else
                        return string.Format("X={0,9:0.000}  Y={1,9:0.000}  Z={2,9:0.000}\r{3}={4,9:0.000}", X, Y, Z, ctrl4thName, A);

                else
                    if (singleLines)
                    return string.Format("X={0,9:0.000}\rY={1,9:0.000}\rZ={2,9:0.000}", X, Y, Z);
                else
                    return string.Format("X={0,9:0.000} Y={1,9:0.000} Z={2,9:0.000}", X, Y, Z);
            }
            else
            {
                if (singleLines)
                    return string.Format("X={0,9:0.000}\rY={1,9:0.000}\rZ={2,9:0.000}\rA={3,9:0.000}\rB={4,9:0.000}\rC={5,9:0.000}", X, Y, Z, A, B, C);
                else
                    return string.Format("X={0,9:0.000} Y={1,9:0.000} Z={2,9:0.000}\rA={3,9:0.000} B={4,9:0.000} C={5,9:0.000}", X, Y, Z, A, B, C);
            }
        }

    };

    internal struct XyzabcuvwPoint
    {
        public double X, Y, Z, A, B, C, U, V, W;
        public XyzabcuvwPoint(XyzPoint tmp)
        { X = tmp.X; Y = tmp.Y; Z = tmp.Z; A = tmp.A; B = 0; C = 0; U = 0; V = 0; W = 0; }

        public static XyzabcuvwPoint operator -(XyzabcuvwPoint a, XyzabcuvwPoint b)
        { return new XyzabcuvwPoint() { X = a.X - b.X, Y = a.Y - b.Y, Z = a.Z - b.Z, A = a.A - b.A, B = a.B - b.B, C = a.C - b.C }; }

        public static explicit operator XyPoint(XyzabcuvwPoint tmp)
        { return new XyPoint(tmp.X, tmp.Y); }
        public static explicit operator XyzPoint(XyzabcuvwPoint tmp)
        { return new XyzPoint(tmp.X, tmp.Y, tmp.Z, tmp.A, tmp.B, tmp.C); }
        public static explicit operator XyArcPoint(XyzabcuvwPoint tmp)
        { return new XyArcPoint(tmp.X, tmp.Y, 0, 0, 0); }
    }

    /// <summary>
    /// Hold parsed GCode line and absolute work coordinate for given linenumber of GCode program
    /// </summary>
    class GcodeByLine
    {
        public static double lastAxisVal = 0;
        public static char lastAxisChoice = ' ';

        public int lineNumber;          // line number in fCTBCode
        public int nNumber;             // n number in GCode if given
        public int figureNumber;
        public string codeLine;         // copy of original gcode line
        public double? x, y, z, a, b, c, u, v, w, i, j; // current parameters
        public XyzabcuvwPoint actualPos;      // accumulates position

        // ModalGroups <Parser State="G1 G54 G17 G21 G90 G94 M3 M9 T0 F1000 S10000" />
        public byte motionMode;         // G0,1,2,3
        public byte coordSystem;        // Coordinate System Modes: G54, G55, G56, G57, G58, G59
        public byte planeSelect;        // G17,18,19
        public bool isunitModeG21;      // G20,21
        public bool isdistanceModeG90;  // G90,91
        public bool isfeedrateModeG94;  // FeedXY Rate Modes: G93, G94
        public bool isDwell;
        public byte spindleState;       // M3,4,5
        public byte coolantState;       // M7,8,9
        public byte toolNumber;         // T0
        public int feedRate;            // actual feed rate
        public int spindleSpeed;        // actual spindle speed

        public bool ismachineCoordG53;  // don't apply transform to machine coordinates
        public bool isSubroutine;
        public bool isSetCoordinateSystem;  // don't process x,y,z if set coordinate system
        public bool isNoMove;               // don't process x,y,z if G10, G17, G43...

        public bool wasSetF;
        public bool wasSetS;
        public bool wasSetXY;
        public bool wasSetZ;

        public double alpha;            // angle between old and this position
        public double distance;         // distance to specific point
        public string otherCode;
        //    public string info;

        // Trace, Debug, Info, Warn, Error, Fatal
        private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();

        public GcodeByLine()
        { ResetAll(); }
        public GcodeByLine(GcodeByLine tmp)
        {
            ResetAll();
            lineNumber = tmp.lineNumber; nNumber = tmp.nNumber; figureNumber = tmp.figureNumber; codeLine = tmp.codeLine;
            x = tmp.x; y = tmp.y; z = tmp.z; i = tmp.i; j = tmp.j; a = tmp.a; b = tmp.b; c = tmp.c; u = tmp.u; v = tmp.v; w = tmp.w;
            actualPos = tmp.actualPos;
            motionMode = tmp.motionMode; coordSystem = tmp.coordSystem; planeSelect = tmp.planeSelect;
            isunitModeG21 = tmp.isunitModeG21; isdistanceModeG90 = tmp.isdistanceModeG90; isfeedrateModeG94 = tmp.isfeedrateModeG94; isDwell = tmp.isDwell;
            spindleState = tmp.spindleState; coolantState = tmp.coolantState; toolNumber = tmp.toolNumber;
            feedRate = tmp.feedRate; spindleSpeed = tmp.spindleSpeed;

            ismachineCoordG53 = tmp.ismachineCoordG53; isSubroutine = tmp.isSubroutine;
            isSetCoordinateSystem = tmp.isSetCoordinateSystem; isNoMove = tmp.isNoMove;

            wasSetF = tmp.wasSetF; wasSetS = tmp.wasSetS; wasSetXY = tmp.wasSetXY; wasSetZ = tmp.wasSetZ;

            distance = tmp.distance; alpha = tmp.alpha;
            otherCode = tmp.otherCode;
        }

        public string ListData()
        { return string.Format("{0} mode {1} figure {2}  {3}", lineNumber, motionMode, figureNumber, codeLine); }

        /// <summary>
        /// Reset coordinates and set G90, M5, M9
        /// </summary>
        public void ResetAll()
        {
            lineNumber = 0; nNumber = -1; figureNumber = 0; codeLine = "";
            x = y = z = a = b = c = u = v = w = i = j = null;
            actualPos.X = 0; actualPos.Y = 0; actualPos.Z = 0; actualPos.A = 0; actualPos.B = 0; actualPos.C = 0;
            actualPos.U = 0; actualPos.V = 0; actualPos.W = 0;
            motionMode = 0; coordSystem = 54; planeSelect = 17; isunitModeG21 = true; isDwell = false;
            isdistanceModeG90 = true; isfeedrateModeG94 = true; spindleState = 5; coolantState = 9;
            toolNumber = 0; feedRate = 0; spindleSpeed = 0;
            ismachineCoordG53 = false; isSubroutine = false;
            isSetCoordinateSystem = false; isNoMove = false;

            wasSetF = wasSetS = wasSetXY = wasSetZ = false;
            distance = -1; otherCode = ""; alpha = 0;//info = "";

            ResetCoordinates();
        }
        public void ResetAll(XyzPoint tmp)
        {
            ResetAll();
            actualPos = new XyzabcuvwPoint(tmp);
        }
        /// <summary>
        /// Reset coordinates
        /// </summary>
        public void ResetCoordinates()
        {
            x = null; y = null; z = null; a = null; b = null; c = null; u = null; v = null; w = null; i = null; j = null;
        }
        public void PresetParsing(int lineNr, string line)
        {
            ResetCoordinates();
            ismachineCoordG53 = false; isSubroutine = false;
            otherCode = "";
            lineNumber = lineNr;
            nNumber = -1;
            codeLine = line;
        }

        /// <summary>
        /// parse gcode line
        /// </summary>
        public void ParseLine(int lineNr, string line, ref ModalGroup modalState)
        {
            PresetParsing(lineNr, line);
            char cmd = '\0';
            string num = "";
            bool comment = false;
            double value;
            line = line.ToUpper().Trim();   // 2020-07-26
            isSetCoordinateSystem = false;
            isNoMove = false;
            isDwell = false;
            wasSetF = wasSetS = wasSetXY = wasSetZ = false;
            #region parse
            if ((!(line.StartsWith("$") || line.StartsWith("("))) && (line.Length > 1))//do not parse grbl comments
            {
                try
                {
                    foreach (char cil in line)
                    {
                        if (cil == ';')                                   // comment?
                            break;
                        if (cil == '(')                                   // comment starts
                        { comment = true; }
                        if (!comment)
                        {
                            if (Char.IsLetter(cil))                       // if char is letter
                            {
                                if (cmd != '\0')                        // and command is set
                                {
                                    if (double.TryParse(num, System.Globalization.NumberStyles.Float, System.Globalization.NumberFormatInfo.InvariantInfo, out value))
                                        ParseGCodeToken(cmd, value, ref modalState);
                                }
                                cmd = cil;                                // char is a command
                                num = "";
                            }
                            else if (Char.IsNumber(cil) || cil == '.' || cil == '-')  // char is not letter but number
                            {
                                num += cil;
                            }
                        }

                        if (cil == ')')                                   // comment ends
                        { comment = false; }
                    }
                    if (cmd != '\0')                                    // finally after for-each process final command and number
                    {   //Logger.Trace("parseLine {0}  {1}",cmd, num);
                        if (double.TryParse(num, System.Globalization.NumberStyles.Float, System.Globalization.NumberFormatInfo.InvariantInfo, out value))
                            ParseGCodeToken(cmd, value, ref modalState);
                    }
                }
                catch (Exception er) { Logger.Error(er, "parseLine"); }
            }
            #endregion
            if (isSetCoordinateSystem)
                ResetCoordinates();
        }

        /// <summary>
        /// FillToolListElements current gcode line structure
        /// </summary>
        private void ParseGCodeToken(char cmd, double value, ref ModalGroup modalState)
        {
            //            Logger.Trace("parseGCodeToken {0}  {1}",cmd, value);
            if (lastAxisChoice == Char.ToUpper(cmd))
                lastAxisVal = value;
            switch (Char.ToUpper(cmd))
            {
                case 'X':
                    x = value;
                    wasSetXY = true;
                    break;
                case 'Y':
                    y = value;
                    wasSetXY = true;
                    break;
                case 'Z':
                    z = value;
                    wasSetZ = true;
                    break;
                case 'A':
                    a = value;
                    break;
                case 'B':
                    b = value;
                    break;
                case 'C':
                    c = value;
                    break;
                case 'U':
                    u = value;
                    break;
                case 'V':
                    v = value;
                    break;
                case 'W':
                    w = value;
                    break;
                case 'I':
                    i = value;
                    if (j == null) j = 0;
                    break;
                case 'J':
                    j = value;
                    if (i == null) i = 0;
                    break;
                case 'N':
                    nNumber = (int)value;
                    break;
                case 'F':
                    modalState.feedRate = feedRate = (int)value;
                    wasSetF = true;
                    break;
                case 'S':
                    modalState.spindleSpeed = spindleSpeed = (int)value;
                    wasSetS = true;
                    break;
                case 'G':
                    if (value <= 3)                                 // Motion Mode 0-3 c
                    {
                        modalState.motionMode = motionMode = (byte)value;
                        if (value >= 2)
                            modalState.containsG2G3 = true;
                    }
                    else
                    {
                        otherCode += "G" + ((int)value).ToString() + " ";
                    }
                    if (value == 4)
                    { isDwell = true; }

                    if (value == 10)
                    { isSetCoordinateSystem = true; isNoMove = true; }

                    else if ((value == 17) || (value == 18) || (value == 19))   // planeSelect
                    { modalState.planeSelect = planeSelect = (byte)value; }

                    else if ((value == 20) || (value == 21))                    // Units Mode
                    {
                        modalState.unitsMode = (byte)value; isNoMove = true;
                        isunitModeG21 = (value == 20);
                    }

                    else if ((value >= 43) && (value < 53))
                    { isNoMove = true; }

                    else if ((value == 53) || (value == 28))          		// move in machine coord.
                    { ismachineCoordG53 = true; }

                    else if ((value >= 54) && (value <= 59))             // Coordinate System Select
                    { modalState.coordinateSystem = coordSystem = (byte)value; isNoMove = true; }

                    else if (value == 90)                                // Distance Mode
                    { modalState.distanceMode = (byte)value; modalState.isdistanceModeG90 = true; }
                    else if (value == 91)
                    {
                        modalState.distanceMode = (byte)value; modalState.isdistanceModeG90 = false;
                        modalState.containsG91 = true;
                    }
                    else if ((value == 93) || (value == 94))             // FeedXY Rate Mode
                    {
                        modalState.feedRateMode = (byte)value;
                        isfeedrateModeG94 = (value == 94);
                    }
                    break;
                case 'M':
                    if ((value < 3) || (value == 30))                   // Program Mode 0, 1 ,2 ,30
                    { modalState.programMode = (byte)value; }
                    else if (value >= 3 && value <= 5)                   // Spindle State
                    { modalState.spindleState = spindleState = (byte)value; }
                    else if (value >= 7 && value <= 9)                   // Coolant State
                    { modalState.coolantState = coolantState = (byte)value; }
                    modalState.mWord = (byte)value;
                    if ((value < 3) || (value > 9))
                        otherCode += "M" + ((int)value).ToString() + " ";
                    break;
                case 'T':
                    modalState.tool = toolNumber = (byte)value;
                    otherCode += "T" + ((int)value).ToString() + " ";
                    break;
                case 'P':
                    modalState.pWord = (int)value;
                    otherCode += "P" + value.ToString() + " ";
                    break;
                case 'O':
                    modalState.oWord = (int)value;
                    break;
                case 'L':
                    modalState.lWord = (int)value;
                    break;
            }
            isdistanceModeG90 = modalState.isdistanceModeG90;
        }
    };

    internal static class GcodeMath
    {
        internal static double precision = 0.00001;
        // Trace, Debug, Info, Warn, Error, Fatal
        private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();

        internal static bool IsEqual(double a, double b)
        { return (Math.Abs(a - b) < precision); }

        internal static bool IsEqual(System.Windows.Point a, System.Windows.Point b)
        { return ((Math.Abs(a.X - b.X) < precision) && (Math.Abs(a.Y - b.Y) < precision)); }
        internal static bool IsEqual(XyPoint a, XyPoint b)
        { return ((Math.Abs(a.X - b.X) < precision) && (Math.Abs(a.Y - b.Y) < precision)); }

        internal static double DistancePointToPoint(System.Windows.Point a, System.Windows.Point b)
        { return Math.Sqrt(((a.X - b.X) * (a.X - b.X)) + ((a.Y - b.Y) * (a.Y - b.Y))); }
        internal static double DistancePointToPoint(XyPoint a, XyPoint b)
        { return Math.Sqrt(((a.X - b.X) * (a.X - b.X)) + ((a.Y - b.Y) * (a.Y - b.Y))); }

        internal static ArcProperties GetArcMoveProperties(System.Windows.Point pStart, System.Windows.Point pEnd, System.Windows.Point centerIJ, bool isG2)
        { return GetArcMoveProperties(new XyPoint(pStart), new XyPoint(pEnd), centerIJ.X, centerIJ.Y, isG2); }
        internal static ArcProperties GetArcMoveProperties(XyPoint pStart, XyPoint pEnd, XyPoint centerIJ, bool isG2)
        { return GetArcMoveProperties(pStart, pEnd, centerIJ.X, centerIJ.Y, isG2); }

        internal static ArcProperties GetArcMoveProperties(XyPoint pStart, XyPoint pEnd, double? I, double? J, bool isG2)
        {
            ArcProperties tmp = GetArcMoveAngle(pStart, pEnd, I, J);

            if (!isG2) { tmp.angleDiff = Math.Abs(tmp.angleEnd - tmp.angleStart + 2 * Math.PI); }
            if (tmp.angleDiff > (2 * Math.PI)) { tmp.angleDiff -= (2 * Math.PI); }
            if (tmp.angleDiff < (-2 * Math.PI)) { tmp.angleDiff += (2 * Math.PI); }

            if (Math.Abs(pStart.DistanceTo(pEnd)) < precision)
            {
                if (isG2) { tmp.angleDiff = -2 * Math.PI; }
                else { tmp.angleDiff = 2 * Math.PI; }
            }
            return tmp;
        }

        internal static ArcProperties GetArcMoveAngle(XyPoint pStart, XyPoint pEnd, double? I, double? J)
        {
            ArcProperties tmp;
            if (I == null) { I = 0; }
            if (J == null) { J = 0; }
            double i = (double)I;
            double j = (double)J;
            tmp.radius = Math.Sqrt(i * i + j * j);  // get radius of circle
            tmp.center.X = pStart.X + i;
            tmp.center.Y = pStart.Y + j;
            tmp.angleStart = tmp.angleEnd = tmp.angleDiff = 0;
            if (tmp.radius == 0)
                return tmp;

            double vsx = pStart.X - tmp.center.X;
            double vsy = pStart.Y - tmp.center.Y;
            double vex = pEnd.X - tmp.center.X;
            double vey = pEnd.Y - tmp.center.Y;
            tmp.angleStart = Math.Atan2(vsy, vsx);
            tmp.angleEnd = Math.Atan2(vey, vex);
            tmp.angleDiff = tmp.angleEnd - tmp.angleStart - 2 * Math.PI;
            return tmp;
        }

        internal static double GetAlpha(System.Windows.Point pOld, System.Windows.Point pNew)
        { return GetAlpha(pOld.X, pOld.Y, pNew.X, pNew.Y); }
        internal static double GetAlpha(XyPoint pOld, XyPoint pNew)
        { return GetAlpha(pOld.X, pOld.Y, pNew.X, pNew.Y); }
        internal static double GetAlpha(double P1x, double P1y, double P2x, double P2y)
        {
            double dx = P2x - P1x;
            double dy = P2y - P1y;
            return Math.Atan2(dy, dx);
        }

        internal static double cutAngle = 0, cutAngleLast = 0, angleOffset = 0;
        /*    internal static void ResetAngles()
            { angleOffset = cutAngle = cutAngleLast = 0.0; }
            internal static double /(System.Windows.Point a, System.Windows.Point b, double offset, int dir)
            {
             //   if (dir <= 2)
                    return MonitorAngle(GetAlpha(a, b) + offset, dir);  // CW add 
            //    else
           //         return MonitorAngle(GetAlpha(a, b) - offset, dir);
            }*/
        /*    internal static double MonitorAngle(double angle, int direction)		// take care of G2 cw G3 ccw direction
            {
                double diff = angle - cutAngleLast + angleOffset;
                if (direction == 2)
                { if (diff > 0) { angleOffset -= 2 * Math.PI; } }    // clock wise, more negative
                else if (direction == 3)
                { if (diff < 0) { angleOffset += 2 * Math.PI; } }    // counter clock wise, more positive
                else
                {
                    if (diff > Math.PI)
                        angleOffset -= 2 * Math.PI;
                    if (diff < -Math.PI)
                        angleOffset += 2 * Math.PI;
                }
            //    angle += angleOffset;
                return angle;
            }*/
    }

    internal struct XyArcPoint
    {
        public double X, Y, CX, CY;
        public byte mode;
        public XyArcPoint(double x, double y, double cx, double cy, byte m)
        {
            X = x; Y = y; CX = cx; CY = cy; mode = m;
        }
        public XyArcPoint(XyPoint tmp)
        {
            X = tmp.X; Y = tmp.Y; CX = 0; CY = 0; mode = 0;
        }
        public XyArcPoint(Point tmp)
        {
            X = tmp.X; Y = tmp.Y; CX = 0; CY = 0; mode = 0;
        }
        public XyArcPoint(XyzPoint tmp)
        {
            X = tmp.X; Y = tmp.Y; CX = 0; CY = 0; mode = 0;
        }
        public XyArcPoint(XyzabcuvwPoint tmp)
        {
            X = tmp.X; Y = tmp.Y; CX = 0; CY = 0; mode = 0;
        }
        public static explicit operator XyArcPoint(Point tmp)
        {
            return new XyArcPoint(tmp);
        }
        public static explicit operator XyArcPoint(XyzPoint tmp)
        {
            return new XyArcPoint(tmp);
        }
        public static explicit operator XyArcPoint(XyPoint tmp)
        {
            return new XyArcPoint(tmp);
        }
    }


    internal class ModalGroup
    {
        public byte motionMode;           // G0, G1, G2, G3, //G38.2, G38.3, G38.4, G38.5, G80
        public byte coordinateSystem;     // G54, G55, G56, G57, G58, G59
        public byte planeSelect;          // G17, G18, G19
        public byte distanceMode;         // G90, G91
        public byte feedRateMode;         // G93, G94
        public byte unitsMode;            // G20, G21
        public byte programMode;          // M0, M1, M2, M30
        public byte spindleState;         // M3, M4, M5
        public byte coolantState;         // M7, M8, M9
        public byte tool;                 // T
        public int spindleSpeed;          // S
        public int feedRate;              // F
        public int mWord;
        public int pWord;
        public int oWord;
        public int lWord;
        public bool containsG2G3;
        public bool ismachineCoordG53;
        public bool isdistanceModeG90;
        public bool containsG91;

        public ModalGroup()     // reset state
        { Reset(); }

        public void Reset()
        {
            motionMode = 0;             // G0, G1, G2, G3, G38.2, G38.3, G38.4, G38.5, G80
            coordinateSystem = 54;      // G54, G55, G56, G57, G58, G59
            planeSelect = 17;           // G17, G18, G19
            distanceMode = 90;          // G90, G91
            feedRateMode = 94;          // G93, G94
            unitsMode = 21;             // G20, G21
            programMode = 0;            // M0, M1, M2, M30
            spindleState = 5;           // M3, M4, M5
            coolantState = 9;           // M7, M8, M9
            tool = 0;                   // T
            spindleSpeed = 0;           // S
            feedRate = 0;               // F
            mWord = 0;
            pWord = 0;
            oWord = 0;
            lWord = 1;
            containsG2G3 = false;
            ismachineCoordG53 = false;
            isdistanceModeG90 = true;
            containsG91 = false;
        }
        public void ResetSubroutine()
        {
            mWord = 0;
            pWord = 0;
            oWord = 0;
            lWord = 1;
        }
    }
}
