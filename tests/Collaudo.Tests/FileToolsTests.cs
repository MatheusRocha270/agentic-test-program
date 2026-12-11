using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using Collaudo.Mcp;
using NUnit.Framework;

namespace Collaudo.Tests
{
    [TestFixture]
    public class FileToolsTests
    {
        private string _dir;
        private FileTools _tools;

        [SetUp]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "collaudo-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
            _tools = new FileTools(new[] { _dir });
        }

        [TearDown]
        public void TearDown()
        {
            try { Directory.Delete(_dir, true); } catch { /* file ancora aperto: pazienza */ }
        }

        [Test]
        public void Csv_Utf8ConBom_RiconosciutoConSeparatore()
        {
            var percorso = Path.Combine(_dir, "clienti.csv");
            File.WriteAllText(percorso, "Codice;Nome\r\n001;Società Sant'Antonio\r\n", new UTF8Encoding(true));

            var r = _tools.Read(percorso, 10);

            Assert.That(r, Does.Contain("UTF-8 con BOM"));
            Assert.That(r, Does.Contain("CRLF"));
            Assert.That(r, Does.Contain("';' ×1"));
            Assert.That(r, Does.Contain("Società Sant'Antonio"));
        }

        [Test]
        public void Csv_Ansi_SegnalatoComeNonUtf8()
        {
            var percorso = Path.Combine(_dir, "ansi.csv");
            File.WriteAllBytes(percorso, Encoding.GetEncoding(1252).GetBytes("Città;Perché\n"));

            Assert.That(_tools.Read(percorso, 10), Does.Contain("ANSI Windows-1252"));
        }

        [Test]
        public void Lettura_FuoriDallaCartella_Rifiutata()
        {
            var fuori = Path.Combine(Path.GetTempPath(), "fuori-" + Guid.NewGuid().ToString("N") + ".txt");
            File.WriteAllText(fuori, "segreto");
            try
            {
                Assert.Throws<UnauthorizedAccessException>(() => _tools.Read(fuori, 10));
            }
            finally { File.Delete(fuori); }
        }

        [Test]
        public void Xlsx_DistingueTestiNumeriEDate()
        {
            var percorso = Path.Combine(_dir, "fatture.xlsx");
            CreaXlsx(percorso);

            var r = _tools.Read(percorso, 10);

            Assert.That(r, Does.Contain("Foglio \"Fatture\""));
            Assert.That(r, Does.Contain("A1=\"Cliente\""));          // testo condiviso
            Assert.That(r, Does.Contain("B1=\"00184\""));            // testo inline (CAP corretto)
            Assert.That(r, Does.Contain("C1=184"));                  // numero (CAP che ha perso lo zero)
            Assert.That(r, Does.Contain("(data: 15/03/2023)"));      // data con formato 14
            Assert.That(r, Does.Contain("(formula: =C1*2)"));
        }

        [Test]
        public void Elenco_MostraIFile()
        {
            File.WriteAllText(Path.Combine(_dir, "a.txt"), "x");
            Assert.That(_tools.List(null), Does.Contain("a.txt"));
        }

        private static void CreaXlsx(string percorso)
        {
            using (var zip = ZipFile.Open(percorso, ZipArchiveMode.Create))
            {
                Voce(zip, "xl/workbook.xml",
                    "<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\">" +
                    "<sheets><sheet name=\"Fatture\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>");
                Voce(zip, "xl/_rels/workbook.xml.rels",
                    "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                    "<Relationship Id=\"rId1\" Type=\"worksheet\" Target=\"worksheets/sheet1.xml\"/></Relationships>");
                Voce(zip, "xl/sharedStrings.xml",
                    "<sst xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><si><t>Cliente</t></si></sst>");
                Voce(zip, "xl/styles.xml",
                    "<styleSheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">" +
                    "<cellXfs><xf numFmtId=\"0\"/><xf numFmtId=\"14\"/></cellXfs></styleSheet>");
                Voce(zip, "xl/worksheets/sheet1.xml",
                    "<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData>" +
                    "<row r=\"1\">" +
                    "<c r=\"A1\" t=\"s\"><v>0</v></c>" +
                    "<c r=\"B1\" t=\"inlineStr\"><is><t>00184</t></is></c>" +
                    "<c r=\"C1\"><v>184</v></c>" +
                    "<c r=\"D1\" s=\"1\"><v>45000</v></c>" +
                    "<c r=\"E1\"><f>C1*2</f><v>368</v></c>" +
                    "</row></sheetData></worksheet>");
            }
        }

        private static void Voce(ZipArchive zip, string nome, string xml)
        {
            using (var w = new StreamWriter(zip.CreateEntry(nome).Open(), new UTF8Encoding(false))) w.Write(xml);
        }
    }

    [TestFixture]
    public class KeyParserTests
    {
        [TestCase("CTRL", 0x11)]
        [TestCase("invio", 0x0D)]
        [TestCase("F5", 0x74)]
        [TestCase("s", 0x53)]
        [TestCase("7", 0x37)]
        public void Tasti_Riconosciuti(string tasto, int vk) =>
            Assert.That((int)KeyParser.Parse(tasto), Is.EqualTo(vk));

        [Test]
        public void Tasto_Sconosciuto_Errore() =>
            Assert.Throws<ArgumentException>(() => KeyParser.Parse("TASTOINESISTENTE"));
    }
}
