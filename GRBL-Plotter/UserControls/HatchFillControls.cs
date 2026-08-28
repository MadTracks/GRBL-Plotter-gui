/*  Ayar ekrani icin kontrol tanimlari (dolgu secenekleri).
 *
 *  NEDEN BURADA: bu metot Core\ToolList.cs icindeki OptionPropHatchFill'de duruyordu
 *  ama urettigi sey SUNUM verisi - ayar ekranindaki alanlarin adi, araligi, artisi.
 *  ControlDefaults zaten UserControls'te tanimli bir UI yapisi; motor onu tanimamali.
 *  Proje ayrimi sirasinda derleyicinin yakaladigi son bagimlilik buydu.
 */

using System.Collections.Generic;

namespace GrblPlotter.UserControls
{
    internal static class HatchFillControls
    {
        public static void HatchFillControlDefaults(List<ControlDefaults> list)
        {
            list.Add(new ControlDefaults(ImportHost.Localize("optionFillEnable"), "Enable"));              //  min, max, inc
            list.Add(new ControlDefaults(ImportHost.Localize("optionFillCross"), "Cross"));              //  min, max, inc
            list.Add(new ControlDefaults(ImportHost.Localize("optionFillDistance"), "Distance", new decimal[] { 0.01m, 10m, 0.1m, 2m }));
            list.Add(new ControlDefaults(ImportHost.Localize("optionFillGradient"), "Gradient", new decimal[] { 0m, 10m, 0.5m, 1m }));
            list.Add(new ControlDefaults(ImportHost.Localize("optionFillAngle"), "Angle", new decimal[] { 0m, 180m, 15m, 1m }));
            list.Add(new ControlDefaults(ImportHost.Localize("optionFillAngleIncrementEnable"), "AngleIncrementEnable"));              //  min, max, inc
            list.Add(new ControlDefaults(ImportHost.Localize("optionFillAngleIncrement"), "AngleIncrement", new decimal[] { 0m, 90m, 5m, 1m }));
            list.Add(new ControlDefaults(ImportHost.Localize("optionFillInsetDistance"), "InsetDistance", new decimal[] { 0.0m, 10m, 0.1m, 2m }));
            list.Add(new ControlDefaults(ImportHost.Localize("optionFillDeletePath"), "DeletePath"));              //  min, max, inc
        }
    }
}