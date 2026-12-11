using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using UglyToad.PdfPig;

namespace Collaudo.Mcp
{
    /// <summary>
    /// Lettura dei file salvati/esportati dall'app, limitata alle cartelle configurate con --files.
    /// Serve all'agente per verificare che salvataggi ed export contengano i dati giusti.
    /// </summary>
    internal sealed class FileTools
    {
        private static readonly string[] BinaryExt = { ".xls", ".xlsb", ".doc", ".docx", ".zip", ".mdb", ".accdb", ".png", ".jpg" };
        private readonly List<string> _roots;

        public FileTools(IEnumerable<string> roots)
        {
            _roots = roots.Where(r => !string.IsNullOrWhiteSpace(r))
                          .Select(r => Path.GetFullPath(r).TrimEnd('\\') + "\\")
                          .ToList();
            foreach (var r in _roots) Directory.CreateDirectory(r);
        }

        public string List(string folder)
        {
            var dir = Check(string.IsNullOrEmpty(folder) ? _roots.FirstOrDefault() : folder);
            if (!Directory.Exists(dir)) return $"La cartella {dir} non esiste.";

            var files = new DirectoryInfo(dir).GetFiles("*", SearchOption.AllDirectories)
                .OrderByDescending(f => f.LastWriteTime).Take(200).ToList();
            if (files.Count == 0) return $"Nessun file in {dir}.";

            var sb = new StringBuilder($"{files.Count} file in {dir} (dal più recente):\n");
            foreach (var f in files)
                sb.AppendLine($"{f.FullName.Substring(dir.Length)}  {f.Length:N0} byte  modificato {f.LastWriteTime:yyyy-MM-dd HH:mm:ss}");
            return sb.ToString();
        }

        public string Read(string path, int maxLines)
        {
            if (string.IsNullOrEmpty(path)) throw new ArgumentException("Manca 'path'.");
            var full = Check(Path.IsPathRooted(path) ? path : Path.Combine(_roots.FirstOrDefault() ?? "", path));
            if (!File.Exists(full)) return $"Il file {full} non esiste.";

            var info = new FileInfo(full);
            var head = $"File: {full}\nDimensione: {info.Length:N0} byte - modificato {info.LastWriteTime:yyyy-MM-dd HH:mm:ss}\n";
            var ext = info.Extension.ToLowerInvariant();

            if (ext == ".xlsx" || ext == ".xlsm") return head + ReadXlsx(full, maxLines);
            if (ext == ".pdf") return head + ReadPdf(full, maxLines);
            if (BinaryExt.Contains(ext))
                return head + $"Formato {ext} non leggibile direttamente: verifica il contenuto riaprendo il file nell'app.";
            return head + ReadText(full, maxLines);
        }

        // ------------------------------------------------------------ testo (CSV, TXT, XML, JSON...)

        private static string ReadText(string path, int maxLines)
        {
            var bytes = File.ReadAllBytes(path);
            string encName;
            string text;

            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            { encName = "UTF-8 con BOM"; text = Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3); }
            else if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
            { encName = "UTF-16 LE con BOM"; text = Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2); }
            else if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
            { encName = "UTF-16 BE con BOM"; text = Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2); }
            else if (bytes.All(b => b < 0x80))
            { encName = "ASCII puro (nessun carattere accentato)"; text = Encoding.ASCII.GetString(bytes); }
            else
            {
                try { text = new UTF8Encoding(false, true).GetString(bytes); encName = "UTF-8 senza BOM"; }
                catch (DecoderFallbackException) { text = Encoding.GetEncoding(1252).GetString(bytes); encName = "ANSI Windows-1252 (non UTF-8)"; }
            }

            int crlf = 0, lf = 0;
            for (int i = 0; i < text.Length; i++)
                if (text[i] == '\n') { if (i > 0 && text[i - 1] == '\r') crlf++; else lf++; }

            var lines = text.Split('\n').Select(l => l.TrimEnd('\r')).ToList();
            if (lines.Count > 0 && lines[lines.Count - 1].Length == 0) lines.RemoveAt(lines.Count - 1);

            var first = lines.FirstOrDefault() ?? "";
            var seps = new[] { ';', ',', '\t', '|' }
                .Select(c => new { c, n = first.Count(x => x == c) })
                .Where(s => s.n > 0).OrderByDescending(s => s.n).ToList();
            var sep = seps.Count == 0 ? "nessuno evidente"
                : string.Join(", ", seps.Select(s => (s.c == '\t' ? "TAB" : "'" + s.c + "'") + $" ×{s.n}"));

            var sb = new StringBuilder();
            sb.AppendLine($"Codifica: {encName}");
            sb.AppendLine($"Fine riga: {(crlf > 0 && lf == 0 ? "CRLF (Windows)" : lf > 0 && crlf == 0 ? "LF (Unix)" : crlf + lf == 0 ? "una sola riga" : $"MISTI ({crlf} CRLF, {lf} LF)")}");
            sb.AppendLine($"Righe: {lines.Count} - separatori nella prima riga: {sep}");
            sb.AppendLine($"--- prime {Math.Min(maxLines, lines.Count)} righe ---");
            for (int i = 0; i < lines.Count && i < maxLines; i++)
            {
                var l = lines[i].Replace("\t", "→");
                sb.AppendLine($"{i + 1,5}: {(l.Length > 500 ? l.Substring(0, 500) + "…" : l)}");
            }
            return sb.ToString();
        }

        // ------------------------------------------------------------ Excel .xlsx (Open XML, senza librerie esterne)

        private static readonly XNamespace Ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        private static readonly XNamespace RelNs = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        private static readonly XNamespace PkgNs = "http://schemas.openxmlformats.org/package/2006/relationships";

        // Formati numerici predefiniti di Excel più comuni (gli id 14-22 e 45-47 sono date/ore).
        private static readonly Dictionary<int, string> BuiltinFormats = new Dictionary<int, string>
        {
            [1] = "0", [2] = "0.00", [3] = "#,##0", [4] = "#,##0.00", [9] = "0%", [10] = "0.00%",
            [11] = "0.00E+00", [12] = "# ?/?", [14] = "data", [15] = "d-mmm-yy", [16] = "d-mmm", [17] = "mmm-yy",
            [18] = "h:mm AM/PM", [19] = "h:mm:ss AM/PM", [20] = "h:mm", [21] = "h:mm:ss", [22] = "data e ora",
            [37] = "#,##0 ;(#,##0)", [38] = "#,##0 ;[Red](#,##0)", [39] = "#,##0.00;(#,##0.00)",
            [40] = "#,##0.00;[Red](#,##0.00)", [45] = "mm:ss", [46] = "[h]:mm:ss", [47] = "mmss.0", [49] = "@ (testo)"
        };

        private sealed class XlsxStyles
        {
            public readonly List<int> CellFormatIds = new List<int>();
            public readonly Dictionary<int, string> Custom = new Dictionary<int, string>();
        }

        private static string ReadXlsx(string path, int maxRows)
        {
            var sb = new StringBuilder();
            sb.AppendLine("Legenda: testi tra virgolette; numeri come salvati nel file (punto decimale) con il formato " +
                          "di visualizzazione tra [ ]; date convertite in gg/mm/aaaa; formule tra ( ).");

            // FileShare.ReadWrite: il file può essere ancora aperto nell'app.
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var zip = new ZipArchive(fs, ZipArchiveMode.Read))
            {
                var shared = new List<string>();
                var ss = Load(zip, "xl/sharedStrings.xml");
                if (ss != null)
                    shared = ss.Root.Elements(Ns + "si")
                        .Select(si => string.Concat(si.Descendants(Ns + "t").Select(t => t.Value))).ToList();

                var styles = LoadStyles(zip);

                var wb = Load(zip, "xl/workbook.xml") ?? throw new InvalidDataException("workbook.xml mancante: non è un xlsx valido.");
                var rels = Load(zip, "xl/_rels/workbook.xml.rels");
                var relMap = rels?.Root.Elements(PkgNs + "Relationship")
                    .ToDictionary(r => (string)r.Attribute("Id"), r => (string)r.Attribute("Target"))
                    ?? new Dictionary<string, string>();

                foreach (var sheet in wb.Root.Element(Ns + "sheets").Elements(Ns + "sheet"))
                {
                    var name = (string)sheet.Attribute("name");
                    var state = (string)sheet.Attribute("state");
                    relMap.TryGetValue((string)sheet.Attribute(RelNs + "id") ?? "", out var target);
                    sb.AppendLine($"--- Foglio \"{name}\"{(state == "hidden" || state == "veryHidden" ? " (NASCOSTO)" : "")} ---");
                    if (target == null) { sb.AppendLine("(foglio non trovato nel pacchetto)"); continue; }

                    var entry = target.StartsWith("/") ? target.TrimStart('/') : "xl/" + target;
                    var doc = Load(zip, entry);
                    if (doc == null) { sb.AppendLine("(foglio vuoto o non leggibile)"); continue; }

                    var merged = doc.Descendants(Ns + "mergeCell").Select(m => (string)m.Attribute("ref")).ToList();
                    if (merged.Count > 0) sb.AppendLine("Celle unite: " + string.Join(", ", merged.Take(20)));

                    var rows = doc.Descendants(Ns + "row").ToList();
                    sb.AppendLine($"{rows.Count} righe con dati, mostrate {Math.Min(rows.Count, maxRows)}.");
                    foreach (var row in rows.Take(maxRows))
                    {
                        var cells = row.Elements(Ns + "c")
                            .Select(c => (string)c.Attribute("r") + "=" + CellValue(c, shared, styles));
                        sb.AppendLine(string.Join(" | ", cells));
                    }
                }
            }
            return sb.ToString();
        }

        private static XlsxStyles LoadStyles(ZipArchive zip)
        {
            var st = new XlsxStyles();
            var doc = Load(zip, "xl/styles.xml");
            if (doc == null) return st;

            foreach (var nf in doc.Root.Element(Ns + "numFmts")?.Elements(Ns + "numFmt") ?? Enumerable.Empty<XElement>())
                st.Custom[(int)nf.Attribute("numFmtId")] = (string)nf.Attribute("formatCode");

            foreach (var xf in doc.Root.Element(Ns + "cellXfs")?.Elements(Ns + "xf") ?? Enumerable.Empty<XElement>())
                st.CellFormatIds.Add((int?)xf.Attribute("numFmtId") ?? 0);

            return st;
        }

        private static string CellValue(XElement c, List<string> shared, XlsxStyles styles)
        {
            var t = (string)c.Attribute("t");
            var v = (string)c.Element(Ns + "v");
            var f = c.Element(Ns + "f");
            string value;

            switch (t)
            {
                case "s":
                    value = int.TryParse(v, out var i) && i >= 0 && i < shared.Count ? Quote(shared[i]) : "?";
                    break;
                case "inlineStr":
                    value = Quote(string.Concat(c.Descendants(Ns + "t").Select(x => x.Value)));
                    break;
                case "str":
                    value = Quote(v ?? "");
                    break;
                case "b":
                    value = v == "1" ? "VERO" : "FALSO";
                    break;
                case "e":
                    value = "ERRORE " + v;
                    break;
                default:
                    value = v == null ? "(vuota)" : FormatNumber(v, (int?)c.Attribute("s") ?? 0, styles);
                    break;
            }
            if (f != null && f.Value.Length > 0) value += $" (formula: ={f.Value})";
            return value;
        }

        private static string FormatNumber(string raw, int styleIndex, XlsxStyles styles)
        {
            int fmtId = styleIndex >= 0 && styleIndex < styles.CellFormatIds.Count ? styles.CellFormatIds[styleIndex] : 0;
            if (fmtId == 0) return raw;

            styles.Custom.TryGetValue(fmtId, out var code);
            if (code == null) BuiltinFormats.TryGetValue(fmtId, out code);

            bool isDate = (fmtId >= 14 && fmtId <= 22) || (fmtId >= 45 && fmtId <= 47) || LooksLikeDate(code);
            if (isDate && double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var serial))
            {
                try
                {
                    var d = DateTime.FromOADate(serial);
                    var shown = d.TimeOfDay == TimeSpan.Zero ? d.ToString("dd/MM/yyyy") : d.ToString("dd/MM/yyyy HH:mm:ss");
                    return $"{raw} (data: {shown}) [{code ?? "fmt " + fmtId}]";
                }
                catch (ArgumentException) { /* seriale fuori intervallo: lo mostro grezzo */ }
            }
            return $"{raw} [{code ?? "fmt " + fmtId}]";
        }

        private static bool LooksLikeDate(string code)
        {
            if (string.IsNullOrEmpty(code) || code.Equals("General", StringComparison.OrdinalIgnoreCase)) return false;
            // Toglie testi tra virgolette, sezioni [colore]/[valuta] e caratteri con escape.
            var clean = Regex.Replace(code, "\"[^\"]*\"|\\[[^\\]]*\\]|\\\\.", "");
            return Regex.IsMatch(clean, "[dmyhsDMYHS]") && !clean.Contains("0") && !clean.Contains("#");
        }

        private static string Quote(string s)
        {
            s = s.Replace("\r", "\\r").Replace("\n", "\\n");
            if (s.Length > 200) s = s.Substring(0, 200) + "…";
            return "\"" + s + "\"";
        }

        private static XDocument Load(ZipArchive zip, string entryName)
        {
            var e = zip.GetEntry(entryName);
            if (e == null) return null;
            using (var s = e.Open()) return XDocument.Load(s);
        }

        // ------------------------------------------------------------ PDF (testo, con UglyToad.PdfPig)

        private static string ReadPdf(string path, int maxLines)
        {
            var sb = new StringBuilder();
            using (var doc = PdfDocument.Open(path))
            {
                sb.AppendLine($"Pagine: {doc.NumberOfPages}");
                var info = doc.Information;
                if (!string.IsNullOrEmpty(info.Title)) sb.AppendLine("Titolo: " + info.Title);
                if (!string.IsNullOrEmpty(info.Producer)) sb.AppendLine("Prodotto con: " + info.Producer);

                int lines = 0;
                foreach (var page in doc.GetPages())
                {
                    sb.AppendLine($"--- Pagina {page.Number} ({page.Width:0}×{page.Height:0} pt" +
                                  $"{(page.Width > page.Height ? ", orizzontale" : ", verticale")}) ---");

                    var text = TestoPerRighe(page);
                    if (string.IsNullOrWhiteSpace(text))
                    {
                        sb.AppendLine("(nessun testo estraibile: pagina vuota o solo immagine)");
                        continue;
                    }
                    foreach (var l in text.Split('\n'))
                    {
                        if (lines++ >= maxLines)
                        {
                            sb.AppendLine($"… troncato a {maxLines} righe: richiama read_file con max_lines più alto.");
                            return sb.ToString();
                        }
                        sb.AppendLine(l.TrimEnd('\r'));
                    }
                }
            }
            sb.AppendLine("Per controllare l'aspetto (colonne tagliate, impaginazione, intestazioni) apri il PDF anche con lo strumento Read.");
            return sb.ToString();
        }

        /// <summary>Ricostruisce le righe della pagina: parole raggruppate per altezza, ordinate da sinistra a destra.</summary>
        private static string TestoPerRighe(UglyToad.PdfPig.Content.Page page)
        {
            // In PDF l'asse Y va dal basso verso l'alto: si parte dalle parole più in alto.
            // Una parola appartiene alla riga corrente se la sua base dista al massimo 3 punti dalla prima parola della riga.
            const double tolleranza = 3.0;
            var righe = new List<List<UglyToad.PdfPig.Content.Word>>();
            foreach (var w in page.GetWords().OrderByDescending(x => x.BoundingBox.Bottom))
            {
                var ultima = righe.Count > 0 ? righe[righe.Count - 1] : null;
                if (ultima != null && Math.Abs(ultima[0].BoundingBox.Bottom - w.BoundingBox.Bottom) <= tolleranza) ultima.Add(w);
                else righe.Add(new List<UglyToad.PdfPig.Content.Word> { w });
            }
            return string.Join("\n", righe.Select(r => string.Join(" ", r.OrderBy(x => x.BoundingBox.Left).Select(x => x.Text))));
        }

        // ------------------------------------------------------------ sicurezza

        private string Check(string path)
        {
            if (_roots.Count == 0)
                throw new InvalidOperationException("Nessuna cartella file configurata: avvia il server con --files <cartella>.");
            var full = Path.GetFullPath(path);
            var withSlash = full.TrimEnd('\\') + "\\";
            if (!_roots.Any(r => withSlash.StartsWith(r, StringComparison.OrdinalIgnoreCase)))
                throw new UnauthorizedAccessException("Puoi leggere solo in: " + string.Join(", ", _roots));
            return full;
        }
    }
}
