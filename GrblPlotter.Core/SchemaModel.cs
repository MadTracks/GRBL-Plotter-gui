/*  Is Semasi (Job Schema) veri modeli.
 *
 *  Operator is akisinda bir sema tek basina bir "uretim recetesi"dir:
 *  kaynak cizim, uretilmis G-code, arac listesi (tools.xml), onizleme kucuk resmi,
 *  varsayilan kopya sayisi ve cizim/plotter ayarlarinin tam anlik goruntusu.
 *
 *  Sayisal degerler JSON icinde invariant bicimde serilestirilir; Core katmaninda
 *  System.Windows.Forms veya Properties.Settings referansi yoktur.
 */

using System;
using System.Collections.Generic;
using System.Runtime.Serialization;

namespace GrblPlotter
{
    [DataContract]
    public sealed class SchemaToolSummary
    {
        [DataMember(Name = "toolNr", Order = 1)]
        public int ToolNr { get; set; } = 1;

        [DataMember(Name = "name", Order = 2)]
        public string Name { get; set; } = "";

        [DataMember(Name = "colorHex", Order = 3)]
        public string ColorHex { get; set; } = "#1b1d1e";

        [DataMember(Name = "toolType", Order = 4)]
        public string ToolType { get; set; } = "pen";

        [DataMember(Name = "diameterMm", Order = 5)]
        public double DiameterMm { get; set; } = 0.5;

        [DataMember(Name = "feedXY", Order = 6)]
        public double FeedXY { get; set; } = 2000;
    }

    [DataContract]
    public sealed class JobSchema
    {
        [DataMember(Name = "version", Order = 1)]
        public int Version { get; set; } = 1;

        [DataMember(Name = "id", Order = 2)]
        public string Id { get; set; } = "";

        [DataMember(Name = "name", Order = 3)]
        public string Name { get; set; } = "";

        [DataMember(Name = "notes", Order = 4)]
        public string Notes { get; set; } = "";

        [DataMember(Name = "createdUtc", Order = 5)]
        public string CreatedUtc { get; set; } = "";

        [DataMember(Name = "updatedUtc", Order = 6)]
        public string UpdatedUtc { get; set; } = "";

        [DataMember(Name = "lastUsedUtc", Order = 7)]
        public string LastUsedUtc { get; set; } = "";

        [DataMember(Name = "sourceFileName", Order = 8)]
        public string SourceFileName { get; set; } = "";

        [DataMember(Name = "sourceType", Order = 9)]
        public string SourceType { get; set; } = "";

        [DataMember(Name = "defaultCopies", Order = 10)]
        public int DefaultCopies { get; set; } = 1;

        [DataMember(Name = "totalRuns", Order = 11)]
        public int TotalRuns { get; set; }

        [DataMember(Name = "totalCopiesProduced", Order = 12)]
        public int TotalCopiesProduced { get; set; }

        [DataMember(Name = "totalCopiesRejected", Order = 13)]
        public int TotalCopiesRejected { get; set; }

        [DataMember(Name = "widthMm", Order = 14)]
        public double WidthMm { get; set; }

        [DataMember(Name = "heightMm", Order = 15)]
        public double HeightMm { get; set; }

        [DataMember(Name = "minXMm", Order = 16)]
        public double MinXMm { get; set; }

        [DataMember(Name = "minYMm", Order = 17)]
        public double MinYMm { get; set; }

        [DataMember(Name = "estimatedSeconds", Order = 18)]
        public double EstimatedSeconds { get; set; }

        [DataMember(Name = "lineCount", Order = 19)]
        public int LineCount { get; set; }

        [DataMember(Name = "originCorner", Order = 20)]
        public int OriginCorner { get; set; } = 1; // 1..9 (1 = sol-alt)

        [DataMember(Name = "parkOnFinish", Order = 21)]
        public bool ParkOnFinish { get; set; } = true;

        [DataMember(Name = "plotterMode", Order = 22)]
        public string PlotterMode { get; set; } = "z"; // "z" (Z ekseni) | "servo"

        [DataMember(Name = "pressureControlMode", Order = 25)]
        public string PressureControlMode { get; set; } = "z_height"; // "z_height" | "current" | "sensor"

        [DataMember(Name = "materialPreset", Order = 26)]
        public string MaterialPreset { get; set; } = ""; // "vinyl" | "paper" | "cardboard" | "leather" | ""

        [DataMember(Name = "vacuumEnabled", Order = 27)]
        public bool VacuumEnabled { get; set; } = true;

        [DataMember(Name = "regmarks", Order = 28, EmitDefaultValue = false)]
        public List<SchemaRegmarkPoint> Regmarks { get; set; } = new List<SchemaRegmarkPoint>();

        [OnDeserializing]
        private void OnDeserializing(StreamingContext context)
        {
            ParkOnFinish = true;
            VacuumEnabled = true;
            Regmarks = new List<SchemaRegmarkPoint>();
        }

        [DataMember(Name = "tools", Order = 23)]
        public List<SchemaToolSummary> Tools { get; set; } = new List<SchemaToolSummary>();

        [DataMember(Name = "settings", Order = 24)]
        public Dictionary<string, string> Settings { get; set; } = new Dictionary<string, string>();
    }

    [DataContract]
    public sealed class SchemaRegmarkPoint
    {
        [DataMember(Name = "x", Order = 1)]
        public double X { get; set; }

        [DataMember(Name = "y", Order = 2)]
        public double Y { get; set; }
    }

    public sealed class SchemaSaveRequest
    {
        public JobSchema Schema { get; set; }
        public string SourceFilePath { get; set; }
        public byte[] SourceFileBytes { get; set; }
        public string SourceExtension { get; set; }
        public string GCodeContent { get; set; }
        public string ToolsXmlContent { get; set; }
        public byte[] ThumbnailPngBytes { get; set; }
    }
}
