( Use case: Device Laser )
( CSV import by GRBL-Plotter <VERSION> )
( Source: <REPO>\GRBL-Plotter.Tests\fixtures\test_points.csv )
( !!! No Pen up/down translation !!! )
(<Header >)
( G-Code lines      : 16 )
( Pen Down/Up PD/PU : 1 times )
( Path length PD    : 87.8 mm )
( Path length PU    : 0.0 mm )
( Duration ca.      : 00:00:12 h:m:s )
( Conv. time        : <ELAPSED> )
( Automatic: delimeter:';'. index-X:1 . index-X:2 )
( Sample Line:6 5;0.000;0.000 )
( CSV Line:1 index;X;Y )
( Graphic offset: 0.00 0.00 new origin: 0.00 0.00)
( Original graphic dimension min:0.000;0.000  max:30.000;12.000)
( Dimension XY: 30.0 12.0 )
(</Header >)
G54 (Setup - GCode-Header)
G90
M04 S0 (PU)(laser off)
(<Group Id="1" none="" ToolNr="1" ToolName="ne: " PathLength="87.8" PathArea="360.0">)
M9 
(<Figure Id="1" Geometry="Line" Layer="0" PathLength="87.8"> )
G00 X0.000 Y0.000  
M4 S9 (PD)(laser on)
G01 X10.000 Y0.000 F999 
G01 X10.000 Y10.000  
G01 X0.000 Y10.000  
G01 X0.000 Y0.000  
G01 X20.000 Y5.000  
G01 X30.000 Y5.000  
G01 X25.000 Y12.000  
G01 X20.000 Y5.000  
M4 S0 (PU)(laser off)
(</Figure>)
(</Group>)
M30
