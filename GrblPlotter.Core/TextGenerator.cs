/*  Metinden G-code ureten motor.
 *
 *  NEDEN AYRI: uretim mantigi GCodeFromText formunun icindeydi ve girdilerini
 *  dogrudan kontrollerden okuyordu (tBText.Text, NudFontSize.Value, ...). Bu,
 *  ayni ureteci web arayuzunden cagirmayi imkansiz kiliyordu - kontrol yoksa
 *  girdi de yok. Artik girdi duz bir nesne: kimin doldurdugu motorun umurunda
 *  degil.
 *
 *  MOTOR NE YAPMAZ: dialog gostermez, ayar kaydetmez, pencere konumu bilmez.
 *  Bunlar cagiranin isi - form kendi kontrollerini, kopru kendi mesajini bilir.
 *  Font secilmemisse motor sessizce cikar (false doner); "lutfen font secin"
 *  kutusunu cikarmak arayuzun karari.
 *
 *  CIKTI DONUS DEGERI DEGIL: uretim sonucu Graphic.GCode'da birikiyor - butun
 *  importer'larla ayni kalip. Cagiran oradan aliyor.
 */

using System.Drawing;

namespace GrblPlotter
{
    /// <summary>Metin hizalamasi. Hershey ve Windows font yollari ayni degeri farkli API'lere ceviriyor.</summary>
    internal enum TextAlign
    {
        Left = 0,
        Center = 1,
        Right = 2
    }

    /// <summary>
    /// Metin uretecinin butun girdileri. Duz veri: WinForms'a da web'e de bagli degil.
    /// </summary>
    internal sealed class TextGeneratorRequest
    {
        /// <summary>Secili cihaz Router/Plotter/Laser mi (sekme indeksi kucuk 3).
        /// Oyleyse kod ayarlari cihazdan geliyor ve anahat her zaman ciziliyor.</summary>
        public bool IsDevice { get; set; } = true;

        /// <summary>Taranmis dolgu (yalnizca cihaz kipi disinda).</summary>
        public bool HatchFill { get; set; }

        /// <summary>Harflerin anahatti cizilsin mi. Cihaz kipinde her zaman cizilir.</summary>
        public bool Outline { get; set; }

        /// <summary>Kalem rengi, "#RRGGBB". Dolgu her zaman bu renk; anahat
        /// <see cref="Outline"/> kapaliysa "none".</summary>
        public string PenColorHtml { get; set; } = "#000000";

        /// <summary>true: Hershey vektor fontu. false: Windows sistem fontu.</summary>
        public bool UseHersheyFont { get; set; } = true;

        /// <summary>Cizilecek metin (Hershey yolu bunu kullanir).</summary>
        public string Text { get; set; } = "";

        public TextAlign Alignment { get; set; } = TextAlign.Left;

        /* ---- Hershey yolu ---- */

        /// <summary>Font adi. Bos ise uretim yapilmaz - secim yok demektir.</summary>
        public string HersheyFontName { get; set; } = "";

        /// <summary>Harf yuksekligi.</summary>
        public double FontSize { get; set; } = 10;

        /// <summary>Harfler arasi ek mesafe.</summary>
        public double LetterDistance { get; set; }

        /// <summary>Satirlar arasi mesafe (mutlak; motor FontSize'a boluyor).</summary>
        public double LineDistance { get; set; }

        public bool PauseChar { get; set; }
        public bool PauseWord { get; set; }
        public bool PauseLine { get; set; }
        public bool ConnectLetter { get; set; }
        public bool SmoothPath { get; set; }

        /// <summary>Otomatik satir kesme acik mi.</summary>
        public bool LineBreakEnabled { get; set; }

        /// <summary>Satir kesme genisligi. <see cref="LineBreakEnabled"/> kapaliysa yok sayilir.</summary>
        public double LineBreak { get; set; }

        /* ---- Windows font yolu ---- */

        /// <summary>Sistem fontu. Yalnizca <see cref="UseHersheyFont"/> false iken kullanilir.</summary>
        public Font SystemFont { get; set; }

        /// <summary>
        /// Satirlara bolunmus metin. AYRI bir alan, cunku sarma islemini bugun
        /// TextBox'in kendi satir duzeni yapiyor (GetLineFromCharIndex) - motorun
        /// yeniden uretebilecegi bir sey degil, o yuzden sonucu disaridan geliyor.
        /// </summary>
        public string WrappedText { get; set; } = "";
    }

    internal static class TextGenerator
    {
        private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();

        /// <summary>
        /// Metni G-code'a cevirir. Sonuc <c>Graphic.GCode</c> icinde birikir.
        /// </summary>
        /// <returns>
        /// Uretim yapildiysa true. false yalnizca Hershey yolunda font secilmemisse -
        /// cagiran taraf kullaniciyi uyarabilsin diye.
        /// </returns>
        public static bool Create(TextGeneratorRequest request)
        {
            if (request == null) return false;

            if (request.UseHersheyFont && string.IsNullOrEmpty(request.HersheyFontName))
                return false;

            ImportVisuals.PathBackground.Reset();
            Graphic.CleanUp();
            Graphic.Init(Graphic.SourceType.Text, "", null, null);

            if (!request.IsDevice)
            {
                Graphic.graphicInformation.ApplyHatchFillSVG = request.HatchFill;
                Graphic.graphicInformation.OptionNodesOnly = false;
                /* Anlik goruntuden okumak guvenli: Graphic.Init az once
                 * ImportSettings.Refresh() cagirdi (GraphicCollectData.cs:227),
                 * yani goruntu taze. Form burada Properties.Settings'i CANLI
                 * okuyordu; sira boyle oldugu icin sonuc ayni. */
                Graphic.graphicInformation.OptionCodeSortDistance = ImportSettings.Current.importGraphicSortDistance;

                Graphic.graphicInformation.FigureEnable = true;
                Graphic.graphicInformation.GroupEnable = true;
                Graphic.graphicInformation.GroupOption = Graphic.GroupOption.ByType;
            }

            Graphic.maxObjectCountBeforeReducingXML = 0;   // no limit

            Graphic.SetType("Text");

            if (request.Outline || request.IsDevice)
                Graphic.SetPenColor(request.PenColorHtml);
            else
                Graphic.SetPenColor("none");
            Graphic.SetPenFill(request.PenColorHtml);

            if (request.UseHersheyFont)
                CreateFromHersheyFont(request);
            else
                CreateFromSystemFont(request);

            Logger.Trace("Create Text");
            Graphic.CreateGCode();          // sonuc Graphic.GCode icinde
            return true;
        }

        /// <summary>
        /// Metindeki, secili fontun cizemeyecegi karakterler (tekrarsiz, sirali).
        /// Bos dizi "hepsi cizilir" demek.
        ///
        /// NEDEN VAR: gomulu vektor fontlari karakteri (char - 32) ile indeksliyor,
        /// yani yalnizca ASCII 32..126 var. Turkce harfler bu araligin disinda ve
        /// SESSIZCE dusuyorlar - kullanici bos ya da eksik bir sayfa aliyor, hicbir
        /// uyari gormeden. Olculdu: "CGISOU cgisou" hic yol uretmiyor.
        ///
        /// DOSYA TABANLI FONTLAR icin iddia ETMIYORUZ. .lff/.svg fontlari karakteri
        /// dogrudan indeksliyor (GCodeFromFont.cs:299) ve icerikleri dosyaya gore
        /// degisiyor; dosyayi acmadan bilinemez, o yuzden bos donuyor. Bilmedigimizi
        /// "sorun yok" diye raporlamak uyariyi degersizlestirirdi.
        /// </summary>
        public static char[] UnsupportedCharacters(string fontName, string text)
        {
            if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(fontName))
                return new char[0];

            if (!GCodeFromFont.HersheyFonts.ContainsKey(fontName))
                return new char[0];              // dosya tabanli font - bilinmiyor

            string[] glyphs = GCodeFromFont.HersheyFonts[fontName];
            System.Collections.Generic.SortedSet<char> missing = new System.Collections.Generic.SortedSet<char>();

            foreach (char c in text)
            {
                if (c == '\r' || c == '\n' || c == '\t') continue;

                int index = c - 32;
                if (index < 0 || index > 95 || index >= glyphs.Length)
                    missing.Add(c);
            }

            char[] result = new char[missing.Count];
            missing.CopyTo(result);
            return result;
        }

        /// <summary>
        /// Vektor font yolu. Satir mesafesi FontSize'a BOLUNUYOR: GCodeFromFont
        /// mesafeyi yukseklik katsayisi olarak bekliyor, arayuz ise mutlak mm
        /// olarak tutuyor.
        /// </summary>
        private static void CreateFromHersheyFont(TextGeneratorRequest request)
        {
            GCodeFromFont.Reset();
            GCodeFromFont.GCText = request.Text;
            GCodeFromFont.GCFontName = request.HersheyFontName;
            GCodeFromFont.GCHeight = request.FontSize;
            GCodeFromFont.GCFontDistance = request.LetterDistance;
            GCodeFromFont.GCLineDistance = request.LineDistance / request.FontSize;
            GCodeFromFont.GCSpacing = (request.LineDistance / request.FontSize) / 1.5;
            GCodeFromFont.GCPauseChar = request.PauseChar;
            GCodeFromFont.GCPauseWord = request.PauseWord;
            GCodeFromFont.GCPauseLine = request.PauseLine;
            GCodeFromFont.GCConnectLetter = request.ConnectLetter;
            GCodeFromFont.GCSmoothPath = request.SmoothPath;

            GCodeFromFont.GetCode(request.LineBreakEnabled ? request.LineBreak : 0);

            // Sola hizalama zaten uretimin dogal sonucu - yalnizca digerleri isleniyor.
            if (request.Alignment != TextAlign.Left)
                Graphic.AlignLines((int)request.Alignment);
        }

        private static void CreateFromSystemFont(TextGeneratorRequest request)
        {
            Graphic.SetFont(request.SystemFont, request.PauseChar);

            StringAlignment alignment = StringAlignment.Near;
            if (request.Alignment == TextAlign.Center) alignment = StringAlignment.Center;
            else if (request.Alignment == TextAlign.Right) alignment = StringAlignment.Far;

            Graphic.AddText(request.WrappedText, alignment);
        }
    }
}
