( Use case: Device Laser )
( SVG import by GRBL-Plotter <VERSION> )
( Source: <REPO>\GRBL-Plotter\data\examples\rect_circle.svg )
( !!! No Pen up/down translation !!! )
(<Header >)
( G-Code lines      : 16 )
( Pen Down/Up PD/PU : 2 times )
( Path length PD    : 334.5 mm )
( Path length PU    : 112.5 mm )
( Duration ca.      : 00:00:32 h:m:s )
( Conv. time        : <ELAPSED> )
( SVG dimension : 116.51 52.12 )
( Graphic offset: -0.23 -3.49 new origin: 0.00 0.00)
( Original graphic dimension min:0.234;3.492  max:108.993;51.883)
( Dimension XY: 108.8 48.4 )
(</Header >)
G54 (Setup - GCode-Header)
G90
M04 S0 (PU)(laser off)
(<Group Id="1" none="" ToolNr="1" ToolName="ne: " PathLength="334.5" PathArea="5263.0">)
M9 
(<Figure Id="1" Geometry="rect" PenColor="000000" PenWidth="0.469" Layer="layer1-Layer 1" PathId="rect4136" PathLength="187.5"> )
G00 X0.000 Y1.516  
M4 S9 (PD)(laser on)
G01 X46.875 Y1.516 F999 
G01 X46.875 Y48.391  
G01 X0.000 Y48.391  
G01 X0.000 Y1.516  
M4 S0 (PU)(laser off)
(</Figure>)
(<Figure Id="2" Geometry="circle" PenColor="000000" PenWidth="0.469" Layer="layer1-Layer 1" PathId="path4149" PathLength="147.0"> )
G00 X108.759 Y23.391  
M4 S9 (PD)(laser on)
G03 X108.759 Y23.391 I-23.391 J0.000  F999 
M4 S0 (PU)(laser off)
(</Figure>)
(</Group>)
M30
