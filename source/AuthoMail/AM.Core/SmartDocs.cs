using AM.Core.USPSIMService;
using AM.Services;
using iTextSharp.text;
using iTextSharp.text.pdf;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using AM.Lib;
using AM.USPSLib;
using AM.Entities;
using ServiceType = AM.USPSLib.ServiceType;
using System.Security;

namespace AM.Core
{
    public class SmartDocs
    {
        private static readonly log4net.ILog log = log4net.LogManager.GetLogger(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);

        public SmartDocResponse GenerateDoc(List<string> coverLetterPDFPaths, string pdfAttachmentPath, string outputDocumentPath, float contentScalePercent, int noOfCopies, string printFormat, string returnLabelFilePath, List<string> endPagePDFPaths = null)
        {
            List<string> mergePdfCollection = new List<string>();

            SmartDocResponse response = new SmartDocResponse();

            string blankPdfPath = Path.Combine(Config.Core_CoverTemplateFolder, Config.Common_BlankPage);

            string outputDirPath = Path.GetDirectoryName(outputDocumentPath);
            string flattenPDFPath = Path.Combine(outputDirPath, "Flatten_" + Path.GetFileName(pdfAttachmentPath));
            string shrinkPDFPath = Path.Combine(outputDirPath, "Shrinked_" + Path.GetFileName(pdfAttachmentPath));

            string mergeReadyFilePath = flattenPDFPath;

            try
            {
                #region FlattenCode
                PdfUtil.FlattenPDF(pdfAttachmentPath, flattenPDFPath);
                #endregion

                #region Shrink Document
                if (contentScalePercent != 100f)
                {
                    PdfUtil.ShrinkAndCenterPDF(flattenPDFPath, shrinkPDFPath, contentScalePercent);
                    mergeReadyFilePath = shrinkPDFPath;
                }
                #endregion

                #region Merge Final Document

                if (coverLetterPDFPaths.Count > 0)
                {
                    mergePdfCollection.AddRange(coverLetterPDFPaths);

                    //Here if print format is Duplex than system is adding one blank page after coverletter / label.
                    if (printFormat == "Duplex")
                    {
                        mergePdfCollection.Add(blankPdfPath);
                    }

                    for (int i = 0; i < noOfCopies; i++)
                    {
                        mergePdfCollection.Add(mergeReadyFilePath);
                    }

                    //Here system will add return label before end page
                    if (!returnLabelFilePath.IsNullOrWhiteSpace())
                    {
                        mergePdfCollection.Add(returnLabelFilePath);
                    }

                    //Here system will add end page if any
                    if (endPagePDFPaths.Count > 0)
                    {
                        mergePdfCollection.AddRange(endPagePDFPaths);
                    }

                    mergePdfCollection.Add(outputDocumentPath);

                    PdfUtil.MergePDFs(mergePdfCollection.ToArray());
                }
                else
                {
                    for (int i = 0; i < noOfCopies; i++)
                    {
                        mergePdfCollection.Add(mergeReadyFilePath);
                    }

                    mergePdfCollection.Add(outputDocumentPath);

                    if (mergePdfCollection.Count == 2)
                    {
                        //Here we are just renaming file as a output document because we are not merging any cover letter for it
                        File.Move(mergePdfCollection[0], mergePdfCollection[1]);
                    }
                    else
                    {
                        PdfUtil.MergePDFs(mergePdfCollection.ToArray());
                    }
                }

                #endregion

                #region Remove Extra Document After Merging
                foreach (var coverLetterPDFPath in coverLetterPDFPaths)
                {
                    if (File.Exists(coverLetterPDFPath))
                    {
                        File.Delete(coverLetterPDFPath);
                    }
                }

                if (File.Exists(flattenPDFPath))
                {
                    File.Delete(flattenPDFPath);
                }

                if (File.Exists(shrinkPDFPath))
                {
                    File.Delete(shrinkPDFPath);
                }

                if (File.Exists(returnLabelFilePath))
                {
                    File.Delete(returnLabelFilePath);
                }

                foreach (var endPagePDFPath in endPagePDFPaths)
                {
                    if (File.Exists(endPagePDFPath))
                    {
                        File.Delete(endPagePDFPath);
                    }
                }
                #endregion

                PdfUtil.ProcessPdf()

                response.TotalPages = PdfUtil.GetPageCount(outputDocumentPath);
            }
            catch (Exception ex)
            {
                var msg = "Error occured while generating final document '{0}.pdf'".Fill(Path.GetFileNameWithoutExtension(outputDocumentPath));

                log.Error(msg, ex);
                response.HasError = true;
                response.ExceptionDetail = msg;
                response.ExceptionCode = OutComeCodes.Unknown_Error;
                return response;
            }

            return response;
        }

        public SmartDocResponse GenerateFinalDoc(string coverLetterPDFPath, string pdfFile, string mergedFinalFilePath, float contentScalePercent, int noOfCopies, string returnLabelFilePath, string endPagePDFPath)
        {
            List<string> mergePdfCollection = new List<string>();

            SmartDocResponse response = new SmartDocResponse();

            string outputDirPath = Path.GetDirectoryName(mergedFinalFilePath);

            string flattenPDFPath = Path.Combine(outputDirPath, "Flatten_" + Path.GetFileName(pdfFile));
            string shrinkPDFPath = Path.Combine(outputDirPath, "Shrinked_" + Path.GetFileName(pdfFile));

            string mergeReadyFilePath = flattenPDFPath;

            try
            {
                #region FlattenCode
                PdfUtil.FlattenPDF(pdfFile, flattenPDFPath);
                #endregion               

                #region Merge Final Document

                if (!coverLetterPDFPath.IsNullOrWhiteSpace())
                {
                    mergePdfCollection.Add(coverLetterPDFPath);
                }

                for (int i = 0; i < noOfCopies; i++)
                {
                    mergePdfCollection.Add(mergeReadyFilePath);
                }

                //Here system will add return label before end page
                if (!returnLabelFilePath.IsNullOrWhiteSpace())
                {
                    mergePdfCollection.Add(returnLabelFilePath);
                }

                //Here system will add end page if any
                if (!endPagePDFPath.IsNullOrWhiteSpace())
                {
                    mergePdfCollection.Add(endPagePDFPath);
                }

                mergePdfCollection.Add(mergedFinalFilePath);

                if (mergePdfCollection.Count == 2)
                {
                    //Here we are just renaming file as a output document because we are not merging any cover letter for it
                    File.Move(mergePdfCollection[0], mergePdfCollection[1]);
                }
                else
                {
                    PdfUtil.MergePDFs(mergePdfCollection.ToArray());
                }
                #endregion

                #region Remove Extra Document After Merging
                if (File.Exists(coverLetterPDFPath))
                {
                    File.Delete(coverLetterPDFPath);
                }

                if (File.Exists(flattenPDFPath))
                {
                    File.Delete(flattenPDFPath);
                }

                if (File.Exists(shrinkPDFPath))
                {
                    File.Delete(shrinkPDFPath);
                }

                if (File.Exists(returnLabelFilePath))
                {
                    File.Delete(returnLabelFilePath);
                }

                if (File.Exists(endPagePDFPath))
                {
                    File.Delete(endPagePDFPath);
                }
                #endregion

                response.TotalPages = PdfUtil.GetPageCount(mergedFinalFilePath);
            }
            catch (Exception ex)
            {
                var msg = "Error occured while generating final document '{0}.pdf'".Fill(Path.GetFileNameWithoutExtension(mergedFinalFilePath));

                log.Error(msg, ex);
                response.HasError = true;
                response.ExceptionDetail = msg;
                response.ExceptionCode = OutComeCodes.Unknown_Error;
                return response;
            }

            return response;
        }

        public void WriteTextOnLabel(string inputPath, string text, bool isBottomRight = false)
        {
            var temp = Path.Combine(Path.GetDirectoryName(inputPath), Path.GetRandomFileName());
            using (var reader = new PdfReader(inputPath))
            {
                using (var fileStream = new FileStream(temp, FileMode.Create, FileAccess.Write))
                {
                    var document = new Document(reader.GetPageSizeWithRotation(1));
                    var writer = PdfWriter.GetInstance(document, fileStream);

                    document.Open();

                    document.NewPage();

                    var baseFont = BaseFont.CreateFont(BaseFont.TIMES_ROMAN, BaseFont.CP1252, BaseFont.NOT_EMBEDDED);
                    var importedPage = writer.GetImportedPage(reader, 1);

                    var contentByte = writer.DirectContent;

                    contentByte.BeginText();
                    contentByte.SetFontAndSize(baseFont, 8);

                    if (isBottomRight)
                    {
                        contentByte.ShowTextAligned(PdfContentByte.ALIGN_RIGHT, text, importedPage.Width - (importedPage.Width - 400), importedPage.Height - (importedPage.Height - 80), 0);
                    }
                    else
                    {
                        contentByte.ShowTextAligned(PdfContentByte.ALIGN_LEFT, text, importedPage.Width - (importedPage.Width - 100), importedPage.Height - (importedPage.Height - 80), 0);
                    }

                    contentByte.EndText();
                    contentByte.AddTemplate(importedPage, 0, 0);

                    document.Close();
                    writer.Close();
                }
            }
            if (File.Exists(inputPath))
                File.Delete(inputPath);
            File.Move(temp, inputPath);
        }

        public SmartDocResponse StampingChecks(int mailPieceId, string pdfFilePath, string checkPageNumbers)
        {
            SmartDocResponse response = new SmartDocResponse();

            var newFilePath = Path.Combine(Path.GetDirectoryName(pdfFilePath), $"Stamped_{Path.GetFileName(pdfFilePath)}");

            try
            {
                using (FileStream Stream = new FileStream(newFilePath, FileMode.Create, FileAccess.Write))
                using (PdfReader reader = new PdfReader(pdfFilePath))
                using (PdfStamper stamper = new PdfStamper(reader, Stream))
                {

                    var pageNumberList = checkPageNumbers.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);

                    for (int iCount = 1; iCount <= stamper.Reader.NumberOfPages; iCount++)
                    {
                        var pageSize = stamper.Reader.GetPageSizeWithRotation(iCount);

                        PdfContentByte PDFData = stamper.GetOverContent(iCount);
                        BaseFont baseFont = BaseFont.CreateFont(BaseFont.HELVETICA_BOLD, BaseFont.WINANSI, BaseFont.EMBEDDED);
                        PDFData.BeginText();
                        PDFData.SetColorFill(BaseColor.WHITE);
                        PDFData.SetFontAndSize(baseFont, 6);
                        if (pageNumberList.Length > 0)
                        {
                            if (pageNumberList.Contains(iCount.ToString()))
                            {
                                PDFData.ShowTextAligned(PdfContentByte.ALIGN_RIGHT, Config.Core_ChecksKey, pageSize.Width - 5, pageSize.Height - 7, 0);
                            }
                            else
                            {
                                PDFData.ShowTextAligned(PdfContentByte.ALIGN_RIGHT, Config.Core_NonChecksKey, pageSize.Width - 5, pageSize.Height - 7, 0);
                            }
                        }
                        else
                        {
                            PDFData.ShowTextAligned(PdfContentByte.ALIGN_RIGHT, Config.Core_NonChecksKey, pageSize.Width - 5, pageSize.Height - 7, 0);
                        }
                        PDFData.EndText();
                    }
                }

                response.FilePath = newFilePath;
            }
            catch (Exception ex)
            {
                var msg = $"Error occured while stamping document For MailPieceId {mailPieceId}";

                log.Error(msg, ex);
                response.HasError = true;
                response.ExceptionDetail = msg;
                response.ExceptionCode = OutComeCodes.Unknown_Error;
                return response;
            }

            return response;
        }
    }

    public class SmartDocResponse
    {
        public bool HasError { get; set; }
        public string ExceptionDetail { get; set; }
        public string ExceptionCode { get; set; }
        public string FilePath { get; set; }
        public int TotalPages { get; set; }
    }
}
