( Simple Shape by GRBL-Plotter <VERSION> )
( !!! No Pen up/down translation !!! )
(<Header >)
( G-Code lines      : 27 )
( Pen Down/Up PD/PU : 2 times )
( Path length PD    : 0.0 mm )
( Path length PU    : 0.0 mm )
( Duration ca.      : 00:00:11 h:m:s )
( Conv. time        : <ELAPSED> )
(</Header >)
G54 (Setup - GCode-Header)
G90
M04 S0 (PU)(laser off)
(<Group Id="1" Type="Shape" PenColor="000000" ToolNr="1" ToolName="Black"  PenWidth="3">)
(<Figure Id="1" Geometry="Shape" PenColor="000000" PenWidth="3.00">)
(<Pass Nr="1" step="-1.000" final="-2.000">)
G00 X0.000 Y3.000  
M04 S1000 (PD)(laser on)
G01 X0.000 Y7.000 F500 (cw 1)
G02 X3.000 Y10.000 I3.000 J0.000   
G01 X17.000 Y10.000  (cw 2)
G02 X20.000 Y7.000 I0.000 J-3.000   
G01 X20.000 Y3.000  (cw 3)
G02 X17.000 Y0.000 I-3.000 J0.000   
G01 X3.000 Y0.000  (cw 4)
G02 X0.000 Y3.000 I0.000 J3.000   
M04 S0 (PU)(laser off)
(</Pass>)
(<Pass Nr="2" step="-2.000" final="-2.000">)
G00 X0.000 Y3.000  
M04 S1000 (PD)(laser on)
G01 X0.000 Y7.000 F500 (cw 1)
G02 X3.000 Y10.000 I3.000 J0.000   
G01 X17.000 Y10.000  (cw 2)
G02 X20.000 Y7.000 I0.000 J-3.000   
G01 X20.000 Y3.000  (cw 3)
G02 X17.000 Y0.000 I-3.000 J0.000   
G01 X3.000 Y0.000  (cw 4)
G02 X0.000 Y3.000 I0.000 J3.000   
M04 S0 (PU)(laser off)
(</Pass>)
(</Figure>)
(</Group>)
M30
