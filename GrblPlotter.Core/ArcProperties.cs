/*  Yay ozellikleri - GcodeMath.GetArcProperties dondurur.
 *  MachineControl\GCodeParser.cs icindeydi, motor kullaniyor.
 */

namespace GrblPlotter
{
    struct ArcProperties
    {
    public double angleStart, angleEnd, angleDiff, radius;
    public XyPoint center;
    };
}
