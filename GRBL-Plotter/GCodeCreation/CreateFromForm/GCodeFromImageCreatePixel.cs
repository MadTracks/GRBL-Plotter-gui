/*  GRBL-Plotter. Another GCode sender for GRBL.
    This file is part of the GRBL-Plotter application.
   
    Copyright (C) 2018-2025 Sven Hasemann contact: svenhb@web.de

    This program is free software: you can redistribute it and/or modify
    it under the terms of the GNU General Public License as published by
    the Free Software Foundation, either version 3 of the License, or
    (at your option) any later version.

    This program is distributed in the hope that it will be useful,
    but WITHOUT ANY WARRANTY; without even the implied warranty of
    MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
    GNU General Public License for more details.

    You should have received a copy of the GNU General Public License
    along with this program.  If not, see <http://www.gnu.org/licenses/>.
*/
/*
 * 2024-12-12 New routines to draw pixels dot by dot
 * 2024-12-18 Shape from script
 * 2025-04-08 add special function
 * 2025-06-07 FillToolListElements specialCodexxx variables
*/

using GrblPlotter.Helper;
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace GrblPlotter
{
    public partial class GCodeFromImage
    {

        private void BtnPixelArtCalcSize_Click(object sender, EventArgs e)
        {
            UpdateSizeControls();
            ApplyColorCorrections("BtnPixelArtCalcSize_Click");
        }

        private void UpdateSizeControls()
        {
            decimal penWidth = NuDPixelArtDotSize.Value;
            decimal gapWidth = NuDPixelArtGapSize.Value;
            decimal w = NuDPixelArtDotsPerPixel.Value * (penWidth + gapWidth) * originalImage.Width;
            decimal h = NuDPixelArtDotsPerPixel.Value * (penWidth + gapWidth) * originalImage.Height;
            LbLSizeXCode.Text = w.ToString();
            LbLSizeYCode.Text = h.ToString();
        }
    }

    class PixelBox : PictureBox
    {
        protected override void OnPaint(PaintEventArgs pe)
        {
            pe.Graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
            pe.Graphics.PixelOffsetMode = PixelOffsetMode.Half;
            base.OnPaint(pe);
        }
    }
}
