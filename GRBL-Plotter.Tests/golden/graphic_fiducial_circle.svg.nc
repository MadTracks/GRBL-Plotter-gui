( Use case: Device Laser )
( SVG import by GRBL-Plotter <VERSION> )
( Source: <REPO>\GRBL-Plotter\data\examples\graphic_fiducial_circle.svg )
( !!! No Pen up/down translation !!! )
(<Header >)
( G-Code lines      : 44 )
( Pen Down/Up PD/PU : 9 times )
( Path length PD    : 779.8 mm )
( Path length PU    : 437.3 mm )
( Duration ca.      : 00:01:27 h:m:s )
( Conv. time        : <ELAPSED> )
( SVG dimension : 112.00 112.00 )
( Graphic offset: -1.00 -1.00 new origin: 0.00 0.00)
( Original graphic dimension min:1.000;1.000  max:111.000;111.000)
( Dimension XY: 110.0 110.0 )
(</Header >)
G54 (Setup - GCode-Header)
G90
M04 S0 (PU)(laser off)
(<Group Id="1" none="" ToolNr="1" ToolName="ne: " PathLength="779.8" PathArea="12100.0">)
M9 
(<Figure Id="1" Geometry="path" PenColor="000000" PenWidth="0.200" Layer="layer1-Ebene 1" PathId="path931-7" PathLength="10.0"> )
G00 X55.000 Y50.000  
M4 S9 (PD)(laser on)
G01 X55.000 Y60.000 F999 
M4 S0 (PU)(laser off)
(</Figure>)
(<Figure Id="2" Geometry="path" PenColor="000000" PenWidth="0.200" Layer="layer1-Ebene 1" PathId="path933-1" PathLength="10.0"> )
G00 X60.000 Y55.000  
M4 S9 (PD)(laser on)
G01 X50.000 Y55.000 F999 
M4 S0 (PU)(laser off)
(</Figure>)
(<Figure Id="3" Geometry="circle" PenColor="000000" PenWidth="2.000" Layer="layer2-fiducial" PathId="path817-4" PathLength="31.4"> )
G00 X8.345 Y8.716  
M4 S9 (PD)(laser on)
G03 X8.345 Y8.716 I-3.345 J-3.716  F999 
M4 S0 (PU)(laser off)
(</Figure>)
(<Figure Id="4" Geometry="circle" PenColor="000000" PenWidth="2.000" Layer="layer2-fiducial" PathId="path817-8-0-2" PathLength="31.4"> )
G00 X101.556 Y101.375  
M4 S9 (PD)(laser on)
G03 X101.556 Y101.375 I3.444 J3.625  F999 
M4 S0 (PU)(laser off)
(</Figure>)
(<Figure Id="5" Geometry="circle" PenColor="000000" PenWidth="0.500" Layer="layer1-Ebene 1" PathId="path925-6" PathLength="94.2"> )
G00 X86.389 Y84.762  
M4 S9 (PD)(laser on)
G03 X86.389 Y84.762 I-11.389 J-9.762  F999 
M4 S0 (PU)(laser off)
(</Figure>)
(<Figure Id="6" Geometry="circle" PenColor="000000" PenWidth="0.500" Layer="layer1-Ebene 1" PathId="path929-7" PathLength="94.2"> )
G00 X80.267 Y49.045  
M4 S9 (PD)(laser on)
G03 X80.267 Y49.045 I-5.267 J-14.045  F999 
M4 S0 (PU)(laser off)
(</Figure>)
(<Figure Id="7" Geometry="circle" PenColor="000000" PenWidth="0.500" Layer="layer1-Ebene 1" PathId="path927-8" PathLength="94.2"> )
G00 X50.000 Y35.000  
M4 S9 (PD)(laser on)
G03 X50.000 Y35.000 I-15.000 J0.000  F999 
M4 S0 (PU)(laser off)
(</Figure>)
(<Figure Id="8" Geometry="circle" PenColor="000000" PenWidth="0.500" Layer="layer1-Ebene 1" PathId="path923-8" PathLength="94.2"> )
G00 X40.267 Y60.955  
M4 S9 (PD)(laser on)
G03 X40.267 Y60.955 I-5.267 J14.045  F999 
M4 S0 (PU)(laser off)
(</Figure>)
(<Figure Id="9" Geometry="rect" PenColor="000000" PenWidth="0.500" Layer="layer1-Ebene 1" PathId="rect919-6" PathLength="320.0"> )
G00 X15.000 Y95.000  
M4 S9 (PD)(laser on)
G01 X15.000 Y15.000 F999 
G01 X95.000 Y15.000  
G01 X95.000 Y95.000  
G01 X15.000 Y95.000  
M4 S0 (PU)(laser off)
(</Figure>)
(</Group>)
M30
