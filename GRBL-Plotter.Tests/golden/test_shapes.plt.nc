( Use case: Device Laser )
( HPGL import by GRBL-Plotter <VERSION> )
( Source: <REPO>\GRBL-Plotter.Tests\fixtures\test_shapes.plt )
( !!! No Pen up/down translation !!! )
(<Header >)
( G-Code lines      : 18 )
( Pen Down/Up PD/PU : 2 times )
( Path length PD    : 172.2 mm )
( Path length PU    : 50.0 mm )
( Duration ca.      : 00:00:21 h:m:s )
( Conv. time        : <ELAPSED> )
( Graphic offset: 0.00 0.00 new origin: 0.00 0.00)
( Original graphic dimension min:0.000;0.000  max:75.000;25.000)
( Dimension XY: 75.0 25.0 )
(</Header >)
G54 (Setup - GCode-Header)
G90
M04 S0 (PU)(laser off)
(<Group Id="1" none="" ToolNr="1" ToolName="ne: " PathLength="172.2" PathArea="1875.0">)
M9 
(<Figure Id="1" Geometry="moveTo" PenColor="black" PathLength="100.0"> )
G00 X0.000 Y0.000  
M4 S9 (PD)(laser on)
G01 X25.000 Y0.000 F999 
G01 X25.000 Y25.000  
G01 X0.000 Y25.000  
G01 X0.000 Y0.000  
M4 S0 (PU)(laser off)
(</Figure>)
(<Figure Id="2" Geometry="moveTo" PenColor="red" PathLength="72.2"> )
G00 X50.000 Y0.000  
M4 S9 (PD)(laser on)
G01 X75.000 Y0.000 F999 
G01 X62.500 Y20.000  
G01 X50.000 Y0.000  
M4 S0 (PU)(laser off)
(</Figure>)
(</Group>)
M30
