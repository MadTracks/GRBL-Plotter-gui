( Use case: Device Router )
( DXF import by GRBL-Plotter <VERSION> )
( Source: <REPO>\GRBL-Plotter\data\examples\graphic_fiducial.dxf )
( Pen U/D trans: Z|4.9|-1.0 noPWM noSpndTog noLsrMd)
(<Header >)
( G-Code lines      : 34 )
( Pen Down/Up PD/PU : 5 times )
( Path length PD    : 946.2 mm )
( Path length PU    : 177.8 mm )
( Duration ca.      : 00:00:19 h:m:s )
( Conv. time        : <ELAPSED> )
( Layer:0 . color:7 . line type:CONTINUOUS)
( Layer:fiducials . color:5 . line type:CONTINUOUS)
( Graphic offset: 18.00 18.00 new origin: 0.00 0.00)
( Original graphic dimension min:-18.000;-18.000  max:98.000;138.000)
( Dimension XY: 116.0 156.0 )
(</Header >)
G54 (Setup - GCode-Header)
G90
G00 Z4.900 (PU)(JobStart)
M04 S33 (JobStart)
(<Group Id="1" none="" ToolNr="1" ToolName="ne: " PathLength="946.2" PathArea="18096.0">)
(<Figure Id="1" Geometry="Circle" PenColor="0000FF" PenWidth="0.00" Layer="fiducials" PathLength="113.1"> )
G00 X5.272 Y5.272  
G01 Z-0.990 F99 (PD)(Z-down)
G02 X5.272 Y5.272 I12.728 J12.728  F3333 
G00 Z4.900 (PU)(Z-up)
(</Figure>)
(<Figure Id="2" Geometry="Polyline" PenColor="000000" PenWidth="1.00" Layer="0" PathLength="160.0"> )
G00 X38.000 Y58.000  
G01 Z-0.990 F99 (PD)(Z-down)
G01 X38.000 Y98.000 F3333 
G01 X78.000 Y98.000  
G01 X78.000 Y58.000  
G01 X38.000 Y58.000  
G00 Z4.900 (PU)(Z-up)
(</Figure>)
(<Figure Id="3" Geometry="Circle" PenColor="0000FF" PenWidth="0.00" Layer="fiducials" PathLength="113.1"> )
G00 X87.200 Y123.600  
G01 Z-0.990 F99 (PD)(Z-down)
G02 X87.200 Y123.600 I10.800 J14.400  F3333 
G00 Z4.900 (PU)(Z-up)
(</Figure>)
(<Figure Id="4" Geometry="Polyline" PenColor="000000" PenWidth="1.00" Layer="0" PathLength="320.0"> )
G00 X98.000 Y118.000  
G01 Z-0.990 F99 (PD)(Z-down)
G01 X98.000 Y38.000 F3333 
G01 X18.000 Y38.000  
G01 X18.000 Y118.000  
G01 X98.000 Y118.000  
G00 Z4.900 (PU)(Z-up)
(</Figure>)
(<Figure Id="5" Geometry="Polyline" PenColor="000000" PenWidth="1.00" Layer="0" PathLength="240.0"> )
G00 X88.000 Y108.000  
G01 Z-0.990 F99 (PD)(Z-down)
G01 X88.000 Y48.000 F3333 
G01 X28.000 Y48.000  
G01 X28.000 Y108.000  
G01 X88.000 Y108.000  
G00 Z4.900 (PU)(Z-up)
(</Figure>)
(</Group>)
M05 (JobEnd)
M30
