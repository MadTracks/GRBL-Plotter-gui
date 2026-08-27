( Use case: Device Plotter )
( Drill import by GRBL-Plotter <VERSION> )
( Source: <REPO>\GRBL-Plotter.Tests\fixtures\test_holes.drl )
( Pen U/D trans: noZ PWM|19|222 noSpndTog noLsrMd)
(<Header >)
( G-Code lines      : 31 )
( Pen Down/Up PD/PU : 5 times )
( Path length PD    : 0.0 mm )
( Path length PU    : 97.2 mm )
( Duration ca.      : 00:00:06 h:m:s )
( Conv. time        : <ELAPSED> )
( Tool-Nr.:1 Diameter:1.00 mm  (0.039 inch))
( Tool-Nr.:2 Diameter:1.60 mm  (0.063 inch))
( Graphic offset: -25.40 -25.40 new origin: 0.00 0.00)
( Original graphic dimension min:25.400;25.400  max:50.800;50.800)
( Dimension XY: 25.4 25.4 )
(</Header >)
G54 (Setup - GCode-Header)
G90
M04 S19 (PU)(S-up)
G04 P0.500
(<Group Id="1" none="" ToolNr="1" ToolName="ne: " PathLength="0.0" PathArea="645.2">)
(<Figure Id="1" PenColor="T1" PenWidth="0.0394 Inch = 1.00076 mm"> )
G00 X0.000 Y0.000  
M4 S222 (PD)(S-down)
G04 P0.500
M4 S19 (PU DOT)(S-up)
G04 P0.500
(</Figure>)
(<Figure Id="2" PenColor="T2" PenWidth="0.0630 Inch = 1.6002 mm"> )
G00 X12.700 Y12.700  
M4 S222 (PD)(S-down)
G04 P0.500
M4 S19 (PU DOT)(S-up)
G04 P0.500
(</Figure>)
(<Figure Id="3" PenColor="T1" PenWidth="0.0394 Inch = 1.00076 mm"> )
G00 X25.400 Y25.400  
M4 S222 (PD)(S-down)
G04 P0.500
M4 S19 (PU DOT)(S-up)
G04 P0.500
G00 X25.400 Y0.000  
M4 S222 (PD)(S-down)
G04 P0.500
M4 S19 (PU DOT)(S-up)
G04 P0.500
G00 X0.000 Y25.400  
M4 S222 (PD)(S-down)
G04 P0.500
M4 S19 (PU DOT)(S-up)
G04 P0.500
(</Figure>)
(</Group>)
M30
