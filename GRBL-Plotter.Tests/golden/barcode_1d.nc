( Use case: Device Laser )
( Barcode import by GRBL-Plotter <VERSION> )
( !!! No Pen up/down translation !!! )
(<Header >)
( G-Code lines      : 47 )
( Pen Down/Up PD/PU : 5 times )
( Path length PD    : 162.8 mm )
( Path length PU    : 4.0 mm )
( Duration ca.      : 00:00:31 h:m:s )
( Conv. time        : <ELAPSED> )
( Barcode type :CODE128 )
( Barcode width:7 height:10)
( Dimension XY: 6.8 10.0 )
(</Header >)
G54 (Setup - GCode-Header)
G90
M04 S0 (PU)(laser off)
(<Group Id="1" Type="Barcode" ToolNr="1" ToolName="Type: Barcode" PathLength="162.8" PathArea="67.5">)
(<Figure Id="1"  PenColor="black"  PenWidth="1.230">)
M9 
G00 X0.000 Y0.000  
M4 S9 (PD)(laser on)
G01 X0.000 Y10.000 F999 
G01 X0.250 Y10.000  
G01 X0.250 Y0.000  
M4 S0 (PU)(laser off)
G00 X1.000 Y0.000  
M4 S9 (PD)(laser on)
G01 X1.000 Y10.000 F999 
G01 X1.250 Y10.000  
G01 X1.250 Y0.000  
G01 X1.500 Y0.000  
G01 X1.500 Y10.000  
G01 X1.750 Y10.000  
G01 X1.750 Y0.000  
M4 S0 (PU)(laser off)
G00 X3.000 Y0.000  
M4 S9 (PD)(laser on)
G01 X3.000 Y10.000 F999 
G01 X3.250 Y10.000  
G01 X3.250 Y0.000  
M4 S0 (PU)(laser off)
G00 X4.000 Y0.000  
M4 S9 (PD)(laser on)
G01 X4.000 Y10.000 F999 
G01 X4.250 Y10.000  
G01 X4.250 Y0.000  
G01 X4.500 Y0.000  
G01 X4.500 Y10.000  
G01 X4.750 Y10.000  
G01 X4.750 Y0.000  
G01 X5.000 Y0.000  
G01 X5.000 Y10.000  
G01 X5.250 Y10.000  
G01 X5.250 Y0.000  
M4 S0 (PU)(laser off)
G00 X6.500 Y0.000  
M4 S9 (PD)(laser on)
G01 X6.500 Y10.000 F999 
G01 X6.750 Y10.000  
G01 X6.750 Y0.000  
M4 S0 (PU)(laser off)
(</Figure>)
(</Group>)
M30
