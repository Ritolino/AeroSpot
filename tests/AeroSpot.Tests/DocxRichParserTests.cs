using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using AeroSpot.Core.Preview;
using AeroSpot.Worker.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AeroSpot.Tests
{
    [TestClass]
    public class DocxRichParserTests
    {
        private static string CreateRichSampleDocx(string filePath)
        {
            using var fs = new FileStream(filePath, FileMode.Create, FileAccess.ReadWrite);
            using var zip = new ZipArchive(fs, ZipArchiveMode.Create);

            void WriteEntry(string name, string xml)
            {
                var entry = zip.CreateEntry(name);
                using var sw = new StreamWriter(entry.Open(), Encoding.UTF8);
                sw.Write(xml);
            }

            WriteEntry("word/theme/theme1.xml", @"<?xml version=""1.0"" encoding=""UTF-8""?>
<a:theme xmlns:a=""http://schemas.openxmlformats.org/drawingml/2006/main"">
  <a:themeElements>
    <a:clrScheme name=""Office"">
      <a:dk1><a:srgbClr val=""111111""/></a:dk1>
      <a:lt1><a:srgbClr val=""FFFFFF""/></a:lt1>
      <a:accent1><a:srgbClr val=""0284C7""/></a:accent1>
    </a:clrScheme>
    <a:fontScheme name=""Office"">
      <a:majorFont><a:latin typeface=""Segoe UI""/></a:majorFont>
      <a:minorFont><a:latin typeface=""Georgia""/></a:minorFont>
    </a:fontScheme>
  </a:themeElements>
</a:theme>");

            WriteEntry("word/styles.xml", @"<?xml version=""1.0"" encoding=""UTF-8""?>
<w:styles xmlns:w=""http://schemas.openxmlformats.org/wordprocessingml/2006/main"">
  <w:docDefaults>
    <w:rPrDefault><w:rPr><w:rFonts w:asciiTheme=""minorHAnsi""/><w:sz w:val=""22""/></w:rPr></w:rPrDefault>
  </w:docDefaults>
  <w:style w:type=""paragraph"" w:styleId=""Heading1"">
    <w:pPr><w:spacing w:before=""240"" w:after=""120""/></w:pPr>
    <w:rPr><w:b/><w:sz w:val=""36""/><w:color w:val=""0284C7""/></w:rPr>
  </w:style>
</w:styles>");

            WriteEntry("word/numbering.xml", @"<?xml version=""1.0"" encoding=""UTF-8""?>
<w:numbering xmlns:w=""http://schemas.openxmlformats.org/wordprocessingml/2006/main"">
  <w:abstractNum w:abstractNumId=""1"">
    <w:lvl w:ilvl=""0""><w:start w:val=""1""/><w:numFmt w:val=""decimal""/><w:lvlText w:val=""%1.""/></w:lvl>
  </w:abstractNum>
  <w:num w:numId=""5""><w:abstractNumId w:val=""1""/></w:num>
</w:numbering>");

            WriteEntry("word/_rels/document.xml.rels", @"<?xml version=""1.0"" encoding=""UTF-8""?>
<Relationships xmlns=""http://schemas.openxmlformats.org/package/2006/relationships"">
  <Relationship Id=""rIdImg1"" Type=""http://schemas.openxmlformats.org/officeDocument/2006/relationships/image"" Target=""media/pixel.png""/>
</Relationships>");

            // 1x1 valid PNG
            byte[] pngBytes = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=");
            var pngEntry = zip.CreateEntry("word/media/pixel.png");
            using (var ps = pngEntry.Open())
            {
                ps.Write(pngBytes, 0, pngBytes.Length);
            }

            WriteEntry("word/header1.xml", @"<?xml version=""1.0"" encoding=""UTF-8""?>
<w:hdr xmlns:w=""http://schemas.openxmlformats.org/wordprocessingml/2006/main"">
  <w:p><w:r><w:t>AeroSpot Test Header</w:t></w:r></w:p>
</w:hdr>");

            WriteEntry("word/document.xml", @"<?xml version=""1.0"" encoding=""UTF-8""?>
<w:document xmlns:w=""http://schemas.openxmlformats.org/wordprocessingml/2006/main""
            xmlns:r=""http://schemas.openxmlformats.org/officeDocument/2006/relationships""
            xmlns:wp=""http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing""
            xmlns:a=""http://schemas.openxmlformats.org/drawingml/2006/main"">
  <w:body>
    <w:p>
      <w:pPr><w:pStyle w:val=""Heading1""/><w:jc w:val=""center""/></w:pPr>
      <w:r><w:t>Titolo Principale</w:t></w:r>
    </w:p>
    <w:p>
      <w:pPr><w:numPr><w:ilvl w:val=""0""/><w:numId w:val=""5""/></w:numPr></w:pPr>
      <w:r><w:rPr><w:b/><w:i/></w:rPr><w:t>Voce numerata in grassetto corsivo</w:t></w:r>
    </w:p>
    <w:tbl>
      <w:tblGrid><w:gridCol w:w=""4000""/><w:gridCol w:w=""4000""/></w:tblGrid>
      <w:tr>
        <w:trPr><w:tblHeader/></w:trPr>
        <w:tc><w:tcPr><w:gridSpan w:val=""2""/></w:tcPr><w:p><w:r><w:t>Intestazione unita</w:t></w:r></w:p></w:tc>
      </w:tr>
      <w:tr>
        <w:tc><w:p><w:r><w:t>Cella A</w:t></w:r></w:p></w:tc>
        <w:tc><w:p><w:r><w:drawing><wp:extent cx=""914400"" cy=""914400""/><a:blip r:embed=""rIdImg1""/></w:drawing></w:r></w:p></w:tc>
      </w:tr>
    </w:tbl>
    <w:p>
      <w:pPr><w:pageBreakBefore/></w:pPr>
      <w:r><w:t>Contenuto seconda pagina</w:t></w:r>
    </w:p>
    <w:sectPr>
      <w:pgSz w:w=""16838"" w:h=""11906"" w:orient=""landscape""/>
      <w:pgMar w:top=""1440"" w:right=""1440"" w:bottom=""1440"" w:left=""1440""/>
    </w:sectPr>
  </w:body>
</w:document>");

            return filePath;
        }

        [TestMethod]
        public void DocxRichParser_ParsesStylesThemeNumberingTablesImagesAndPageSettings()
        {
            string tempFile = Path.Combine(Path.GetTempPath(), $"aerospot_richdocx_{Guid.NewGuid():N}.docx");
            try
            {
                CreateRichSampleDocx(tempFile);

                var doc = DocxRichParser.Parse(tempFile);
                Assert.IsNotNull(doc);
                Assert.AreEqual("AeroSpot Test Header", doc.HeaderText);
                Assert.IsTrue(doc.PageSettings.IsLandscape);
                Assert.IsGreaterThan(doc.PageSettings.HeightDip, doc.PageSettings.WidthDip);
                Assert.IsGreaterThanOrEqualTo(4, doc.Blocks.Count);

                var heading = doc.Blocks[0] as DocxParagraph;
                Assert.IsNotNull(heading);
                Assert.AreEqual(DocxTextAlignment.Center, heading.Alignment);
                var hRun = heading.Inlines[0] as DocxRun;
                Assert.IsNotNull(hRun);
                Assert.IsTrue(hRun.Bold);
                Assert.AreEqual(18.0, hRun.FontSizePt);
                Assert.AreEqual("0284C7", hRun.ColorHex);

                var numbered = doc.Blocks[1] as DocxParagraph;
                Assert.IsNotNull(numbered);
                Assert.AreEqual("1.  ", numbered.ListPrefix);
                var nRun = numbered.Inlines[0] as DocxRun;
                Assert.IsNotNull(nRun);
                Assert.AreEqual("Georgia", nRun.FontFamily);
                Assert.IsTrue(nRun.Bold && nRun.Italic);

                var table = doc.Blocks[2] as DocxTable;
                Assert.IsNotNull(table);
                Assert.HasCount(2, table.Rows);
                Assert.IsTrue(table.Rows[0].IsHeader);
                Assert.AreEqual(2, table.Rows[0].Cells[0].GridSpan);
                var imgPara = table.Rows[1].Cells[1].Blocks[0] as DocxParagraph;
                Assert.IsNotNull(imgPara);
                Assert.IsTrue(imgPara.Inlines[0] is DocxImage img && img.ImageBytes.Length > 0);

                var secondPage = doc.Blocks[3] as DocxParagraph;
                Assert.IsNotNull(secondPage);
                Assert.IsTrue(secondPage.PageBreakBefore);
            }
            finally
            {
                try { if (File.Exists(tempFile)) File.Delete(tempFile); } catch { }
            }
        }

        [TestMethod]
        public void DocxPaginatedSession_RendersMultiPageBitmapsWithoutErrors()
        {
            string tempFile = Path.Combine(Path.GetTempPath(), $"aerospot_paginated_docx_{Guid.NewGuid():N}.docx");
            try
            {
                CreateRichSampleDocx(tempFile);
                var richDoc = DocxRichParser.Parse(tempFile);
                Assert.IsNotNull(richDoc);

                using var session = DocxPaginatedSession.Open(tempFile, richDoc, defaultScale: 1.0);
                Assert.IsNotNull(session);
                Assert.IsGreaterThanOrEqualTo(2, session.PageCount, "Il salto pagina esplicito deve produrre almeno 2 pagine.");
                Assert.IsLessThan(850.0, session.OriginalWidth, "OriginalWidth deve essere in punti 72 DPI (~842 per A4 landscape), coerente con PdfSession.");
                Assert.IsLessThan(610.0, session.OriginalHeight, "OriginalHeight deve essere in punti 72 DPI (~595 per A4 landscape), coerente con PdfSession.");

                var page0 = session.RenderPage(0, customScale: 1.0);
                var page1 = session.RenderPage(1, customScale: 1.0);
                Assert.IsNotNull(page0);
                Assert.IsNotNull(page1);
                Assert.IsTrue(page0.IsFrozen);
                Assert.IsTrue(page1.IsFrozen);
                Assert.IsGreaterThan(200, page0.PixelWidth);
                Assert.IsGreaterThan(200, page0.PixelHeight);
            }
            finally
            {
                try { if (File.Exists(tempFile)) File.Delete(tempFile); } catch { }
            }
        }

        [TestMethod]
        public void DocxRichParser_ReturnsNullOnCorruptedFile()
        {
            string tempFile = Path.Combine(Path.GetTempPath(), $"aerospot_bad_docx_{Guid.NewGuid():N}.docx");
            try
            {
                File.WriteAllText(tempFile, "not a zip archive");
                Assert.IsNull(DocxRichParser.Parse(tempFile));
            }
            finally
            {
                try { if (File.Exists(tempFile)) File.Delete(tempFile); } catch { }
            }
        }
    }
}
