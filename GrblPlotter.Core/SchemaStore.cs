/*  Is Semasi (Job Schema) disk deposu.
 *
 *  Her sema AppHost.SchemasFolder() altinda kendi klasorunde yasar:
 *    <schemasRoot>/<id>/
 *      schema.json   - JobSchema ust verisi + invariant ayar anlik goruntusu
 *      source.<ext>  - kaynak dosya kopyasi (dis dosya silinse de sema bozulmaz)
 *      output.nc     - uretilmis, calistirmaya hazir G-code
 *      tools.xml     - bu semaya ait kalem/bicak tablosu
 *      thumb.png     - 2D kanvas onizleme gorseli
 */

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.Serialization.Json;
using System.Text;

namespace GrblPlotter
{
    public sealed class SchemaStore
    {
        private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();

        private readonly Func<string> rootProvider;

        public SchemaStore()
            : this(() => AppHost.SchemasFolder())
        {
        }

        public SchemaStore(string explicitRoot)
            : this(() => explicitRoot)
        {
        }

        public SchemaStore(Func<string> rootFolderProvider)
        {
            rootProvider = rootFolderProvider ?? throw new ArgumentNullException(nameof(rootFolderProvider));
        }

        public string RootFolder
        {
            get
            {
                string root = rootProvider() ?? "";
                if (string.IsNullOrWhiteSpace(root))
                    throw new InvalidOperationException("Şema klasörü yapılandırılmamış (AppHost.SchemasFolder).");
                return Path.GetFullPath(root);
            }
        }

        public void EnsureRoot()
        {
            Directory.CreateDirectory(RootFolder);
        }

        public List<JobSchema> List()
        {
            string root = RootFolder;
            if (!Directory.Exists(root))
                return new List<JobSchema>();

            var list = new List<JobSchema>();
            foreach (string dir in Directory.GetDirectories(root))
            {
                string jsonPath = Path.Combine(dir, "schema.json");
                if (!File.Exists(jsonPath)) continue;

                try
                {
                    JobSchema schema = DeserializeSchema(File.ReadAllBytes(jsonPath));
                    if (schema != null)
                    {
                        if (string.IsNullOrWhiteSpace(schema.Id))
                            schema.Id = Path.GetFileName(dir);
                        Normalize(schema);
                        list.Add(schema);
                    }
                }
                catch (Exception ex)
                {
                    Logger.Warn(ex, "Şema okunamadı: {0}", jsonPath);
                }
            }

            return list
                .OrderByDescending(s => !string.IsNullOrEmpty(s.LastUsedUtc) ? s.LastUsedUtc : s.UpdatedUtc, StringComparer.Ordinal)
                .ThenBy(s => s.Name ?? "", StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }

        public JobSchema Load(string id)
        {
            string dir = GetSchemaDirectory(id, mustExist: true);
            string jsonPath = Path.Combine(dir, "schema.json");
            if (!File.Exists(jsonPath))
                throw new FileNotFoundException("schema.json bulunamadı: " + id, jsonPath);

            JobSchema schema = DeserializeSchema(File.ReadAllBytes(jsonPath));
            if (schema == null)
                throw new InvalidDataException("schema.json çözümlenemedi: " + id);

            schema.Id = SanitizeId(id);
            Normalize(schema);
            return schema;
        }

        public bool Exists(string id)
        {
            if (!IsValidId(id)) return false;
            string dir = Path.Combine(RootFolder, id.Trim());
            return File.Exists(Path.Combine(dir, "schema.json"));
        }

        public JobSchema Save(SchemaSaveRequest request)
        {
            if (request == null || request.Schema == null)
                throw new ArgumentNullException(nameof(request));

            EnsureRoot();

            JobSchema schema = request.Schema;
            string nowIso = UtcNowIso();

            if (string.IsNullOrWhiteSpace(schema.Id))
                schema.Id = GenerateNewId(schema.Name);
            else
                schema.Id = SanitizeId(schema.Id);

            if (string.IsNullOrWhiteSpace(schema.Name))
                schema.Name = "Adsız Şema";

            if (string.IsNullOrWhiteSpace(schema.CreatedUtc))
                schema.CreatedUtc = nowIso;
            schema.UpdatedUtc = nowIso;
            Normalize(schema);

            string dir = GetSchemaDirectory(schema.Id, mustExist: false);
            Directory.CreateDirectory(dir);

            // 1. Kaynak dosyasi kopyasi
            if (!string.IsNullOrWhiteSpace(request.SourceFilePath) && File.Exists(request.SourceFilePath))
            {
                string ext = NormalizeExtension(Path.GetExtension(request.SourceFilePath));
                string targetName = "source" + ext;
                string targetPath = Path.Combine(dir, targetName);
                string fullSource = Path.GetFullPath(request.SourceFilePath);
                string fullTarget = Path.GetFullPath(targetPath);

                // Mevcut sema duzenlenirken kaynak dosya zaten bu klasordeki source.* olabilir;
                // ayni dosyayi once silip sonra kendisinden kopyalamaya calismak FileNotFoundException verir.
                if (!string.Equals(fullSource, fullTarget, StringComparison.OrdinalIgnoreCase))
                {
                    string tempPath = Path.Combine(dir, ".source.tmp" + ext);
                    File.Copy(fullSource, tempPath, overwrite: true);
                    RemoveExistingSourceFiles(dir);
                    if (File.Exists(targetPath))
                        File.Delete(targetPath);
                    File.Move(tempPath, targetPath);
                }
                schema.SourceFileName = targetName;
            }
            else if (request.SourceFileBytes != null && request.SourceFileBytes.Length > 0)
            {
                string ext = NormalizeExtension(request.SourceExtension);
                RemoveExistingSourceFiles(dir);
                string targetName = "source" + ext;
                File.WriteAllBytes(Path.Combine(dir, targetName), request.SourceFileBytes);
                schema.SourceFileName = targetName;
            }

            // 2. Hazir G-code ciktisi
            if (request.GCodeContent != null)
            {
                File.WriteAllText(Path.Combine(dir, "output.nc"), request.GCodeContent, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                schema.LineCount = CountLines(request.GCodeContent);
            }

            // 3. Arac listesi XML
            if (request.ToolsXmlContent != null)
            {
                File.WriteAllText(Path.Combine(dir, "tools.xml"), request.ToolsXmlContent, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            }

            // 4. Onizleme kucuk resmi
            if (request.ThumbnailPngBytes != null && request.ThumbnailPngBytes.Length > 0)
            {
                File.WriteAllBytes(Path.Combine(dir, "thumb.png"), request.ThumbnailPngBytes);
            }

            // 5. schema.json (atomik yazim icin gecici dosya + degistir)
            WriteSchemaJson(dir, schema);
            return schema;
        }

        public JobSchema Duplicate(string sourceId, string newName = null)
        {
            JobSchema original = Load(sourceId);
            string srcDir = GetSchemaDirectory(sourceId, mustExist: true);

            string copyName = string.IsNullOrWhiteSpace(newName)
                ? (original.Name + " (Kopya)")
                : newName.Trim();

            string newId = GenerateNewId(copyName);
            string dstDir = GetSchemaDirectory(newId, mustExist: false);
            Directory.CreateDirectory(dstDir);

            foreach (string file in Directory.GetFiles(srcDir))
            {
                string fileName = Path.GetFileName(file);
                if (string.Equals(fileName, "schema.json", StringComparison.OrdinalIgnoreCase))
                    continue;
                File.Copy(file, Path.Combine(dstDir, fileName), overwrite: true);
            }

            string nowIso = UtcNowIso();
            original.Id = newId;
            original.Name = copyName;
            original.CreatedUtc = nowIso;
            original.UpdatedUtc = nowIso;
            original.LastUsedUtc = "";
            original.TotalRuns = 0;
            original.TotalCopiesProduced = 0;
            original.TotalCopiesRejected = 0;

            WriteSchemaJson(dstDir, original);
            return original;
        }

        public bool Delete(string id)
        {
            string dir = GetSchemaDirectory(id, mustExist: false);
            if (!Directory.Exists(dir))
                return false;

            Directory.Delete(dir, recursive: true);
            return true;
        }

        public JobSchema RecordRun(string id, int copiesProduced, int copiesRejected)
        {
            JobSchema schema = Load(id);
            string dir = GetSchemaDirectory(id, mustExist: true);
            schema.LastUsedUtc = UtcNowIso();
            schema.TotalRuns = Math.Max(0, schema.TotalRuns) + 1;
            schema.TotalCopiesProduced = Math.Max(0, schema.TotalCopiesProduced) + Math.Max(0, copiesProduced);
            schema.TotalCopiesRejected = Math.Max(0, schema.TotalCopiesRejected) + Math.Max(0, copiesRejected);
            WriteSchemaJson(dir, schema);
            return schema;
        }

        public string GetGCodePath(string id)
        {
            string dir = GetSchemaDirectory(id, mustExist: true);
            return Path.Combine(dir, "output.nc");
        }

        public string ReadGCode(string id)
        {
            string path = GetGCodePath(id);
            return File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8) : "";
        }

        public string GetToolsXmlPath(string id)
        {
            string dir = GetSchemaDirectory(id, mustExist: true);
            return Path.Combine(dir, "tools.xml");
        }

        public string GetSourceFilePath(string id)
        {
            JobSchema schema = Load(id);
            string dir = GetSchemaDirectory(id, mustExist: true);
            if (!string.IsNullOrWhiteSpace(schema.SourceFileName))
            {
                string safeName = Path.GetFileName(schema.SourceFileName);
                string candidate = Path.Combine(dir, safeName);
                if (File.Exists(candidate)) return candidate;
            }
            string fallback = Directory.GetFiles(dir, "source.*").FirstOrDefault();
            return fallback ?? "";
        }

        public byte[] ReadThumbnailBytes(string id)
        {
            string dir = GetSchemaDirectory(id, mustExist: false);
            string thumbPath = Path.Combine(dir, "thumb.png");
            return File.Exists(thumbPath) ? File.ReadAllBytes(thumbPath) : null;
        }

        public void ExportZip(string id, string destinationZipPath)
        {
            string dir = GetSchemaDirectory(id, mustExist: true);
            string parent = Path.GetDirectoryName(Path.GetFullPath(destinationZipPath));
            if (!string.IsNullOrEmpty(parent))
                Directory.CreateDirectory(parent);
            if (File.Exists(destinationZipPath))
                File.Delete(destinationZipPath);

            ZipFile.CreateFromDirectory(dir, destinationZipPath, CompressionLevel.Optimal, includeBaseDirectory: false);
        }

        public void ExportAllZip(string destinationZipPath)
        {
            EnsureRoot();
            string parent = Path.GetDirectoryName(Path.GetFullPath(destinationZipPath));
            if (!string.IsNullOrEmpty(parent))
                Directory.CreateDirectory(parent);
            if (File.Exists(destinationZipPath))
                File.Delete(destinationZipPath);

            ZipFile.CreateFromDirectory(RootFolder, destinationZipPath, CompressionLevel.Optimal, includeBaseDirectory: false);
        }

        public List<JobSchema> ImportZip(string zipPath)
        {
            if (string.IsNullOrWhiteSpace(zipPath) || !File.Exists(zipPath))
                throw new FileNotFoundException("Şema arşivi bulunamadı.", zipPath);

            EnsureRoot();
            var imported = new List<JobSchema>();

            using (ZipArchive archive = ZipFile.OpenRead(zipPath))
            {
                bool singleRootSchema = archive.Entries.Any(e =>
                    string.Equals(e.FullName.Replace('\\', '/'), "schema.json", StringComparison.OrdinalIgnoreCase));

                if (singleRootSchema)
                {
                    JobSchema one = ImportSingleSchemaFromArchive(archive, prefix: "");
                    if (one != null) imported.Add(one);
                }
                else
                {
                    var prefixes = archive.Entries
                        .Select(e => e.FullName.Replace('\\', '/'))
                        .Where(p => p.EndsWith("/schema.json", StringComparison.OrdinalIgnoreCase))
                        .Select(p => p.Substring(0, p.Length - "schema.json".Length))
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .ToList();

                    foreach (string prefix in prefixes)
                    {
                        JobSchema item = ImportSingleSchemaFromArchive(archive, prefix);
                        if (item != null) imported.Add(item);
                    }
                }
            }

            return imported;
        }

        private JobSchema ImportSingleSchemaFromArchive(ZipArchive archive, string prefix)
        {
            ZipArchiveEntry schemaEntry = archive.Entries.FirstOrDefault(e =>
                string.Equals(e.FullName.Replace('\\', '/'), prefix + "schema.json", StringComparison.OrdinalIgnoreCase));
            if (schemaEntry == null) return null;

            JobSchema schema;
            using (Stream s = schemaEntry.Open())
            using (var ms = new MemoryStream())
            {
                s.CopyTo(ms);
                schema = DeserializeSchema(ms.ToArray());
            }
            if (schema == null) return null;

            string candidateId = IsValidId(schema.Id) ? schema.Id.Trim() : GenerateNewId(schema.Name);
            if (Exists(candidateId))
                candidateId = GenerateNewId(schema.Name);

            schema.Id = candidateId;
            Normalize(schema);

            string targetDir = GetSchemaDirectory(candidateId, mustExist: false);
            Directory.CreateDirectory(targetDir);

            foreach (ZipArchiveEntry entry in archive.Entries)
            {
                string full = entry.FullName.Replace('\\', '/');
                if (!full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                string rel = full.Substring(prefix.Length);
                if (string.IsNullOrEmpty(rel) || rel.Contains("/") || rel.Contains("..")) continue;
                if (string.Equals(rel, "schema.json", StringComparison.OrdinalIgnoreCase)) continue;

                string outFile = Path.Combine(targetDir, Path.GetFileName(rel));
                entry.ExtractToFile(outFile, overwrite: true);
            }

            schema.UpdatedUtc = UtcNowIso();
            WriteSchemaJson(targetDir, schema);
            return schema;
        }

        public static string SerializeSchema(JobSchema schema)
        {
            var settings = new DataContractJsonSerializerSettings
            {
                UseSimpleDictionaryFormat = true
            };
            var ser = new DataContractJsonSerializer(typeof(JobSchema), settings);
            using (var ms = new MemoryStream())
            {
                ser.WriteObject(ms, schema);
                return Encoding.UTF8.GetString(ms.ToArray());
            }
        }

        public static JobSchema DeserializeSchema(byte[] utf8Json)
        {
            if (utf8Json == null || utf8Json.Length == 0) return null;
            var settings = new DataContractJsonSerializerSettings
            {
                UseSimpleDictionaryFormat = true
            };
            var ser = new DataContractJsonSerializer(typeof(JobSchema), settings);
            using (var ms = new MemoryStream(utf8Json))
            {
                return ser.ReadObject(ms) as JobSchema;
            }
        }

        private static void WriteSchemaJson(string dir, JobSchema schema)
        {
            string json = SerializeSchema(schema);
            string tmpPath = Path.Combine(dir, "schema.json.tmp");
            string finalPath = Path.Combine(dir, "schema.json");
            File.WriteAllText(tmpPath, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            if (File.Exists(finalPath))
                File.Delete(finalPath);
            File.Move(tmpPath, finalPath);
        }

        private static void Normalize(JobSchema schema)
        {
            if (schema.DefaultCopies < 1) schema.DefaultCopies = 1;
            if (schema.OriginCorner < 1 || schema.OriginCorner > 9) schema.OriginCorner = 1;
            if (string.IsNullOrWhiteSpace(schema.PlotterMode)) schema.PlotterMode = "servo";
            if (schema.Tools == null) schema.Tools = new List<SchemaToolSummary>();
            if (schema.Settings == null) schema.Settings = new Dictionary<string, string>();
        }

        private static void RemoveExistingSourceFiles(string dir)
        {
            foreach (string existing in Directory.GetFiles(dir, "source.*"))
            {
                try { File.Delete(existing); } catch { /* ignore locked file */ }
            }
        }

        private static string NormalizeExtension(string ext)
        {
            if (string.IsNullOrWhiteSpace(ext)) return ".svg";
            string clean = ext.Trim();
            if (!clean.StartsWith(".", StringComparison.Ordinal))
                clean = "." + clean;
            foreach (char c in Path.GetInvalidFileNameChars())
                clean = clean.Replace(c.ToString(), "");
            return string.IsNullOrWhiteSpace(clean) || clean == "." ? ".svg" : clean.ToLowerInvariant();
        }

        private static int CountLines(string text)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            int count = 1;
            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] == '\n') count++;
            }
            return count;
        }

        private static string UtcNowIso()
        {
            return DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
        }

        private string GenerateNewId(string nameHint)
        {
            string slug = BuildSlug(nameHint);
            string stamp = DateTime.UtcNow.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);
            string shortGuid = Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture).Substring(0, 6);
            string candidate = string.IsNullOrEmpty(slug)
                ? ("schema-" + stamp + "-" + shortGuid)
                : (slug + "-" + shortGuid);
            return SanitizeId(candidate);
        }

        private static string BuildSlug(string input)
        {
            if (string.IsNullOrWhiteSpace(input)) return "";
            var sb = new StringBuilder();
            string lower = input.Trim().ToLowerInvariant()
                .Replace('ç', 'c').Replace('ğ', 'g').Replace('ı', 'i')
                .Replace('ö', 'o').Replace('ş', 's').Replace('ü', 'u');

            bool prevDash = false;
            foreach (char ch in lower)
            {
                if ((ch >= 'a' && ch <= 'z') || (ch >= '0' && ch <= '9'))
                {
                    sb.Append(ch);
                    prevDash = false;
                }
                else if (!prevDash && sb.Length > 0)
                {
                    sb.Append('-');
                    prevDash = true;
                }
                if (sb.Length >= 28) break;
            }

            return sb.ToString().Trim('-');
        }

        public static bool IsValidId(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return false;
            string trimmed = id.Trim();
            if (trimmed.Contains("..") || trimmed.Contains("/") || trimmed.Contains("\\") || trimmed.Contains(":"))
                return false;
            foreach (char ch in trimmed)
            {
                bool ok = (ch >= 'a' && ch <= 'z') ||
                          (ch >= 'A' && ch <= 'Z') ||
                          (ch >= '0' && ch <= '9') ||
                          ch == '-' || ch == '_';
                if (!ok) return false;
            }
            return trimmed.Length <= 80;
        }

        public static string SanitizeId(string id)
        {
            if (!IsValidId(id))
                throw new ArgumentException("Geçersiz şema kimliği: " + id, nameof(id));
            return id.Trim();
        }

        private string GetSchemaDirectory(string id, bool mustExist)
        {
            string safeId = SanitizeId(id);
            string root = RootFolder;
            string combined = Path.GetFullPath(Path.Combine(root, safeId));
            string rootWithSep = root.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal)
                ? root
                : root + Path.DirectorySeparatorChar;

            if (!combined.StartsWith(rootWithSep, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Şema yolu kök dizin dışına çıkamaz: " + id, nameof(id));

            if (mustExist && !Directory.Exists(combined))
                throw new DirectoryNotFoundException("Şema klasörü bulunamadı: " + safeId);

            return combined;
        }
    }
}
