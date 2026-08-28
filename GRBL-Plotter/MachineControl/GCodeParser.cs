/*  GRBL-Plotter. Another GCode sender for GRBL.
    This file is part of the GRBL-Plotter application.
   
    Copyright (C) 2015-2025 Sven Hasemann contact: svenhb@web.de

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
 * 2020-01-10 line 113 set x,y,z=null
 * 2020-12-30 add N-number
 * 2021-01-06 find parsing problem
 * 2021-01-24 extend actualPos to xyzPoint
 * 2021-03-26 add wasSetF/S/XY/Z
 * 2021-07-26 code clean up / code quality
 * 2021-07-29 line 306 add G28 to ismachineCoordG53 = true;
 * 2021-08-02 calc distance to line
 * 2021-09-04 new struct to store simulation data: SimuCoordByLine
 * 2022-04-18 line 630 simplify GetAlpha by use of atan2
 * 2024-09-24 l:476 f:SimuCoordByLine add pWord and isDwell, issue #416, #417
 * 2025-04-02 l:349 f:ParseGCodeToken store last value of choosen axis
 * 2025-06-18 l:386 f:ParseGCodeToken if i is set, set j=0
*/


using NLog;
using System;

namespace GrblPlotter
{
    /// <summary>
    /// Hold absolute work coordinate for given linenumber of GCode program
    /// </summary>
    internal class CoordByLine
    {
        public int lineNumber;          // line number in fCTBCode
        public int figureNumber;
        public int actualG;
        internal XyzPoint actualPos;       // accumulates position
        internal XyzPoint lastPos;       // accumulates position
        public double alpha;            // angle between old and this position
        public double distance;         // distance to specific point
        public bool isArc;

        internal CoordByLine(int line, int figure, XyzPoint pOld, XyzPoint pNew, int g, double a, bool isarc)
        { lineNumber = line; figureNumber = figure; lastPos = pOld; actualPos = pNew; actualG = g; alpha = a; distance = -1; isArc = isarc; }

        internal CoordByLine(int line, int figure, XyzPoint pOld, XyzPoint pNew, int g, double a, double dist)
        { lineNumber = line; figureNumber = figure; lastPos = pOld; actualPos = pNew; actualG = g; alpha = a; distance = dist; isArc = false; }

        internal void CalcDistance(XyPoint tmp, bool checkDistanceToLine = true)
        {
            // bool checkDistanceToLine = true;
            XyPoint delta = new XyPoint(tmp - (XyPoint)actualPos);
            double distancePoint = Math.Sqrt(delta.X * delta.X + delta.Y * delta.Y);
            double distanceLine = -1;
            if (checkDistanceToLine && (actualG == 1))
                distanceLine = CalcDistanceToLine(tmp);
            if (distanceLine >= 0)
                distance = Math.Min(distancePoint, distanceLine);
            else
                distance = distancePoint;
        }

        //https://stackoverflow.com/questions/34171073/how-do-i-detect-click-on-a-line-in-windows-forms
        //https://forums.codeguru.com/showthread.php?412856-How-do-I-recognize-a-mouse-click-on-a-line

        internal double CalcDistanceToLine(XyPoint tmp)	//
        {
            if ((Math.Abs(lastPos.X - actualPos.X) < 1) && (Math.Abs(lastPos.Y - actualPos.Y) < 1))
                return -1;  // if too short
            if ((tmp.X <= Math.Max(lastPos.X, actualPos.X)) && (tmp.X >= Math.Min(lastPos.X, actualPos.X)) ||
                (tmp.Y <= Math.Max(lastPos.Y, actualPos.Y)) && (tmp.Y >= Math.Min(lastPos.Y, actualPos.Y)))
            {
                XyPoint da = new XyPoint(tmp - (XyPoint)lastPos);
                double a = Math.Sqrt(da.X * da.X + da.Y * da.Y);		// side length a
                XyPoint db = new XyPoint(tmp - (XyPoint)actualPos);
                double b = Math.Sqrt(db.X * db.X + db.Y * db.Y);		// side length b
                XyPoint dc = new XyPoint((XyPoint)actualPos - (XyPoint)lastPos);
                double c = Math.Sqrt(dc.X * dc.X + dc.Y * dc.Y);		// side length c
                double s = (a + b + c) / 2;
                double h = 2 / c * Math.Sqrt(s * (s - a) * (s - b) * (s - c));	// height over c
                return h;
            }
            else
                return -1;
        }

        internal double CalcDistanceToLine1(XyPoint tmp)
        {
            double DelX = actualPos.X - lastPos.X;
            double DelY = actualPos.Y - lastPos.Y;
            double D = Math.Sqrt(DelX * DelX + DelY * DelY);
            if (D < 0.1) return -1;

            double Ratio = (double)((tmp.X - lastPos.X) * DelX + (tmp.Y - lastPos.Y) * DelY) / (DelX * DelX + DelY * DelY);
            if (Ratio * (1 - Ratio) < 0)
                return -1;
            return (double)Math.Abs(DelX * (tmp.Y - lastPos.Y) - DelY * (tmp.X - lastPos.X)) / D;
        }

    }

    internal struct CenterByLine
    {
        public int lineNumber;          // line number in fCTBCode
        public int figureNumber;
        public XyzPoint center;
        public XyzPoint actualPos;
        public double alpha;

        public CenterByLine(int linenr, int fig, XyzPoint cent, XyzPoint coord, double a)
        { lineNumber = linenr; figureNumber = fig; center = cent; actualPos = coord; alpha = a; }
        public double CalcDistance(XyPoint tmp)
        {
            double a = center.X - tmp.X;
            double b = center.Y - tmp.Y;
            return Math.Sqrt(a * a + b * b);
        }

    }
    internal struct DistanceByLine
    {
        public int lineNumber;          // line number in fCTBCode
        public int figureNumber;
        public double distance;
        public XyzPoint actualPos;
        public double alpha;
        public bool isArc;

        public DistanceByLine(int x)
        { lineNumber = x; figureNumber = x; actualPos = new XyzPoint(); alpha = 0; distance = 0; isArc = false; }
        public DistanceByLine(CoordByLine tmp, double dist)
        { lineNumber = tmp.lineNumber; figureNumber = tmp.figureNumber; actualPos = tmp.actualPos; alpha = tmp.alpha; distance = dist; isArc = tmp.isArc; }
        public DistanceByLine(CenterByLine tmp, double dist)
        { lineNumber = tmp.lineNumber; figureNumber = tmp.figureNumber; actualPos = tmp.center; alpha = tmp.alpha; distance = dist; isArc = true; }
        public DistanceByLine(int lnr, int fnr, XyzPoint apos, double a, double dist, bool ia)
        { lineNumber = lnr; figureNumber = fnr; actualPos = apos; alpha = a; distance = dist; isArc = ia; }
    }


    internal struct SimuCoordByLine
    {
        public int lineNumber;          // line number in fCTBCode
        public XyzPoint actualPos;
        public XyzPoint actualOffset;
        public double? i, j, z;
        public double alpha;            // angle between old and this position
        public byte motionMode;
        public int feedRate;            // actual feed rate
        public int pWord;				// from ModalGroup
        public bool isDwell;
        public string codeLine;         // copy of original gcode line

        public SimuCoordByLine(GcodeByLine tmp, System.Drawing.PointF offset, int pword)
        {
            lineNumber = tmp.lineNumber; actualPos = (XyzPoint)tmp.actualPos;
            actualOffset = new XyzPoint
            {
                X = offset.X,
                Y = offset.Y
            };
            i = tmp.i; j = tmp.j; z = tmp.z; alpha = tmp.alpha;
            motionMode = tmp.motionMode; feedRate = tmp.feedRate; isDwell = tmp.isDwell;
            codeLine = tmp.codeLine;
            pWord = pword;
        }
        public SimuCoordByLine(SimuCoordByLine tmp)
        {
            lineNumber = tmp.lineNumber; actualPos = (XyzPoint)tmp.actualPos;
            actualOffset = tmp.actualOffset;
            i = tmp.i; j = tmp.j; z = tmp.z; alpha = tmp.alpha;
            motionMode = tmp.motionMode; feedRate = tmp.feedRate; isDwell = tmp.isDwell;
            codeLine = tmp.codeLine;
            pWord = tmp.pWord;
        }
    }



    struct ArcProperties
    {
        public double angleStart, angleEnd, angleDiff, radius;
        public XyPoint center;
    };

}
