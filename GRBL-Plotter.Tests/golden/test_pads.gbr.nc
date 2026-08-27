( Use case: Device Laser )
( Gerber import by GRBL-Plotter <VERSION> )
( Source: <REPO>\GRBL-Plotter.Tests\fixtures\test_pads.gbr )
( !!! No Pen up/down translation !!! )
(<Header >)
( G-Code lines      : 40 )
( Pen Down/Up PD/PU : 5 times )
( Path length PD    : 136.1 mm )
( Path length PU    : 36.2 mm )
( Duration ca.      : 00:00:30 h:m:s )
( Conv. time        : <ELAPSED> )
( Graphic offset: -4.75 -4.75 new origin: 0.00 0.00)
( Original graphic dimension min:4.750;4.750  max:35.250;15.250)
( Dimension XY: 30.5 10.5 )
(</Header >)
G54 (Setup - GCode-Header)
G90
M04 S0 (PU)(laser off)
(<Group Id="1" none="" ToolNr="1" ToolName="ne: " PathLength="136.1" PathArea="320.3">)
M9 
(<Figure Id="1" PenColor="black" PenWidth="0.5" Layer="D10" Type="pen" PathLength="31.6"> )
G00 X0.250 Y0.000  
M4 S9 (PD)(laser on)
G02 X0.250 Y0.500 I0.000 J0.250  F999 
G01 X15.250 Y0.500  
G02 X15.250 Y0.000 I0.000 J-0.250   
G01 X0.250 Y0.000  
M4 S0 (PU)(laser off)
(</Figure>)
(<Figure Id="2" PenColor="black" PenWidth="0.5" Layer="D10" Type="pen" PathLength="21.6"> )
G00 X0.500 Y0.250  
M4 S9 (PD)(laser on)
G02 X0.000 Y0.250 I-0.250 J0.000  F999 
G01 X0.000 Y10.250  
G02 X0.500 Y10.250 I0.250 J0.000   
G01 X0.500 Y0.250  
M4 S0 (PU)(laser off)
(</Figure>)
(<Figure Id="3" PenColor="black" PenWidth="0.5" Layer="D10" Type="pen" PathLength="31.6"> )
G00 X0.250 Y10.000  
M4 S9 (PD)(laser on)
G02 X0.250 Y10.500 I0.000 J0.250  F999 
G01 X15.250 Y10.500  
G02 X15.250 Y10.000 I0.000 J-0.250   
G01 X0.250 Y10.000  
M4 S0 (PU)(laser off)
(</Figure>)
(<Figure Id="4" PenColor="black" PenWidth="0.5" Layer="D10" Type="pen" PathLength="21.6"> )
G00 X15.000 Y10.250  
M4 S9 (PD)(laser on)
G02 X15.500 Y10.250 I0.250 J0.000  F999 
G01 X15.500 Y0.250  
G02 X15.000 Y0.250 I-0.250 J0.000   
G01 X15.000 Y10.250  
M4 S0 (PU)(laser off)
(</Figure>)
(<Figure Id="5" PenColor="black" PenWidth="0.5" Layer="D10" Type="pen" PathLength="29.9"> )
G00 X20.073 Y0.427  
M4 S9 (PD)(laser on)
G01 X30.073 Y10.427 F999 
G02 X30.427 Y10.073 I0.177 J-0.177   
G01 X20.427 Y0.073  
G02 X20.073 Y0.427 I-0.177 J0.177   
M4 S0 (PU)(laser off)
(</Figure>)
(</Group>)
M30
