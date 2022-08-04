using AM.Core.USPSIMService;
using AM.Entities;
using AM.Lib;
using AM.Services;
using AM.USPSLib;
using iTextSharp.text;
using iTextSharp.text.pdf;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace AM.Core
{
    public class USPSLabelRequests
    {
        private static readonly log4net.ILog log = log4net.LogManager.GetLogger(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);
        public ShippingLabelResponse GenerateeVSPriorityCoverLetter(string sysUserId, string outputDir, string mailPieceId, eVSLabelRequest eVSReq, string envelopeName, bool isReturnLabel = false)
        {
            ShippingLabelResponse response = new ShippingLabelResponse();

            response.ShippingServiceType = eVSReq.ServiceType.Value.ToString();

            string labelFilePath = string.Empty;

            if (isReturnLabel)
            {
                labelFilePath = Path.Combine(outputDir, string.Format("eVSReturnLabel_{0}.pdf", mailPieceId));
            }
            else
            {
                labelFilePath = Path.Combine(outputDir, string.Format("eVSCoverLetter_{0}.pdf", mailPieceId));
            }

            #region Generate Cover Letter

            try
            {
                eVSLabelResponse eVSRes;

                using (IUSPSService uspsSvc = new USPSService())
                {
                    eVSRes = uspsSvc.RequesteVSLabelAsync(sysUserId, eVSReq).Result;

                    if (eVSRes.HasError)
                    {
                        response.HasError = true;
                        response.ExceptionDetail = $"Error occured while generating eVS Priority label for MailPiece-Id:{mailPieceId} with Exception : {eVSRes.Error.Description}";
                        response.ExceptionCode = OutComeCodes.Unknown_Error;
                        return response;
                    }

                    File.WriteAllBytes(labelFilePath, Convert.FromBase64String(eVSRes.LabelImageString));

                    //Here system is creating new PDF for military addresses only label's size LABEL4X6L to Letter size. 
                    if (!Config.Common_LandscapeUSPSLabels.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Any(e => e.ToUpper() == envelopeName.ToUpper()))
                    {
                        ConvertLetterSizeLabel(labelFilePath, outputDir, mailPieceId);
                    }

                    response.CoverLetterPath = labelFilePath;
                }

                response.TrackingCode = eVSRes.TrackingNumber;
                response.PostageCost = eVSRes.Postage;
            }
            catch (Exception ex)
            {
                var msg = "Error occured while generating cover letter for MailPiece-Id : {0} with Error : {1}".Fill(mailPieceId, ex.Message);
                log.Error(msg, ex);
                response.HasError = true;
                response.ExceptionDetail = msg;
                response.ExceptionCode = OutComeCodes.Unknown_Error;
                return response;
            }
            return response;

            #endregion
        }

        public ShippingLabelResponse GenerateeVSPriorityExpressCoverLetter(string sysUserId, string outputDir, string mailPieceId, eVSLabelRequest eVSReq, string envelopeName, bool isReturnLabel = false)
        {
            ShippingLabelResponse response = new ShippingLabelResponse();

            response.ShippingServiceType = eVSReq.ServiceType.Value.ToString();

            string labelFilePath = string.Empty;

            if (isReturnLabel)
            {
                labelFilePath = Path.Combine(outputDir, string.Format("eVSReturnLabel_{0}.pdf", mailPieceId));
            }
            else
            {
                labelFilePath = Path.Combine(outputDir, string.Format("eVSCoverLetter_{0}.pdf", mailPieceId));
            }

            #region Generate Cover Letter

            try
            {
                eVSLabelResponse eVSRes;

                using (IUSPSService uspsSvc = new USPSService())
                {
                    eVSRes = uspsSvc.RequesteVSLabelAsync(sysUserId, eVSReq).Result;

                    if (eVSRes.HasError)
                    {
                        log.Error($"Error occured in MailPieceId - {mailPieceId} while requesting eVS priority express label with following Error {eVSRes.Error.Description}");

                        response.HasError = true;
                        response.ExceptionDetail = $"Error occured while generating eVS label for MailPiece-Id:{mailPieceId} with Exception : {eVSRes.Error.Description}";
                        response.ExceptionCode = OutComeCodes.Unknown_Error;
                        return response;
                    }

                    File.WriteAllBytes(labelFilePath, Convert.FromBase64String(eVSRes.LabelImageString));

                    //Here system is creating new PDF for military addresses only label's size LABEL4X6L to Letter size. 
                    if (!Config.Common_LandscapeUSPSLabels.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Any(e => e.ToUpper() == envelopeName.ToUpper()))
                    {
                        ConvertLetterSizeLabel(labelFilePath, outputDir, mailPieceId);
                    }
                    response.CoverLetterPath = labelFilePath;
                }

                response.TrackingCode = eVSRes.TrackingNumber;
                response.PostageCost = eVSRes.Postage;
            }
            catch (Exception ex)
            {
                var msg = $"Error occured while generating cover letter for MailPiece-Id : {mailPieceId} with Error : {ex.Message}";
                log.Error(msg, ex);
                response.HasError = true;
                response.ExceptionDetail = msg;
                response.ExceptionCode = OutComeCodes.Unknown_Error;
                return response;
            }
            return response;

            #endregion
        }

        private void ConvertLetterSizeLabel(string coverLetterPDFPath, string outputDir, string mailPieceId)
        {
            string newCoverLetterPath = Path.Combine(outputDir, string.Format("eVSCoverLetter_{0}_Military.pdf", mailPieceId));
            using (PdfReader reader = new PdfReader(coverLetterPDFPath))
            using (Document document = new Document(PageSize.LETTER))
            using (PdfWriter writer = PdfWriter.GetInstance(document, new FileStream(newCoverLetterPath, FileMode.Create)))
            {
                document.Open();
                PdfContentByte cb = writer.DirectContent;
                for (int pageNumber = 1; pageNumber <= reader.NumberOfPages; pageNumber++)
                {
                    document.NewPage();
                    PdfImportedPage page = writer.GetImportedPage(reader, pageNumber);
                    int rotation = reader.GetPageRotation(pageNumber);
                    float offsetW = 0;
                    float offsetH = 0;
                    if (page.Width < document.PageSize.Width)
                    {
                        offsetW = (document.PageSize.Width - page.Width) / 2;
                        offsetH = (document.PageSize.Height - page.Height) / 2;
                    }
                    cb.AddTemplate(page, offsetW, offsetH, false);
                }

                document.Close();
            }

            //Here delete original cover letter and then create new cover page with old file name
            if (File.Exists(coverLetterPDFPath))
                File.Delete(coverLetterPDFPath);

            File.Move(newCoverLetterPath, coverLetterPDFPath);
        }

        public ShippingLabelResponse GenerateUSPSIMBCoverLetterDocx(string appCode, string coverTemplatePDFPath, string outputDir, dynamic coversheetData)
        {
            appCode = Config.Common_Environment == Env.Prod ? appCode : "TEST";

            ShippingLabelResponse response = new ShippingLabelResponse();

            string coverLetterPDFPath = Path.Combine(outputDir, string.Format("CoverLetter_{0}.pdf", coversheetData.MailPieceId));

            #region Generate Cover Letter
            if (coversheetData.IsForeignAddress == 0)
            {
                USPSIMClient client = new USPSIMClient();
                IMBarcodeInfo IMBarcode = client.GenerateIMBarcode(appCode, coversheetData.MailPieceId.ToString(), coversheetData.ToZip);

                if (IMBarcode.Status == true)
                {
                    coversheetData.USPSIMB = IMBarcode.BarcodeString;
                    response.TrackingCode = IMBarcode.TrackingCode;
                }
                else
                {
                    response.HasError = true;
                    response.ExceptionDetail = "Error occured while generating IMBarcode :" + IMBarcode.ErrorMessage;
                    return response;
                }
            }

            try
            {
                string base64Path = Path.Combine(Config.Core_Base64Folder);
                PdfUtil.GenerateCoverSheet(Config.Core_CoversheetAPI, coverTemplatePDFPath, base64Path, coverLetterPDFPath, coversheetData);

                response.CoverLetterPath = coverLetterPDFPath;
            }
            catch (Exception ex)
            {
                var msg = $"Error occured while generating cover letter for MailPiece-Id : {coversheetData.MailPieceId}";
                log.Error(msg, ex);
                response.HasError = true;
                response.ExceptionDetail = msg;
                return response;
            }
            return response;

            #endregion
        }
    }
}
