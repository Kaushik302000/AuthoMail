extern alias iText;

using iText::iTextSharp.text;
using iText::iTextSharp.text.pdf;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Dynamic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading.Tasks;

namespace AM.Lib
{
    public static class PdfUtil
    {
        public static string FlattenPDF(string srcPath, string destPath)
        {
            PdfReader.unethicalreading = true;
            PdfReader reader = new PdfReader(srcPath);
            PdfStamper stamper = new PdfStamper(reader, new FileStream(destPath, FileMode.Create));
            stamper.FormFlattening = true;
            stamper.Close();
            reader.Close();
            PdfReader.unethicalreading = false;
            return destPath;
        }

        public static void MergePDFs(params string[] pdflist)
        {
            // Make sure we have enough arguments to work with
            if (pdflist.Length < 3)
            {
                throw new ArgumentException("There should be at least three arguments to use this method.");
            }

            // Make sure we find all input files
            for (int i = 0; i < pdflist.Length - 1; i++)
            {
                var pdf = pdflist[i];

                if (!File.Exists(pdf))
                {
                    throw new ArgumentException(String.Format("File '{0}' not found.", pdf));
                }
            }

            var dest = pdflist[pdflist.Length - 1];

            if (Path.GetExtension(dest).ToLower() != ".pdf")
            {
                throw new ArgumentException("A valid destination PDF name must be specified.");
            }

            var temp = Path.Combine(Path.GetDirectoryName(dest), Path.GetRandomFileName());

            using (var ds = new FileStream(temp, FileMode.Create))
            using (var doc = new Document())
            using (var copy = new PdfSmartCopy(doc, ds))
            {
                doc.Open();
                // This is done to open and merge (Secured) PDFs which allow printing but not copying or merging
                PdfReader.unethicalreading = true;
                //Loop through each input file
                for (int i = 0; i < pdflist.Length - 1; i++)
                {
                    var pdf = pdflist[i];

                    //Create a PdfReader
                    using (var reader = new PdfReader(pdf))
                    {
                        //Add the entire document
                        copy.AddDocument(reader);
                        reader.Close();
                    }
                }
                PdfReader.unethicalreading = false;
                doc.Close();
            }

            // This is done to ensure when file is seen by other programs, it is completely ready
            if (File.Exists(dest))
            {
                File.Delete(dest);
            }

            File.Move(temp, dest);
        }

        public static byte[] Mergebase64PDFs(params string[] pdflist)
        {
            using (var ms = new MemoryStream())
            using (var doc = new Document())
            using (var copy = new PdfSmartCopy(doc, ms))
            {
                doc.Open();
                // This is done to open and merge (Secured) PDFs which allow printing but not copying or merging
                PdfReader.unethicalreading = true;
                foreach (var pdf in pdflist)
                {
                    //Create a PdfReader
                    using (var reader = new PdfReader(Convert.FromBase64String(pdf)))
                    {
                        //Add the entire document
                        copy.AddDocument(reader);
                        reader.Close();
                    }
                }
                PdfReader.unethicalreading = false;
                doc.Close();
                return ms.ToArray();
            }
        }

        public static void BookmarkedPdfFilesMerge(string outputPdf, string[] sourcePdfs)
        {
            PdfReader reader = null;
            Document document = new Document();
            PdfImportedPage page = null;
            PdfCopy pdfCpy = null;
            int n = 0;
            int totalPages = 0;
            int page_offset = 0;
            List<Dictionary<string, object>> bookmarks = new List<Dictionary<string, object>>();
            IList<Dictionary<string, object>> tempBookmarks;
            for (int i = 0; i <= sourcePdfs.GetUpperBound(0); i++)
            {
                reader = new PdfReader(sourcePdfs[i]);
                reader.ConsolidateNamedDestinations();
                n = reader.NumberOfPages;
                tempBookmarks = SimpleBookmark.GetBookmark(reader);

                if (i == 0)
                {
                    document = new Document(reader.GetPageSizeWithRotation(1));
                    pdfCpy = new PdfCopy(document, new FileStream(outputPdf, FileMode.Create));
                    document.Open();
                    PdfReader.unethicalreading = true;
                    SimpleBookmark.ShiftPageNumbers(tempBookmarks, page_offset, null);
                    page_offset += n;
                    if (tempBookmarks != null)
                        bookmarks.AddRange(tempBookmarks);
                    totalPages = n;
                }
                else
                {
                    SimpleBookmark.ShiftPageNumbers(tempBookmarks, page_offset, null);
                    if (tempBookmarks != null)
                        bookmarks.AddRange(tempBookmarks);

                    page_offset += n;
                    totalPages += n;
                }

                for (int j = 1; j <= n; j++)
                {
                    page = pdfCpy.GetImportedPage(reader, j);
                    pdfCpy.AddPage(page);

                }
                PdfReader.unethicalreading = false;
                reader.Close();

            }
            pdfCpy.Outlines = bookmarks;
            document.Close();
        }

        public static void ShrinkAndCenterPDF(string src, string dest, float scalePercent)
        {
            float percent = scalePercent / 100.0f;
            PdfReader reader = new PdfReader(src);
            PdfStamper stamper = new PdfStamper(reader, new FileStream(dest, FileMode.Create));
            int n = reader.NumberOfPages;
            for (int p = 1; p <= n; p++)
            {
                float offsetX = (reader.GetPageSize(p).Width * (1 - percent)) / 2;
                float offsetY = (reader.GetPageSize(p).Height * (1 - percent)) / 2;
                stamper.GetUnderContent(p).SetLiteral(String.Format("\nq {0} 0 0 {0} {1} {2} cm\nq\n", percent, offsetX, offsetY));
                stamper.GetOverContent(p).SetLiteral("\nQ\nQ\n");
            }
            stamper.Close();
            reader.Close();
        }

        public static void ProcessPdf(string requirePageSize, string inputPdf, string outputPdf, float contentScalePerc, List<string> checkNumbers, string checkStr, string invoiceStr)
        {
            try
            {
                string cleanPageSize = requirePageSize.Split('-')[0];

                ScaleEvent evn;
                if (requirePageSize == cleanPageSize)
                {
                    evn = new ScaleEvent(1f, 1f);
                }
                else
                    evn = new ScaleEvent(new PdfRectangle(GetPageSize(cleanPageSize)));

                var temp = Path.Combine(Path.GetDirectoryName(outputPdf), Path.GetRandomFileName());

                using (PdfReader reader = new PdfReader(inputPdf))
                using (Document document = new Document())
                using (PdfWriter writer = PdfWriter.GetInstance(document, new FileStream(temp, FileMode.Create)))
                {
                    evn.SetPageDict(reader.GetPageN(1));
                    writer.PageEvent = evn;
                    document.Open();
                    Image page;
                    int totalPages = reader.NumberOfPages;

                    for (int p = 1; (p <= totalPages); p++)
                    {
                        int rotation = reader.GetPageRotation(p);
                        float pageWidth = reader.GetPageSizeWithRotation(p).Width;
                        float pageHeight = reader.GetPageSizeWithRotation(p).Height;

                        page = Image.GetInstance(writer.GetImportedPage(reader, p));

                        #region Image Scaling
                        if (contentScalePerc != 100f && p != 1)
                            if (rotation == 270 || rotation == 90)
                            {
                                page.ScalePercent(evn.HScale * contentScalePerc, evn.WScale * contentScalePerc);
                            }
                            else
                            {
                                page.ScalePercent(evn.WScale * contentScalePerc, evn.HScale * contentScalePerc);
                            }
                        //Note : Image Centering after Scaling
                        page.SetAbsolutePosition((page.Width - page.ScaledWidth) / 2, (page.Height - page.ScaledHeight) / 2);
                        #endregion

                        document.Add(page);

                        var currentPage = writer.DirectContent;

                        #region Stamping
                        if (checkNumbers != null)
                        {
                            BaseFont baseFont = BaseFont.CreateFont(BaseFont.HELVETICA_BOLD, BaseFont.WINANSI, BaseFont.EMBEDDED);
                            currentPage.BeginText();
                            currentPage.SetColorFill(BaseColor.BLACK);
                            currentPage.SetFontAndSize(baseFont, 6);
                            if (checkNumbers.Count > 0)
                            {
                                if (checkNumbers.Contains(p.ToString()))
                                {
                                    currentPage.ShowTextAligned(PdfContentByte.ALIGN_RIGHT, checkStr, page.Width - 5, page.Height - 7, 0);
                                }
                                else
                                {
                                    currentPage.ShowTextAligned(PdfContentByte.ALIGN_RIGHT, invoiceStr, page.Width - 5, page.Height - 7, 0);
                                }
                            }
                            else
                            {
                                currentPage.ShowTextAligned(PdfContentByte.ALIGN_RIGHT, invoiceStr, page.Width - 5, page.Height - 7, 0);
                            }
                            currentPage.EndText();
                        }
                        #endregion

                        #region Mix Media Bookmarking

                        string pageSize = GetPageSizeInString(page.ScaledWidth, page.ScaledHeight);
                        if (checkNumbers.Contains(p.ToString()))
                        {
                            AddBookmark(writer, p, "Check");
                        }
                        else if (requirePageSize == cleanPageSize)
                        {
                            AddBookmark(writer, p, pageSize);
                        }

                        #endregion

                        if ((p < totalPages))
                        {
                            evn.SetPageDict(reader.GetPageN((p + 1)));
                        }

                        #region Top Right Barcode
                        //iTextSharp.text.Image image = GenerateBarcode("{0:d10}".Fill(mrdf.JobId), "{0:d4}".Fill(mrdf.PieceId), "{0:d3}".Fill(p));
                        //if (rotation == 90)
                        //{
                        //    image.SetAbsolutePosition(BarcodeInfo.TopMargin.ToPoint() - BarcodeInfo.ScaledWhiteSpace, page.ScaledHeight - (BarcodeInfo.RightMargin + BarcodeInfo.ActualSizeInch + BarcodeInfo.ScaledWhiteSpace.ToInch()).ToPoint());
                        //}
                        //else if (rotation == 180)
                        //{
                        //    image.SetAbsolutePosition(BarcodeInfo.RightMargin.ToPoint() - BarcodeInfo.ScaledWhiteSpace, BarcodeInfo.TopMargin.ToPoint() - BarcodeInfo.ScaledWhiteSpace);
                        //}
                        //else if (rotation == 270)
                        //{
                        //    image.SetAbsolutePosition(page.ScaledWidth - (BarcodeInfo.TopMargin + BarcodeInfo.ActualSizeInch + BarcodeInfo.ScaledWhiteSpace.ToInch()).ToPoint(), BarcodeInfo.RightMargin.ToPoint() - BarcodeInfo.ScaledWhiteSpace);
                        //}
                        //else
                        //{
                        //    image.SetAbsolutePosition(page.ScaledWidth - (BarcodeInfo.RightMargin + BarcodeInfo.ActualSizeInch + BarcodeInfo.ScaledWhiteSpace.ToInch()).ToPoint(), page.ScaledHeight - (BarcodeInfo.TopMargin + BarcodeInfo.ActualSizeInch + BarcodeInfo.ScaledWhiteSpace.ToInch()).ToPoint());
                        //}

                        //image.ScalePercent(BarcodeInfo.ScalePercent);

                        //writer.DirectContent.AddImage(image);
                        #endregion

                        #region Bottom Left Barcode
                        //iTextSharp.text.Image image2 = GenerateBarcode("{0:d10}".Fill(mrdf.JobId), "{0:d4}".Fill(mrdf.PieceId), "{0:d3}".Fill(p));
                        //if (rotation == 90)
                        //{
                        //    image2.SetAbsolutePosition(page.ScaledWidth - (BarcodeInfo.BottomMargin + BarcodeInfo.ActualSizeInch + BarcodeInfo.ScaledWhiteSpace.ToInch()).ToPoint(), (BarcodeInfo.LeftMargin.ToPoint() - BarcodeInfo.ScaledWhiteSpace));
                        //}
                        //else if (rotation == 180)
                        //{
                        //    image2.SetAbsolutePosition(page.ScaledWidth - (BarcodeInfo.LeftMargin + BarcodeInfo.ActualSizeInch + BarcodeInfo.ScaledWhiteSpace.ToInch()).ToPoint(), page.ScaledHeight - (BarcodeInfo.BottomMargin + BarcodeInfo.ActualSizeInch + BarcodeInfo.ScaledWhiteSpace.ToInch()).ToPoint());
                        //}
                        //else if (rotation == 270)
                        //{
                        //    image2.SetAbsolutePosition(BarcodeInfo.BottomMargin.ToPoint() - BarcodeInfo.ScaledWhiteSpace, page.ScaledHeight - (BarcodeInfo.LeftMargin + BarcodeInfo.ActualSizeInch + BarcodeInfo.ScaledWhiteSpace.ToInch()).ToPoint());
                        //}
                        //else
                        //{
                        //    image2.SetAbsolutePosition(BarcodeInfo.LeftMargin.ToPoint() - BarcodeInfo.ScaledWhiteSpace, BarcodeInfo.BottomMargin.ToPoint() - BarcodeInfo.ScaledWhiteSpace);
                        //}

                        //image2.ScalePercent(BarcodeInfo.ScalePercent);
                        //writer.DirectContent.AddImage(image2);
                        #endregion

                        #region Sequence Number
                        //If we have print vendor as "NORDIS" then we will put sequence number in each package each page. at one of side like Bottom Right or Top Right or it may change as per requirments.

                        //NOTE: Please comment one of Sequence Number region based on requirement
                        //if (printTrailDetail.VendorCode == "NORDIS")
                        //{
                        //    int mailPieceId = DAL.GetMailPieceIdFromGuid(mailPiece.UniqueId);
                        //    var dr = writer.DirectContent;
                        //    var chunk = new Chunk(mailPieceId.ToString(), new iTextSharp.text.Font(arial, 8));
                        //    chunk.SetCharacterSpacing(1);
                        //    var seqNo = new Phrase(chunk);

                        //    #region Top-Right Sequence Number
                        //    ////With Verticle Seq
                        //    //if (rotation == 90)
                        //    //{
                        //    //    ColumnText.ShowTextAligned(dr, PdfContentByte.ALIGN_RIGHT, seqNo, BarcodeInfo.TopMargin.ToPoint(), page.ScaledHeight - BarcodeInfo.RightMargin.ToPoint(), rotation + 90);
                        //    //}
                        //    //else if (rotation == 180)
                        //    //{
                        //    //    ColumnText.ShowTextAligned(dr, PdfContentByte.ALIGN_RIGHT, seqNo, BarcodeInfo.RightMargin.ToPoint(), BarcodeInfo.TopMargin.ToPoint(), rotation + 90);
                        //    //}
                        //    //else if (rotation == 270)
                        //    //{
                        //    //    ColumnText.ShowTextAligned(dr, PdfContentByte.ALIGN_RIGHT, seqNo, page.ScaledWidth - BarcodeInfo.TopMargin.ToPoint(), BarcodeInfo.RightMargin.ToPoint(), rotation + 90);
                        //    //}
                        //    //else
                        //    //{
                        //    //    ColumnText.ShowTextAligned(dr, PdfContentByte.ALIGN_RIGHT, seqNo, page.ScaledWidth - BarcodeInfo.RightMargin.ToPoint(), page.ScaledHeight - BarcodeInfo.TopMargin.ToPoint(), rotation + 90);
                        //    //}
                        //    #endregion

                        //    #region Bottom-Right Sequence Number
                        //    if (rotation == 90)
                        //    {
                        //        ColumnText.ShowTextAligned(dr, PdfContentByte.ALIGN_RIGHT, seqNo, page.ScaledWidth - BarcodeInfo.BottomMargin.ToPoint(), page.ScaledHeight - BarcodeInfo.LeftMargin.ToPoint(), rotation);
                        //    }
                        //    else if (rotation == 180)
                        //    {
                        //        ColumnText.ShowTextAligned(dr, PdfContentByte.ALIGN_RIGHT, seqNo, BarcodeInfo.LeftMargin.ToPoint(), page.ScaledHeight - BarcodeInfo.BottomMargin.ToPoint(), rotation);
                        //    }
                        //    else if (rotation == 270)
                        //    {
                        //        ColumnText.ShowTextAligned(dr, PdfContentByte.ALIGN_RIGHT, seqNo, BarcodeInfo.BottomMargin.ToPoint(), BarcodeInfo.LeftMargin.ToPoint(), rotation);
                        //    }
                        //    else
                        //    {
                        //        ColumnText.ShowTextAligned(dr, PdfContentByte.ALIGN_RIGHT, seqNo, page.ScaledWidth - BarcodeInfo.LeftMargin.ToPoint(), BarcodeInfo.BottomMargin.ToPoint(), rotation);
                        //    }
                        //    #endregion
                        //} 
                        #endregion

                        document.NewPage();
                    }
                    document.Close();
                }

                if (File.Exists(outputPdf))
                {
                    File.Delete(outputPdf);
                }

                File.Move(temp, outputPdf);
            }
            catch (Exception ex)
            {
                throw;
            }
        }

        private static void AddBookmark(PdfWriter writer, int pageNumber, string bookmarkName)
        {
            PdfOutline bookmark = new PdfOutline(writer.DirectContent.RootOutline, PdfAction.GotoLocalPage(pageNumber, new PdfDestination(pageNumber), writer), bookmarkName);
        }


        private static string GetPageSizeInString(float width, float height)
        {
            var heightDec = Math.Ceiling(Convert.ToDecimal(height.ToString("#.##")));
            var widthDec = Math.Ceiling(Convert.ToDecimal(width.ToString("#.##")));

            width = (float)widthDec;
            height = (float)heightDec;

            if ((width == 612f && height == 792f) || (width == 792f && height == 612f))
                return "LETTER";
            else if ((width == 612f && height == 1008f) || (width == 1008f && height == 612f))
                return "LEGAL";
            else if ((width == 595.32f && height == 841.92f) || (width == 841.92f && height == 595.32f) || (width == 595f && height == 842f) || (width == 842f && height == 595f))
                return "A4";
            return "Unknown";
        }

        private static Rectangle GetPageSize(string pageSize)
        {
            Rectangle size = null;
            switch (pageSize)
            {
                case "GLT-20-DOP-17-5":
                    size = PageSize.LEDGER;
                    break;
                case "LETTER":
                    size = PageSize.LETTER;
                    break;
                case "LEGAL":
                    size = PageSize.LEGAL;
                    break;
                case "WC24-LTR-PERF":
                    size = PageSize.LETTER;
                    break;
                case "LEGAL-PERF-IP":
                    size = PageSize.LEGAL;
                    break;
            }
            return size;
        }

        public static int GetPageCount(string filePath)
        {
            using (PdfReader reader = new PdfReader(filePath))
            {
                return reader.NumberOfPages;
            }
        }

        public static float GetWidth(this PdfArray size)
        {
            return size.GetAsNumber(2).FloatValue - size.GetAsNumber(0).FloatValue;
        }

        public static float GetHeight(this PdfArray size)
        {
            return size.GetAsNumber(3).FloatValue - size.GetAsNumber(1).FloatValue;
        }

        public static void PdfFormFiller(string templatePDFPath, string filledPDFPath, Dictionary<string, string> fieldData)
        {
            using (var existingFileStream = new FileStream(templatePDFPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var newFileStream = new FileStream(filledPDFPath, FileMode.Create))
            {
                // Open existing PDF
                var pdfReader = new PdfReader(existingFileStream);

                // PdfStamper, which will create
                var stamper = new PdfStamper(pdfReader, newFileStream);

                var form = stamper.AcroFields;
                foreach (var model in fieldData)
                {
                    form.SetField(model.Key, model.Value);
                }

                // "Flatten" the form so it wont be editable/usable anymore
                stamper.FormFlattening = true;

                // You can also specify fields to be flattened, which
                // leaves the rest of the form still be editable/usable
                // stamper.PartialFormFlattening("Address");

                stamper.Close();
                pdfReader.Close();
            }
        }

        public static void GenerateCoverSheet(string apiUrl, string templatePath, string base64Path, string coversheetPath, dynamic coversheetData)
        {
            var data = coversheetData as IDictionary<string, object>;

            foreach (var prop in data.Keys)
            {
                string customValue = data[prop] == null ? null : data[prop].ToString();
                if (prop.StartsWith("Base64") && !customValue.IsNullOrWhiteSpace())
                {
                    var filePath = Path.Combine(base64Path, customValue);
                    data[prop] = Convert.ToBase64String(File.ReadAllBytes(filePath));
                }
            }

            dynamic mergeRequest = new ExpandoObject();
            mergeRequest.Settings = new { MailMergeOptions = "RemoveEmptyParagraphs", OutputDocType = "pdf", Template = Convert.ToBase64String(File.ReadAllBytes(templatePath)) };
            mergeRequest.Data = coversheetData;
            using (var client = new HttpClient())
            {
                var stringContent = new StringContent(JsonConvert.SerializeObject(mergeRequest), Encoding.UTF8, "application/json");
                HttpResponseMessage httpResponse = client.PostAsync(apiUrl, stringContent).Result;
                var responseString = httpResponse.Content.ReadAsStringAsync().Result;
                var resObj = JsonConvert.DeserializeObject<dynamic>(responseString);
                File.WriteAllBytes(coversheetPath, Convert.FromBase64String(resObj.documentData.Value));
            }
        }

        public static void GenerateBarcodeManifest(string apiUrl, string templatePath, string coversheetPath, dynamic manifestData)
        {
            dynamic mergeRequest = new ExpandoObject();
            mergeRequest.Settings = new { MailMergeOptions = "RemoveEmptyParagraphs", OutputDocType = "pdf", Template = Convert.ToBase64String(File.ReadAllBytes(templatePath)) };
            mergeRequest.Data = manifestData;
            mergeRequest.TransformData = null;
            using (var client = new HttpClient())
            {
                var stringContent = new StringContent(JsonConvert.SerializeObject(mergeRequest), Encoding.UTF8, "application/json");
                HttpResponseMessage httpResponse = client.PostAsync(apiUrl, stringContent).Result;
                var responseString = httpResponse.Content.ReadAsStringAsync().Result;
                var resObj = JsonConvert.DeserializeObject<dynamic>(responseString);
                File.WriteAllBytes(coversheetPath, Convert.FromBase64String(resObj.documentData.Value));
            }
        }
    }
}
