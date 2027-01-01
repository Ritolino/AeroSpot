using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading.Tasks;
using AeroSpot.Core.Preview;
using AeroSpot.Worker.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AeroSpot.Tests
{
    [TestClass]
    public class PptxRichParserTests
    {
        private static string CreateSamplePptx(string filePath)
        {
            using var fs = new FileStream(filePath, FileMode.Create, FileAccess.ReadWrite);
            using var zip = new ZipArchive(fs, ZipArchiveMode.Create);

            void WriteEntry(string name, string xml)
            {
                var entry = zip.CreateEntry(name);
                using var sw = new StreamWriter(entry.Open(), Encoding.UTF8);
                sw.Write(xml);
            }

            WriteEntry("ppt/theme/theme1.xml", @"<?xml version=""1.0"" encoding=""UTF-8""?>
<a:theme xmlns:a=""http://schemas.openxmlformats.org/drawingml/2006/main"">
  <a:themeElements>
    <a:clrScheme name=""Office"">
      <a:dk1><a:srgbClr val=""111111""/></a:dk1>
      <a:lt1><a:srgbClr val=""FFFFFF""/></a:lt1>
      <a:accent1><a:srgbClr val=""0284C7""/></a:accent1>
    </a:clrScheme>
    <a:fontScheme name=""Office"">
      <a:majorFont><a:latin typeface=""Segoe UI""/></a:majorFont>
      <a:minorFont><a:latin typeface=""Calibri""/></a:minorFont>
    </a:fontScheme>
  </a:themeElements>
</a:theme>");

            WriteEntry("ppt/presentation.xml", @"<?xml version=""1.0"" encoding=""UTF-8""?>
<p:presentation xmlns:p=""http://schemas.openxmlformats.org/presentationml/2006/main""
                xmlns:r=""http://schemas.openxmlformats.org/officeDocument/2006/relationships"">
  <p:sldIdLst>
    <p:sldId id=""256"" r:id=""rId1""/>
    <p:sldId id=""257"" r:id=""rId2""/>
  </p:sldIdLst>
  <p:sldSz cx=""12192000"" cy=""6858000""/>
</p:presentation>");

            WriteEntry("ppt/_rels/presentation.xml.rels", @"<?xml version=""1.0"" encoding=""UTF-8""?>
<Relationships xmlns=""http://schemas.openxmlformats.org/package/2006/relationships"">
  <Relationship Id=""rId1"" Type=""http://schemas.openxmlformats.org/officeDocument/2006/relationships/slide"" Target=""slides/slide1.xml""/>
  <Relationship Id=""rId2"" Type=""http://schemas.openxmlformats.org/officeDocument/2006/relationships/slide"" Target=""slides/slide2.xml""/>
</Relationships>");

            byte[] pngBytes = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=");
            var pngEntry = zip.CreateEntry("ppt/media/logo.png");
            using (var ps = pngEntry.Open())
            {
                ps.Write(pngBytes, 0, pngBytes.Length);
            }

            WriteEntry("ppt/slides/_rels/slide1.xml.rels", @"<?xml version=""1.0"" encoding=""UTF-8""?>
<Relationships xmlns=""http://schemas.openxmlformats.org/package/2006/relationships"">
  <Relationship Id=""rIdImg"" Type=""http://schemas.openxmlformats.org/officeDocument/2006/relationships/image"" Target=""../media/logo.png""/>
</Relationships>");

            WriteEntry("ppt/slides/slide1.xml", @"<?xml version=""1.0"" encoding=""UTF-8""?>
<p:sld xmlns:p=""http://schemas.openxmlformats.org/presentationml/2006/main""
       xmlns:a=""http://schemas.openxmlformats.org/drawingml/2006/main""
       xmlns:r=""http://schemas.openxmlformats.org/officeDocument/2006/relationships"">
  <p:cSld>
    <p:bg><p:bgPr><a:solidFill><a:srgbClr val=""0F172A""/></a:solidFill></p:bgPr></p:bg>
    <p:spTree>
      <p:sp>
        <p:nvSpPr><p:cNvPr id=""1"" name=""Title""/><p:cNvSpPr/><p:nvPr><p:ph type=""title""/></p:nvPr></p:nvSpPr>
        <p:spPr>
          <a:xfrm><a:off x=""914400"" y=""914400""/><a:ext cx=""10363200"" cy=""1371600""/></a:xfrm>
          <a:prstGeom prst=""roundRect""/>
          <a:solidFill><a:schemeClr val=""accent1""/></a:solidFill>
        </p:spPr>
        <p:txBody>
          <a:bodyPr anchor=""ctr""/>
          <a:p><a:pPr algn=""ctr""/><a:r><a:rPr sz=""3600"" b=""1""/><a:t>AeroSpot Deck</a:t></a:r></a:p>
        </p:txBody>
      </p:sp>
      <p:pic>
        <p:nvPicPr><p:cNvPr id=""2"" name=""Logo""/><p:cNvPicPr/><p:nvPr/></p:nvPicPr>
        <p:blipFill><a:blip r:embed=""rIdImg""/></p:blipFill>
        <p:spPr><a:xfrm><a:off x=""914400"" y=""2743200""/><a:ext cx=""914400"" cy=""914400""/></a:xfrm></p:spPr>
      </p:pic>
    </p:spTree>
  </p:cSld>
</p:sld>");

            WriteEntry("ppt/slides/slide2.xml", @"<?xml version=""1.0"" encoding=""UTF-8""?>
<p:sld xmlns:p=""http://schemas.openxmlformats.org/presentationml/2006/main""
       xmlns:a=""http://schemas.openxmlformats.org/drawingml/2006/main"">
  <p:cSld>
    <p:spTree>
      <p:sp>
        <p:nvSpPr><p:cNvPr id=""3"" name=""Bullets""/><p:cNvSpPr/><p:nvPr><p:ph type=""body""/></p:nvPr></p:nvSpPr>
        <p:spPr><a:xfrm><a:off x=""914400"" y=""914400""/><a:ext cx=""9144000"" cy=""1828800""/></a:xfrm></p:spPr>
        <p:txBody>
          <a:bodyPr/>
          <a:p><a:pPr><a:buChar char=""•""/></a:pPr><a:r><a:t>Point one</a:t></a:r></a:p>
        </p:txBody>
      </p:sp>
      <p:graphicFrame>
        <p:nvGraphicFramePr><p:cNvPr id=""4"" name=""Table""/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr>
        <p:xfrm><a:off x=""914400"" y=""3000000""/><a:ext cx=""5486400"" cy=""1400000""/></p:xfrm>
        <a:graphic>
          <a:graphicData uri=""http://schemas.openxmlformats.org/drawingml/2006/table"">
            <a:tbl>
              <a:tblGrid><a:gridCol w=""2743200""/><a:gridCol w=""2743200""/></a:tblGrid>
              <a:tr h=""700000"">
                <a:tc><a:txBody><a:p><a:r><a:t>Col A</a:t></a:r></a:p></a:txBody></a:tc>
                <a:tc><a:txBody><a:p><a:r><a:t>Col B</a:t></a:r></a:p></a:txBody></a:tc>
              </a:tr>
            </a:tbl>
          </a:graphicData>
        </a:graphic>
      </p:graphicFrame>
    </p:spTree>
  </p:cSld>
</p:sld>");

            return filePath;
        }

        [TestMethod]
        public void PptxRichParser_ParsesSlidesShapesImagesTablesAndTheme()
        {
            string tempFile = Path.Combine(Path.GetTempPath(), $"aerospot_pptx_{Guid.NewGuid():N}.pptx");
            try
            {
                CreateSamplePptx(tempFile);
                var doc = PptxRichParser.Parse(tempFile);

                Assert.IsNotNull(doc);
                Assert.HasCount(2, doc.Slides);
                Assert.AreEqual(1280.0, doc.SlideWidthDip, 1.0);
                Assert.AreEqual(720.0, doc.SlideHeightDip, 1.0);

                var s1 = doc.Slides[0];
                Assert.AreEqual("0F172A", s1.BackgroundColorHex);
                Assert.HasCount(2, s1.Elements);
                var shape = s1.Elements[0] as PptxShapeElement;
                Assert.IsNotNull(shape);
                Assert.AreEqual("0284C7", shape.FillColorHex);
                Assert.AreEqual("AeroSpot Deck", shape.Paragraphs[0].Runs[0].Text);
                Assert.IsTrue(s1.Elements[1] is PptxImageElement img && img.ImageBytes.Length > 0);

                var s2 = doc.Slides[1];
                Assert.HasCount(2, s2.Elements);
                var bulletShape = s2.Elements[0] as PptxShapeElement;
                Assert.IsNotNull(bulletShape);
                Assert.AreEqual("• ", bulletShape.Paragraphs[0].BulletPrefix);
                Assert.IsTrue(s2.Elements[1] is PptxTableElement tbl && tbl.Rows.Count == 1 && tbl.Rows[0].Cells.Count == 2);
            }
            finally
            {
                try { if (File.Exists(tempFile)) File.Delete(tempFile); } catch { }
            }
        }

        [TestMethod]
        public async Task PptxPaginatedSession_AndPreviewLoader_RenderSlidesNatively()
        {
            string tempFile = Path.Combine(Path.GetTempPath(), $"aerospot_pptx_load_{Guid.NewGuid():N}.pptx");
            try
            {
                CreateSamplePptx(tempFile);

                var preview = await PreviewLoader.LoadAsync(tempFile);
                try
                {
                    Assert.AreEqual(PreviewType.Pdf, preview.Type, "PPTX deve aprirsi come vista paginata PreviewType.Pdf senza COM Office.");
                    Assert.IsNotNull(preview.PdfSession);
                    Assert.AreEqual(2, preview.PdfPageCount);
                    Assert.IsGreaterThan(preview.PdfHeight, preview.PdfWidth, "Slide 16:9 devono risultare landscape.");
                    Assert.IsNotNull(preview.Image);
                    StringAssert.Contains(preview.Subtitle, "PowerPoint Presentation");

                    var slide2 = preview.PdfSession.RenderPage(1, customScale: 0.5);
                    Assert.IsNotNull(slide2);
                    Assert.IsTrue(slide2.IsFrozen);
                }
                finally
                {
                    preview.PdfSession?.Dispose();
                }
            }
            finally
            {
                try { if (File.Exists(tempFile)) File.Delete(tempFile); } catch { }
            }
        }

        [TestMethod]
        public void PptxRichParser_ReturnsNullOnCorruptedFile()
        {
            string tempFile = Path.Combine(Path.GetTempPath(), $"aerospot_bad_pptx_{Guid.NewGuid():N}.pptx");
            try
            {
                File.WriteAllText(tempFile, "invalid pptx archive");
                Assert.IsNull(PptxRichParser.Parse(tempFile));
            }
            finally
            {
                try { if (File.Exists(tempFile)) File.Delete(tempFile); } catch { }
            }
        }
    }
}
