/*  Motorun ihtiyac duydugu saf veri tipleri.
 *
 *  NEDEN BURADA: ikisi de GUI/MainFormObjects.cs icinde duruyordu - 13 tipin
 *  bir arada bekledigi bir cop torbasi (geometri, uygulama servisleri, event
 *  args hepsi ayni dosyada). Ikisinin de GUI'ye hicbir bagi yok ve motor
 *  bunlara 69 yerde basvuruyor, yani Core tarafina aitler.
 *
 *  Ayni dosyadaki XyzPoint TASINMADI: Properties.Settings okuyor (ctrl4thName)
 *  ve motor onu zaten kullanmiyor.
 */

using System;
using System.Drawing;

namespace GrblPlotter
{
    [Flags]
    public enum LogEnables { None = 0, Level1 = 1, Level2 = 2, Level3 = 4, Level4 = 8, Detailed = 16, Coordinates = 32, Properties = 64, Sort = 128, GroupAllGraphics = 256, ClipCode = 512, PathModification = 1024 }

    internal struct XyPoint
    {
        public double X, Y;
        public XyPoint(double x, double y)
        { X = x; Y = y; }
        public XyPoint(System.Windows.Point xy)
        { X = xy.X; Y = xy.Y; }
        public XyPoint(XyPoint tmp)
        { X = tmp.X; Y = tmp.Y; }
        public XyPoint(Point tmp)
        { X = tmp.X; Y = tmp.Y; }
        public XyPoint(System.Drawing.PointF tmp)
        { X = tmp.X; Y = tmp.Y; }
        public XyPoint(XyzPoint tmp)
        { X = tmp.X; Y = tmp.Y; }
        public static explicit operator XyPoint(Point tmp)
        { return new XyPoint(tmp); }
        public static explicit operator XyPoint(PointF tmp)
        { return new XyPoint(tmp); }
        public static explicit operator XyPoint(System.Windows.Point tmp)
        { return new XyPoint(tmp); }
        public static explicit operator XyPoint(XyzPoint tmp)
        { return new XyPoint(tmp); }
        public static explicit operator XyPoint(XyArcPoint tmp)
        { return new XyPoint(tmp.X, tmp.Y); }

        public System.Windows.Point ToPointDouble()
        { return new System.Windows.Point(X, Y); }
        public Point ToPoint()
        { return new Point((int)X, (int)Y); }

        //       public static explicit operator System.Windows.Point(xyPoint tmp) => new System.Windows.Point(tmp.X,tmp.Y);

        public double DistanceTo(XyPoint anotherPoint)
        {
            double distanceCodeX = X - anotherPoint.X;
            double distanceCodeY = Y - anotherPoint.Y;
            return Math.Sqrt(distanceCodeX * distanceCodeX + distanceCodeY * distanceCodeY);
        }
        public double AngleTo(XyPoint anotherPoint)
        {
            double distanceX = anotherPoint.X - X;
            double distanceY = anotherPoint.Y - Y;
            double radius = Math.Sqrt(distanceX * distanceX + distanceY * distanceY);
            if (radius == 0) { return 0; }
            double cosinus = distanceX / radius;
            if (cosinus > 1) { cosinus = 1; }
            if (cosinus < -1) { cosinus = -1; }
            double angle = 180 * (float)(Math.Acos(cosinus) / Math.PI);
            if (distanceY > 0) { angle = -angle; }
            return angle;
        }
        public XyPoint Round()
        {
            int decimals = 4;
            X = Math.Round(X, decimals);
            Y = Math.Round(Y, decimals);
            return this;
        }
        /*    public static xyPoint Round(xyPoint tmpIn, int decimals = 4)
            {   xyPoint tmpOut = new xyPoint();
                tmpOut.X = Math.Round(tmpIn.X,decimals);
                tmpOut.Y = Math.Round(tmpIn.Y, decimals);
                return tmpOut;
            }*/
        // Overload + operator 
        public static XyPoint operator +(XyPoint b, XyPoint c)
        {
            XyPoint a = new XyPoint
            {
                X = b.X + c.X,
                Y = b.Y + c.Y
            };
            return a;
        }
        // Overload - operator 
        public static XyPoint operator -(XyPoint b, XyPoint c)
        {
            XyPoint a = new XyPoint
            {
                X = b.X - c.X,
                Y = b.Y - c.Y
            };
            return a;
        }
        // Overload * operator 
        public static XyPoint operator *(XyPoint b, double c)
        {
            XyPoint a = new XyPoint
            {
                X = b.X * c,
                Y = b.Y * c
            };
            return a;
        }
        // Overload / operator 
        public static XyPoint operator /(XyPoint b, double c)
        {
            XyPoint a = new XyPoint
            {
                X = b.X / c,
                Y = b.Y / c
            };
            return a;
        }
    };
}
