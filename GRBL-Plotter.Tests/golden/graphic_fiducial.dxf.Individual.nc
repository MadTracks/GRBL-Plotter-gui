( Use case: ? )
( DXF import by GRBL-Plotter <VERSION> )
( Source: <REPO>\GRBL-Plotter\data\examples\graphic_fiducial.dxf )
( Pen U/D trans: Z|2.0|-2.0 noPWM noSpndTog noLsrMd)
(<Header >)
( G-Code lines      : 35 )
( Pen Down/Up PD/PU : 5 times )
( Path length PD    : 946.2 mm )
( Path length PU    : 376.7 mm )
( Duration ca.      : 00:00:35 h:m:s )
( Conv. time        : <ELAPSED> )
( Layer:0 . color:7 . line type:CONTINUOUS)
( Layer:fiducials . color:5 . line type:CONTINUOUS)
( Graphic offset: 18.00 18.00 new origin: 0.00 0.00)
( Original graphic dimension min:-18.000;-18.000  max:98.000;138.000)
( Dimension XY: 116.0 156.0 )
(</Header >)
G54 (Setup - GCode-Header)
G90
G00 Z2.000
M3 S1000 (StartJob)
(<Figure Id="1" Geometry="Polyline" PenColor="000000" PenWidth="1.00" Layer="0" PathLength="240.0"> )
G00 X28.000 Y108.000  
G01 Z-2.000 F1000 (PD)
G01 X88.000 Y108.000 F2000 
G01 X88.000 Y48.000  
G01 X28.000 Y48.000  
G01 X28.000 Y108.000  
G00 Z2.000 (PU)
(</Figure>)
(<Figure Id="2" Geometry="Polyline" PenColor="000000" PenWidth="1.00" Layer="0" PathLength="160.0"> )
G00 X38.000 Y98.000  
G01 Z-2.000 F1000 (PD)
G01 X78.000 Y98.000 F2000 
G01 X78.000 Y58.000  
G01 X38.000 Y58.000  
G01 X38.000 Y98.000  
G00 Z2.000 (PU)
(</Figure>)
(<Figure Id="3" Geometry="Circle" PenColor="0000FF" PenWidth="0.00" Layer="fiducials" PathLength="113.1"> )
G00 X83.023 Y128.015  
G01 Z-2.000 F1000 (PD)
G02 X83.023 Y128.015 I14.977 J9.985  F2000 
G00 Z2.000 (PU)
(</Figure>)
(<Figure Id="4" Geometry="Circle" PenColor="0000FF" PenWidth="0.00" Layer="fiducials" PathLength="113.1"> )
G00 X29.386 Y31.942  
G01 Z-2.000 F1000 (PD)
G02 X29.386 Y31.942 I-11.386 J-13.942  F2000 
G00 Z2.000 (PU)
(</Figure>)
(<Figure Id="5" Geometry="Polyline" PenColor="000000" PenWidth="1.00" Layer="0" PathLength="320.0"> )
G00 X18.000 Y118.000  
G01 Z-2.000 F1000 (PD)
G01 X98.000 Y118.000 F2000 
G01 X98.000 Y38.000  
G01 X18.000 Y38.000  
G01 X18.000 Y118.000  
G00 Z2.000 (PU)
(</Figure>)
M05(EndJob)
M30
