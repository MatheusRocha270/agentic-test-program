using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Printing;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security;
using System.Text;

namespace DemoGestionale
{
    /// <summary>
    /// Export di Demo Gestionale. Contiene bug inseriti apposta (elenco in src/DemoGestionale/BUG-NOTI.md, che non va mai copiato nella VM):
    /// sono quelli tipici dei gestionali veri e servono a vedere se l'agente li trova.
    /// </summary>
    internal static class Esportazioni
    {
        private static readonly CultureInfo It = CultureInfo.GetCultureInfo("it-IT");

        // ------------------------------------------------------------------ CSV clienti

        public static void ClientiCsv(Archivio a, string percorso)
        {
            var sb = new StringBuilder();
            sb.AppendLine("Codice;Ragione sociale;CAP;Partita IVA;Email");
            foreach (var c in a.Clienti)
                // BUG VOLUTO: nessuna virgolettatura, un ';' nel nome sposta le colonne.
                sb.AppendLine(string.Join(";", c.Codice, c.RagioneSociale, c.Cap, c.PartitaIva, c.Email));

            // BUG VOLUTO: codifica ANSI di sistema invece di UTF-8 (accenti corrotti altrove).
            File.WriteAllText(percorso, sb.ToString(), Encoding.Default);
        }

        // ------------------------------------------------------------------ Excel fatture (xlsx minimale)

        public static void FattureXlsx(Archivio a, string percorso)
        {
            var righe = new List<string[]>();
            var tipi = new List<char[]>(); // n = numero, s = testo

            righe.Add(new[] { "Numero", "Data", "Cliente", "CAP", "Imponibile", "IVA %", "IVA", "Totale" });
            tipi.Add(Enumerable.Repeat('s', 8).ToArray());

            foreach (var f in a.Fatture.OrderBy(x => x.Numero))
            {
                var c = a.TrovaCliente(f.CodiceCliente);
                righe.Add(new[]
                {
                    f.Numero.ToString(CultureInfo.InvariantCulture),
                    f.Data.ToString("dd/MM/yyyy"),
                    c?.RagioneSociale ?? "",
                    c?.Cap ?? "",
                    f.Imponibile.ToString("N2", It),
                    f.AliquotaIva.ToString(CultureInfo.InvariantCulture),
                    f.Iva.ToString(CultureInfo.InvariantCulture),
                    f.Totale.ToString(CultureInfo.InvariantCulture)
                });
                // BUG VOLUTI: CAP salvato come numero (perde gli zeri iniziali),
                // imponibile salvato come testo (non si può sommare in Excel).
                tipi.Add(new[] { 'n', 's', 's', 'n', 's', 'n', 'n', 'n' });
            }

            // BUG VOLUTO: il totale salta l'ultima fattura.
            var totale = a.Fatture.OrderBy(x => x.Numero).Take(Math.Max(0, a.Fatture.Count - 1)).Sum(x => x.Totale);
            righe.Add(new[] { "", "", "TOTALE", "", "", "", "", totale.ToString(CultureInfo.InvariantCulture) });
            tipi.Add(new[] { 's', 's', 's', 's', 's', 's', 's', 'n' });

            ScriviXlsx(percorso, "Fatture", righe, tipi);
        }

        private static void ScriviXlsx(string percorso, string foglio, List<string[]> righe, List<char[]> tipi)
        {
            if (File.Exists(percorso)) File.Delete(percorso);
            using (var zip = ZipFile.Open(percorso, ZipArchiveMode.Create))
            {
                Voce(zip, "[Content_Types].xml",
                    "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">" +
                    "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>" +
                    "<Default Extension=\"xml\" ContentType=\"application/xml\"/>" +
                    "<Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/>" +
                    "<Override PartName=\"/xl/worksheets/sheet1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>" +
                    "</Types>");
                Voce(zip, "_rels/.rels",
                    "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                    "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"xl/workbook.xml\"/>" +
                    "</Relationships>");
                Voce(zip, "xl/workbook.xml",
                    "<?xml version=\"1.0\" encoding=\"UTF-8\"?><workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" " +
                    "xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><sheets>" +
                    $"<sheet name=\"{SecurityElement.Escape(foglio)}\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>");
                Voce(zip, "xl/_rels/workbook.xml.rels",
                    "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                    "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet1.xml\"/>" +
                    "</Relationships>");

                var sb = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\"?><worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData>");
                for (int r = 0; r < righe.Count; r++)
                {
                    sb.Append($"<row r=\"{r + 1}\">");
                    for (int c = 0; c < righe[r].Length; c++)
                    {
                        var val = righe[r][c];
                        if (string.IsNullOrEmpty(val)) continue;
                        var rif = (char)('A' + c) + (r + 1).ToString(CultureInfo.InvariantCulture);
                        if (tipi[r][c] == 'n' && decimal.TryParse(val, NumberStyles.Number, CultureInfo.InvariantCulture, out var d))
                            sb.Append($"<c r=\"{rif}\"><v>{d.ToString(CultureInfo.InvariantCulture)}</v></c>");
                        else
                            sb.Append($"<c r=\"{rif}\" t=\"inlineStr\"><is><t>{SecurityElement.Escape(val)}</t></is></c>");
                    }
                    sb.Append("</row>");
                }
                sb.Append("</sheetData></worksheet>");
                Voce(zip, "xl/worksheets/sheet1.xml", sb.ToString());
            }
        }

        private static void Voce(ZipArchive zip, string nome, string xml)
        {
            using (var w = new StreamWriter(zip.CreateEntry(nome).Open(), new UTF8Encoding(false)))
                w.Write(xml);
        }

        // ------------------------------------------------------------------ PDF fatture (stampante "Microsoft Print to PDF")

        public static void FatturePdf(Archivio a, string percorso)
        {
            const string stampante = "Microsoft Print to PDF";
            if (!PrinterSettings.InstalledPrinters.Cast<string>().Contains(stampante))
                throw new InvalidOperationException("Stampante \"Microsoft Print to PDF\" non installata.");

            var fatture = a.Fatture.OrderBy(x => x.Numero).ToList();
            using (var doc = new PrintDocument())
            using (var titolo = new Font("Segoe UI", 14, FontStyle.Bold))
            using (var testo = new Font("Segoe UI", 10))
            {
                doc.PrinterSettings.PrinterName = stampante;
                doc.PrinterSettings.PrintToFile = true;
                doc.PrinterSettings.PrintFileName = percorso;
                doc.PrintController = new StandardPrintController(); // niente finestra di avanzamento
                doc.DocumentName = "Elenco fatture";

                doc.PrintPage += (s, e) =>
                {
                    var g = e.Graphics;
                    float x = e.MarginBounds.Left, y = e.MarginBounds.Top;
                    g.DrawString("Demo Gestionale - Elenco fatture", titolo, Brushes.Black, x, y);
                    y += 40;

                    // Colonne a posizione fissa. BUG VOLUTO: i nomi lunghi escono dalla colonna e si sovrappongono.
                    float[] col = { 0, 60, 160, 330, 430, 490, 570 };
                    string[] intest = { "N.", "Data", "Cliente", "Imponibile", "IVA %", "IVA", "Totale" };
                    for (int i = 0; i < intest.Length; i++) g.DrawString(intest[i], testo, Brushes.Black, x + col[i], y);
                    y += 24;

                    foreach (var f in fatture)
                    {
                        var c = a.TrovaCliente(f.CodiceCliente);
                        string[] v =
                        {
                            f.Numero.ToString(), f.Data.ToString("dd/MM/yyyy"), c?.RagioneSociale ?? "",
                            f.Imponibile.ToString("N2", It), f.AliquotaIva + "%", f.Iva.ToString("N2", It), f.Totale.ToString("N2", It)
                        };
                        for (int i = 0; i < v.Length; i++) g.DrawString(v[i], testo, Brushes.Black, x + col[i], y);
                        y += 20;
                        // BUG VOLUTO: nessun salto pagina, le fatture oltre il fondo pagina vanno perse.
                    }
                    y += 10;
                    g.DrawString("Totale: " + fatture.Sum(f => f.Totale).ToString("N2", It) + " €", titolo, Brushes.Black, x + col[4], y);
                    e.HasMorePages = false;
                };
                doc.Print();
            }
        }
    }
}
