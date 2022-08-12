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
        public static ShippingLabelResponse GenerateeVSPriorityCoverLetter(string sysUserId, string outputDir, string mailPieceId, eVSLabelRequest eVSReq, string envelopeName, bool isReturnLabel = false)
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
                    response.TrackingCode = eVSRes.TrackingNumber;
                    response.PostageCost = eVSRes.Postage;
                }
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

        public static ShippingLabelResponse GenerateeVSPriorityExpressCoverLetter(string sysUserId, string outputDir, string mailPieceId, eVSLabelRequest eVSReq, string envelopeName, bool isReturnLabel = false)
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

        private static void ConvertLetterSizeLabel(string coverLetterPDFPath, string outputDir, string mailPieceId)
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

        public static ShippingLabelResponse GenerateUSPSIMBCoverLetter(int mailPieceId, string appCode, string coverTemplatePDFPath, string outputDir, dynamic coversheetData, bool isReturnLabel)
        {
            appCode = Config.Common_Environment == Env.Prod ? appCode : "TEST";

            ShippingLabelResponse response = new ShippingLabelResponse();

            string coverLetterPath;

            if (isReturnLabel)
            {
                coverLetterPath = Path.Combine(outputDir, string.Format("ReturnLabel_{0}.pdf", coversheetData.MailPieceId));
            }
            else
            {
                coverLetterPath = Path.Combine(outputDir, string.Format("CoverLetter_{0}.pdf", coversheetData.MailPieceId));
            }

            string imbarcodeString = string.Empty;

            if (coversheetData.IsForeignAddress == 0)
            {
                USPSIMClient client = new USPSIMClient();
                IMBarcodeInfo imbBrcode = client.GenerateIMBarcode(appCode, coversheetData.MailPieceId.ToString(), coversheetData.ToZip);

                if (imbBrcode.Status == true)
                {
                    response.TrackingCode = imbBrcode.TrackingCode;
                    imbarcodeString = imbBrcode.BarcodeString;

                    coversheetData.Add(new KeyValuePair<string, string>("USPSIMB", imbBrcode.BarcodeString));
                    coversheetData.Add(new KeyValuePair<string, string>("Barcode", imbBrcode.BarcodeString));
                    coversheetData.Add(new KeyValuePair<string, string>("FrontBarcode", $"*{imbBrcode.TrackingCode}*"));
                }
                else
                {
                    response.HasError = true;
                    response.ExceptionCode = OutComeCodes.Unknown_Error;
                    response.ExceptionDetail = "Error occured while generating IMBarcode :" + imbBrcode.ErrorMessage;
                    return response;
                }
            }
            else
            {
                coversheetData.FrontBarcode = "*" + coversheetData.MailPieceId + "*";
            }

            if (coverTemplatePDFPath.Contains("docx"))
            {
                try
                {
                    using (IMailPieceService mailPieceSvc = new MailPieceService())
                    {
                        coversheetData = mailPieceSvc.GetCoversheetData(mailPieceId);
                        coversheetData.USPSIMB = imbarcodeString;
                        coversheetData.Barcode = imbarcodeString;
                        coversheetData.FrontBarcode = $"*{response.TrackingCode}*";
                    }

                    string base64Path = Path.Combine(Config.Core_Base64Folder);

                    PdfUtil.GenerateCoverSheet(Config.Core_CoversheetAPI, coverTemplatePDFPath, base64Path, coverLetterPath, coversheetData);

                    response.CoverLetterPath = coverLetterPath;
                }
                catch (Exception ex)
                {
                    var msg = $"Error occured while generating cover letter for MailPiece-Id : {coversheetData.MailPieceId}";
                    log.Error(msg, ex);
                    response.HasError = true;
                    response.ExceptionCode = OutComeCodes.Unknown_Error;
                    response.ExceptionDetail = msg;
                    return response;
                }
            }
            else
            {
                try
                {
                    PdfUtil.PdfFormFiller(coverTemplatePDFPath, coverLetterPath, coversheetData);

                    if (!File.Exists(coverLetterPath))
                    {
                        response.HasError = true;
                        response.ExceptionCode = OutComeCodes.Unknown_Error;
                        response.ExceptionDetail = "Unable to generate cover letter.";
                        return response;
                    }

                    response.CoverLetterPath = coverLetterPath;
                }
                catch (Exception ex)
                {
                    var msg = $"Error occured while generating cover letter for MailPiece-Id : {coversheetData.MailPieceId}";
                    log.Error(msg, ex);
                    response.HasError = true;
                    response.ExceptionCode = OutComeCodes.Unknown_Error;
                    response.ExceptionDetail = msg;
                    return response;
                }
            }

            return response;
        }

        public static eVSLabelRequest GenerateEVSLabelRequest(ShippingLabelInformation recipientInformation, ShippingLabelInformation returnRecipientInformation, AM.USPSLib.ServiceType serviceType)
        {
            eVSLabelRequest eVSReq = new eVSLabelRequest();
            //General settings
            eVSReq.AllowNonCleansedDestAddr = true;
            eVSReq.AllowNonCleansedOriginAddr = true;
            eVSReq.ServiceType = serviceType;
            eVSReq.Container = Container.FLAT_RATE_ENVELOPE;
            eVSReq.ShipDate = recipientInformation.EffectiveReceivedOn;
            eVSReq.ReceiptOption = ReceiptOption.SEPARATE_PAGE;
            eVSReq.WeightInOunces = "48";
            eVSReq.ImageType = ImageType.PDF;
            eVSReq.POZipCode = "75099";
            eVSReq.SenderName = recipientInformation.ClientName;

            if (Config.Common_LandscapeUSPSLabels.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Any(e => e.ToUpper() == recipientInformation.EnvelopeName.ToUpper()))
            {
                eVSReq.LabelParameters = new LabelParameters() { Sequence = new LabelSequence() { PackageNumber = 1, TotalPackages = 1 }, Size = LabelSize.SEPARATECONTINUEPAGE };
            }
            else
            {
                if (recipientInformation.AddressType.Contains(AddressType.Military.ToString()))
                    eVSReq.LabelParameters = new LabelParameters() { Sequence = new LabelSequence() { PackageNumber = 1, TotalPackages = 1 }, Size = LabelSize.LABEL4X6L };
                else
                    eVSReq.LabelParameters = new LabelParameters() { XCoordinate = 450, YCoordinate = 500, Sequence = new LabelSequence() { PackageNumber = 1, TotalPackages = 1 }, Size = LabelSize.LABEL4X6P };
            }


            // From Address
            eVSReq.CustomerRefNo = recipientInformation.MailPieceId;

            #region From Address
            if (!string.IsNullOrWhiteSpace(returnRecipientInformation.RecipientFirstName) && returnRecipientInformation.RecipientFirstName.TrimIfNotNull().WordCount() == 2)
            {
                eVSReq.FromName = returnRecipientInformation.RecipientFirstName.TrimIfNotNull();
                if ($"{returnRecipientInformation.RecipientLastName.TrimIfNotNull()} {returnRecipientInformation.RecipientOrganization.TrimIfNotNull()}".Trim().Length > 50)
                {
                    eVSReq.FromFirm = $"{returnRecipientInformation.RecipientLastName.TrimIfNotNull()} {returnRecipientInformation.RecipientOrganization.TrimIfNotNull()}".Trim().Substring(0, 50);
                }
                else
                {
                    eVSReq.FromFirm = $"{returnRecipientInformation.RecipientLastName.TrimIfNotNull()} {returnRecipientInformation.RecipientOrganization.TrimIfNotNull()}".Trim();
                }

            }
            else
            {
                if ($"{returnRecipientInformation.RecipientFirstName.TrimIfNotNull()} {returnRecipientInformation.RecipientLastName.TrimIfNotNull()} {returnRecipientInformation.RecipientOrganization.TrimIfNotNull()}".Trim().Length > 50)
                    eVSReq.FromFirm = $"{returnRecipientInformation.RecipientFirstName.TrimIfNotNull()} {returnRecipientInformation.RecipientLastName.TrimIfNotNull()} {returnRecipientInformation.RecipientOrganization.TrimIfNotNull()}".Trim().Substring(0, 50);
                else
                    eVSReq.FromFirm = $"{returnRecipientInformation.RecipientFirstName.TrimIfNotNull()} {returnRecipientInformation.RecipientLastName.TrimIfNotNull()} {returnRecipientInformation.RecipientOrganization.TrimIfNotNull()}".Trim();
            }

            eVSReq.FromAptOrSuiteorOther = returnRecipientInformation.RecipientOptionalAddressAppOrSuit;
            eVSReq.FromStreetAddress = (returnRecipientInformation.RecipientStreet + " " + returnRecipientInformation.RecipientOptionalAddressLine1BelowStreet).Trim();
            if (String.IsNullOrWhiteSpace(eVSReq.FromName) && String.IsNullOrWhiteSpace(eVSReq.FromFirm))
            {
                eVSReq.FromFirm = returnRecipientInformation.ClientName;
            }

            eVSReq.FromCity = returnRecipientInformation.RecipientCity;
            eVSReq.FromState = returnRecipientInformation.RecipientState;
            eVSReq.FromZip4 = returnRecipientInformation.RecipientZip.SeparateZip4And5(4);
            eVSReq.FromZip5 = returnRecipientInformation.RecipientZip.SeparateZip4And5(5);
            eVSReq.FromPhone = string.IsNullOrWhiteSpace(returnRecipientInformation.RecipientPhone) ? new string('0', 10) : returnRecipientInformation.RecipientPhone.RemoveFormatting();

            #endregion
            // To Address

            if (!string.IsNullOrWhiteSpace(recipientInformation.RecipientFirstName) && recipientInformation.RecipientFirstName.TrimIfNotNull().WordCount() == 2)
            {
                eVSReq.ToName = recipientInformation.RecipientFirstName.TrimIfNotNull();
                if ($"{recipientInformation.RecipientLastName.TrimIfNotNull()} {recipientInformation.RecipientOrganization.TrimIfNotNull()}".Trim().Length > 50)
                {
                    eVSReq.ToFirm = $"{recipientInformation.RecipientLastName.TrimIfNotNull()} {recipientInformation.RecipientOrganization.TrimIfNotNull()}".Trim().Substring(0, 50);
                }
                else
                {
                    eVSReq.ToFirm = $"{recipientInformation.RecipientLastName.TrimIfNotNull()} {recipientInformation.RecipientOrganization.TrimIfNotNull()}".Trim();
                }

            }
            else
            {
                if ($"{recipientInformation.RecipientFirstName.TrimIfNotNull()} {recipientInformation.RecipientLastName.TrimIfNotNull()} {recipientInformation.RecipientOrganization.TrimIfNotNull()}".Trim().Length > 50)
                    eVSReq.ToFirm = $"{recipientInformation.RecipientFirstName.TrimIfNotNull()} {recipientInformation.RecipientLastName.TrimIfNotNull()} {recipientInformation.RecipientOrganization.TrimIfNotNull()}".Trim().Substring(0, 50);
                else
                    eVSReq.ToFirm = $"{recipientInformation.RecipientFirstName.TrimIfNotNull()} {recipientInformation.RecipientLastName.TrimIfNotNull()} {recipientInformation.RecipientOrganization.TrimIfNotNull()}".Trim();
            }

            eVSReq.ToAptOrSuiteorOther = recipientInformation.RecipientOptionalAddressAppOrSuit;
            eVSReq.ToStreetAddress = (recipientInformation.RecipientStreet + " " + recipientInformation.RecipientOptionalAddressLine1BelowStreet).Trim();
            eVSReq.ToCity = recipientInformation.RecipientCity;
            eVSReq.ToState = recipientInformation.RecipientState;
            eVSReq.ToZip4 = recipientInformation.RecipientZip.SeparateZip4And5(4);
            eVSReq.ToZip5 = recipientInformation.RecipientZip.SeparateZip4And5(5);
            eVSReq.ToPhone = string.IsNullOrWhiteSpace(recipientInformation.RecipientPhone) ? new string('0', 10) : recipientInformation.RecipientPhone.RemoveFormatting();

            //Based on address types needs to specify some custom changes in request
            eVSReq.POBox = recipientInformation.AddressType.Contains(AddressType.POBOX.ToString());

            if (recipientInformation.AddressType.Contains(AddressType.Military.ToString()) || recipientInformation.AddressType.Contains(AddressType.Territory.ToString()))
            {
                eVSCustomsFormsData customesData = new eVSCustomsFormsData()
                {
                    ShippingContents = new List<ItemDetail>()
                    {
                        new ItemDetail()
                        {
                            CountryOfOrigin = "United States", Description = "Loan Document", Quantity = 1, NetPounds = 3, NetOunces = 0, Value = 10
                        }
                    },
                    CustomsContentType = CustomsContentType.DOCUMENTS
                };

                eVSReq.eVSCustomsFormsData = customesData;
            }

            return eVSReq;
        }

        public static string CheckReturnAddressType(ShippingLabelInformation retRecipientInfo, string sysUserId)
        {
            List<AddressRequest> addressRequestes = new List<AddressRequest>();
            addressRequestes.Add(new AddressRequest() { Id = retRecipientInfo.MailPieceUniqueId, StreetAddress = retRecipientInfo.RecipientStreet + " " + retRecipientInfo.RecipientOptionalAddressLine1BelowStreet, City = retRecipientInfo.RecipientCity, State = retRecipientInfo.RecipientState, Zip4 = retRecipientInfo.RecipientZip.SeparateZip4And5(4), Zip5 = retRecipientInfo.RecipientZip.SeparateZip4And5(5) });

            VerifierAddressRequest verifierAddRequest = new VerifierAddressRequest() { AddressRequests = addressRequestes };
            VerifierAddressResponse verifierAddResponse;

            using (IUSPSService uspsSvc = new USPSService())
            {
                verifierAddResponse = uspsSvc.VerifyAddressAsync(sysUserId, verifierAddRequest).Result;
            }

            if (verifierAddResponse != null)
            {
                //if any error at VerifierAddressResponse level then throw unexpected error and exit from loop
                if (verifierAddResponse.HasError)
                {
                    log.Error($"Error occured while validating return address for MP-Id {retRecipientInfo.MailPieceId}");
                    return null;
                }

                return verifierAddResponse.AddressResponses == null ? null : string.Join(",", verifierAddResponse.AddressResponses.FirstOrDefault().AddressTypes);
            }
            return null;
        }
    }
}
