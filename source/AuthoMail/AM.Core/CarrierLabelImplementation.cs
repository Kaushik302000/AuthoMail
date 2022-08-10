using AM.Entities;
using AM.Lib;
using AM.Services;
using AM.USPSLib;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace AM.Core
{
    public class CarrierLabelImplementation
    {
        private static readonly log4net.ILog log = log4net.LogManager.GetLogger(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);

        private static readonly List<string> fallBackCodes = new List<string>() { "3051", "3049", "3052" };
        private static readonly List<string> fallBackDescriptions = new List<string>() { "Recipient Postal Code not found", "Recipient Postal-State Mismatch", "DPO that does not allow the requested mail service", "does not allow the requested mail service", "service not supported", "Shipper Postal Code not found" };
        private static readonly List<string> uspsKnownExceptionDescriptions = new List<string>() { "zip code you have entered is invalid", "may not exceed 50 characters", "must be specified when sending", "may not exceed 100 characters", "may not exceed 28 characters", "invalid value" };

        public ShippingLabelResponse GenerateLabel(string sysUserId, ShippingLabelInformation recipientInfo, ShippingLabelInformation returnRecipientInfo, MailBatchInfo mailBatchInfo, ShipperInformation shipperInformation, DocType originalDocType, DocType fallBackDocType1, DocType fallBackDocType2, dynamic coversheetData, bool isReturnLabel = false)
        {
            int reTrycnt = 0;

            var processingDocType = originalDocType;

            ShippingLabelResponse shippingLabelResponse = new ShippingLabelResponse();

            shippingLabelResponse.FinalDocType = originalDocType;

            while (reTrycnt < Config.Core_NoOfAttemptOnFailure)
            {
                try
                {
                    switch (processingDocType.ShippingCarrier)
                    {
                        case "USPS":
                            switch (processingDocType.ShippingServiceType)
                            {
                                case "PRIORITY_EXPRESS":
                                    var evsPriorityExp = USPSLabelRequests.GenerateEVSLabelRequest(recipientInfo, returnRecipientInfo, AM.USPSLib.ServiceType.PRIORITY_EXPRESS);

                                    shippingLabelResponse = USPSLabelRequests.GenerateeVSPriorityExpressCoverLetter(sysUserId, mailBatchInfo.PnSRequestPath, recipientInfo.MailPieceId, evsPriorityExp, recipientInfo.EnvelopeName, isReturnLabel);

                                    if (!shippingLabelResponse.HasError)
                                    {
                                        shippingLabelResponse.FinalDocType = processingDocType;
                                        break;
                                    }
                                    else if (shippingLabelResponse.HasError && uspsKnownExceptionDescriptions.Any(desc => shippingLabelResponse.ExceptionDetail.ToLower().Contains(desc.ToLower())))
                                    {
                                        //Known error so break from while loop and error out record
                                        log.Error($"MailPieceId : {recipientInfo.MailPieceId}, {shippingLabelResponse.HasError} , {shippingLabelResponse.ExceptionCode} , {shippingLabelResponse.ExceptionDetail}");
                                        break;
                                    }
                                    else if (shippingLabelResponse.HasError && (fallBackCodes.Any(code => code == shippingLabelResponse.ExceptionCode) || fallBackDescriptions.Any(desc => shippingLabelResponse.ExceptionDetail.ToLower().Contains(desc.ToLower()))))
                                    {
                                        var msg = $"USPS Priority Express is not supporting shipping to provided address for MailPieceId : {recipientInfo.MailPieceId} with Error :{shippingLabelResponse.ExceptionDetail}. So AM is doing fallback to other shipping service.";
                                        log.Error(msg);

                                        if (fallBackDocType1 == null)
                                        {
                                            //Consider as an Error Because system didn't find Fallback document type apart from USPS Priority
                                            msg = $"USPS Priority is not configured for MailPieceId : {recipientInfo.MailPieceId} with Error :{shippingLabelResponse.ExceptionDetail}.";
                                            log.Debug(msg);
                                            break;
                                        }

                                        using (IDocTypeService docTypeSvc = new DocTypeService())
                                        {
                                            processingDocType = docTypeSvc.GetFallBackDocType(mailBatchInfo.Client.Id, fallBackDocType1.Id, recipientInfo.EffectiveReceivedOn, fallBackDocType1.ShippingCarrier, fallBackDocType1.ShippingServiceType, int.Parse(recipientInfo.MailPieceId));
                                        }

                                        shippingLabelResponse = GenerateLabel(sysUserId, recipientInfo, returnRecipientInfo, mailBatchInfo, shipperInformation, processingDocType, null, null, isReturnLabel);

                                        if (!shippingLabelResponse.HasError)
                                        {
                                            shippingLabelResponse.FinalDocType = processingDocType;
                                            break;
                                        }
                                        //else if (shippingLabelResponse.HasError || uspsKnownExceptionDescriptions.Any(desc => shippingLabelResponse.ExceptionDetail.ToLower().Contains(desc.ToLower())) || fallBackDescriptions.Any(desc => shippingLabelResponse.ExceptionDetail.ToLower().Contains(desc.ToLower())))
                                        //{
                                        //    //Known error so break from while loop and error out record
                                        //    log.Error($"MailPieceId : {recipientInfo.MailPieceId}, {shippingLabelResponse.HasError} , {shippingLabelResponse.ExceptionCode} , {shippingLabelResponse.ExceptionDetail}");
                                        //    break;
                                        //}
                                        //else
                                        //{
                                        //    log.Error($"Priority Express had some unexpected error {shippingLabelResponse.ExceptionDetail}");
                                        //    System.Threading.Thread.Sleep(Config.Core_FailureAttemptInterval);
                                        //    reTrycnt++;
                                        //}
                                    }
                                    else
                                    {
                                        log.Error($"Priority Express had some unexpected error for MailPieceId {recipientInfo.MailPieceId} with Error : {shippingLabelResponse.ExceptionDetail}");
                                        System.Threading.Thread.Sleep(Config.Core_FailureAttemptInterval);
                                        reTrycnt++;
                                    }
                                    break;
                                case "PRIORITY":
                                    var evsPriority = USPSLabelRequests.GenerateEVSLabelRequest(recipientInfo, returnRecipientInfo, AM.USPSLib.ServiceType.PRIORITY);

                                    shippingLabelResponse = USPSLabelRequests.GenerateeVSPriorityExpressCoverLetter(sysUserId, mailBatchInfo.PnSRequestPath, recipientInfo.MailPieceId, evsPriority, recipientInfo.EnvelopeName, isReturnLabel);

                                    if (!shippingLabelResponse.HasError)
                                    {
                                        shippingLabelResponse.FinalDocType = processingDocType;
                                        break;
                                    }
                                    else if (shippingLabelResponse.HasError && uspsKnownExceptionDescriptions.Any(desc => shippingLabelResponse.ExceptionDetail.ToLower().Contains(desc.ToLower())))
                                    {
                                        //Known error so break from while loop and error out record
                                        log.Error($"MailPieceId : {recipientInfo.MailPieceId}, {shippingLabelResponse.HasError} , {shippingLabelResponse.ExceptionCode} , {shippingLabelResponse.ExceptionDetail}");
                                        break;
                                    }
                                    else
                                    {
                                        log.Error($"Priority had some unexpected error for MailPieceId {recipientInfo.MailPieceId} with Error : {shippingLabelResponse.ExceptionDetail}");
                                        System.Threading.Thread.Sleep(Config.Core_FailureAttemptInterval);
                                        reTrycnt++;
                                    }
                                    break;
                                case "IMB":
                                    shippingLabelResponse = USPSLabelRequests.GenerateUSPSIMBCoverLetter(int.Parse(recipientInfo.MailPieceId), recipientInfo.AppCode, recipientInfo.CoverTemplateFilePath, mailBatchInfo.AMRequestPath, coversheetData, isReturnLabel);
                                    if (!shippingLabelResponse.HasError)
                                    {
                                        shippingLabelResponse.FinalDocType = processingDocType;
                                        break;
                                    }
                                    else
                                    {
                                        log.Error($"USPS IMB had some unexpected error for MailPieceId {recipientInfo.MailPieceId} with Error : {shippingLabelResponse.ExceptionDetail}");
                                        System.Threading.Thread.Sleep(Config.Core_FailureAttemptInterval);
                                        reTrycnt++;
                                    }
                                    break;
                                default:
                                    break;
                            }
                            break;
                        case "FedEx":
                            switch (processingDocType.ShippingServiceType)
                            {
                                case "PRIORITY_OVERNIGHT":
                                    CreateFedExLabel createFedExLabel = new CreateFedExLabel();
                                    shippingLabelResponse = createFedExLabel.Create(recipientInfo, returnRecipientInfo, originalDocType, mailBatchInfo, shipperInformation, isReturnLabel);

                                    if (!shippingLabelResponse.HasError)
                                    {
                                        shippingLabelResponse.FinalDocType = processingDocType;
                                        break;
                                    }
                                    else if (shippingLabelResponse.HasError && (fallBackCodes.Any(code => code == shippingLabelResponse.ExceptionCode) || fallBackDescriptions.Any(desc => shippingLabelResponse.ExceptionDetail.ToLower().Contains(desc.ToLower()))))
                                    {
                                        var msg = $"FedEx is not supporting shipping to provided address for MailPieceId : {recipientInfo.MailPieceId} with Error :{shippingLabelResponse.ExceptionDetail}. So AM is doing fallback to other shipping carrier.";
                                        log.Error(msg);

                                        using (IDocTypeService docTypeSvc = new DocTypeService())
                                        {
                                            processingDocType = docTypeSvc.GetFallBackDocType(mailBatchInfo.Client.Id, fallBackDocType1.Id, recipientInfo.EffectiveReceivedOn, fallBackDocType1.ShippingCarrier, fallBackDocType1.ShippingServiceType, int.Parse(recipientInfo.MailPieceId));
                                        }

                                        if (processingDocType != null)
                                        {
                                            shippingLabelResponse = GenerateLabel(sysUserId, recipientInfo, returnRecipientInfo, mailBatchInfo, shipperInformation, processingDocType, null, null, isReturnLabel);

                                            if (!shippingLabelResponse.HasError)
                                            {
                                                shippingLabelResponse.FinalDocType = processingDocType;
                                                break;
                                            }
                                            else if (shippingLabelResponse.HasError && uspsKnownExceptionDescriptions.Any(desc => shippingLabelResponse.ExceptionDetail.ToLower().Contains(desc.ToLower())))
                                            {
                                                //Known error so break from while loop and error out record
                                                log.Error($"MailPieceId : {recipientInfo.MailPieceId} , {shippingLabelResponse.HasError} , {shippingLabelResponse.ExceptionCode} , {shippingLabelResponse.ExceptionDetail}");
                                                break;
                                            }
                                            else if (shippingLabelResponse.HasError && (fallBackCodes.Any(code => code == shippingLabelResponse.ExceptionCode) || fallBackDescriptions.Any(desc => shippingLabelResponse.ExceptionDetail.ToLower().Contains(desc.ToLower()))))
                                            {
                                                msg = $"USPS Priority Express is not supporting shipping to provided address for MailPieceId : {recipientInfo.MailPieceId} with Error :{shippingLabelResponse.ExceptionDetail}. So AM is doing fallback to other shipping service.";
                                                log.Error(msg);

                                                //NOTE: Here system is check for not deliverable or any other error if occure then system will fall back to USPS Priority service and try to generate label
                                                using (IDocTypeService docTypeSvc = new DocTypeService())
                                                {
                                                    processingDocType = docTypeSvc.GetFallBackDocType(mailBatchInfo.Client.Id, fallBackDocType1.Id, recipientInfo.EffectiveReceivedOn, fallBackDocType2.ShippingCarrier, fallBackDocType2.ShippingServiceType, int.Parse(recipientInfo.MailPieceId));
                                                }

                                                if (processingDocType == null)
                                                {
                                                    //Consider as an Error Because system didn't find Fallback document type apart from USPS Priority
                                                    msg = $"USPS Priority is not configured for MailPieceId : {recipientInfo.MailPieceId} with Error :{shippingLabelResponse.ExceptionDetail}.";
                                                    log.Debug(msg);
                                                    break;
                                                }

                                                shippingLabelResponse = GenerateLabel(sysUserId, recipientInfo, returnRecipientInfo, mailBatchInfo, shipperInformation, processingDocType, null, null, isReturnLabel);

                                                if (!shippingLabelResponse.HasError)
                                                {
                                                    shippingLabelResponse.FinalDocType = processingDocType;
                                                    break;
                                                }
                                                else if (shippingLabelResponse.HasError && uspsKnownExceptionDescriptions.Any(desc => shippingLabelResponse.ExceptionDetail.ToLower().Contains(desc.ToLower())) || fallBackDescriptions.Any(desc => shippingLabelResponse.ExceptionDetail.ToLower().Contains(desc.ToLower())))
                                                {
                                                    //Known error so break from while loop and error out record
                                                    log.Error($"{shippingLabelResponse.HasError} , {shippingLabelResponse.ExceptionCode} , {shippingLabelResponse.ExceptionDetail}");
                                                    break;
                                                }
                                                else
                                                {
                                                    log.Error($"MailPieceId : {recipientInfo.MailPieceId} Priority had some unexpected error {shippingLabelResponse.ExceptionDetail}");
                                                    System.Threading.Thread.Sleep(Config.Core_FailureAttemptInterval);
                                                    reTrycnt++;
                                                }
                                            }
                                            else
                                            {
                                                log.Error($"MailPieceId : {recipientInfo.MailPieceId} Priority Express had some unexpected error {shippingLabelResponse.ExceptionDetail}");
                                                System.Threading.Thread.Sleep(Config.Core_FailureAttemptInterval);
                                                reTrycnt++;
                                            }
                                        }
                                    }
                                    else
                                    {
                                        var msg = string.Format("{0}|{1}", OutComeCodes.Unknown_Error, shippingLabelResponse.ExceptionDetail);

                                        log.Error($"MailPieceId : {recipientInfo.MailPieceId} FedEx had some unexpected error {shippingLabelResponse.ExceptionDetail}");

                                        Thread.Sleep(Config.Core_FailureAttemptInterval);

                                        reTrycnt++;

                                        MailUtility.SendUnexpectedExceptionEmail(Config.Monitor_Exception_Email_To, Config.Monitor_Exception_Email_Cc, $"{Config.Common_Environment} : {Config.Monitor_ExceptionEmail_Subject}", $"Error occured while generating FedEx label for MailPiece Id {recipientInfo.MailPieceId}<br/> System will try again...<br/>{msg}");
                                    }
                                    break;
                                default:
                                    break;
                            }
                            break;
                        default:
                            break;
                    }
                }
                catch (Exception ex)
                {
                    log.Error($"Error occured while processing Mail-Piece Id {recipientInfo.MailPieceId}", ex);
                }
            }

            if ((processingDocType.ShippingCarrier == "FedEx" && processingDocType.ShippingServiceType == "PRIORITY_OVERNIGHT") && shippingLabelResponse.HasError && (shippingLabelResponse.ExceptionCode.Contains("General Failure") || shippingLabelResponse.ExceptionDetail.Contains("General Failure") || shippingLabelResponse.ExceptionDetail.Contains("unavailable") || shippingLabelResponse.ExceptionDetail.Contains("Fault") || shippingLabelResponse.ExceptionDetail.Contains("request channel timed out")))
            {
                var msg = $"FedEx is down for supporting shipping to provided address for MailPieceId : {recipientInfo.MailPieceId} with Error :{shippingLabelResponse.ExceptionDetail}. So AM is doing fallback to other shipping carrier.";

                log.Error(msg);

                reTrycnt = 0;

                while (reTrycnt < Config.Core_NoOfAttemptOnFailure)
                {
                    using (IDocTypeService docTypeSvc = new DocTypeService())
                    {
                        processingDocType = docTypeSvc.GetFallBackDocType(mailBatchInfo.Client.Id, fallBackDocType1.Id, recipientInfo.EffectiveReceivedOn, fallBackDocType1.ShippingCarrier, fallBackDocType1.ShippingServiceType, int.Parse(recipientInfo.MailPieceId));
                    }

                    if (processingDocType == null)
                    {
                        //Consider as an Error Because system didn't find Fallback document type apart from USPS Priority
                        msg = $"There is no fall back document types configured for MailPieceId : {recipientInfo.MailPieceId}.";
                        log.Error(msg);
                        break;
                    }

                    if (processingDocType != null)
                    {
                        shippingLabelResponse = GenerateLabel(sysUserId, recipientInfo, returnRecipientInfo, mailBatchInfo, shipperInformation, processingDocType, null, null, isReturnLabel);

                        if (!shippingLabelResponse.HasError)
                        {
                            shippingLabelResponse.FinalDocType = processingDocType;
                            break;
                        }
                        else if (shippingLabelResponse.HasError && uspsKnownExceptionDescriptions.Any(desc => shippingLabelResponse.ExceptionDetail.ToLower().Contains(desc.ToLower())))
                        {
                            //Known error so break from while loop and error out record
                            log.Error($"MailPieceId : {recipientInfo.MailPieceId} , {shippingLabelResponse.HasError} , {shippingLabelResponse.ExceptionCode} , {shippingLabelResponse.ExceptionDetail}");
                            break;
                        }
                        else if (shippingLabelResponse.HasError && (fallBackCodes.Any(code => code == shippingLabelResponse.ExceptionCode) || fallBackDescriptions.Any(desc => shippingLabelResponse.ExceptionDetail.ToLower().Contains(desc.ToLower()))))
                        {
                            msg = $"USPS Priority Express is not supporting shipping to provided address for MailPieceId : {recipientInfo.MailPieceId} with Error :{shippingLabelResponse.ExceptionDetail}. So AM is doing fallback to other shipping service.";
                            log.Error(msg);

                            //NOTE: Here system is check for not deliverable or any other error if occure then system will fall back to USPS Priority service and try to generate label
                            using (IDocTypeService docTypeSvc = new DocTypeService())
                            {
                                processingDocType = docTypeSvc.GetFallBackDocType(mailBatchInfo.Client.Id, fallBackDocType1.Id, recipientInfo.EffectiveReceivedOn, fallBackDocType2.ShippingCarrier, fallBackDocType2.ShippingServiceType, int.Parse(recipientInfo.MailPieceId));
                            }

                            if (processingDocType == null)
                            {
                                //Consider as an Error Because system didn't find Fallback document type apart from USPS Priority
                                msg = $"USPS Priority is not configured for MailPieceId : {recipientInfo.MailPieceId} with Error :{shippingLabelResponse.ExceptionDetail}.";
                                log.Debug(msg);
                                break;
                            }

                            shippingLabelResponse = GenerateLabel(sysUserId, recipientInfo, returnRecipientInfo, mailBatchInfo, shipperInformation, processingDocType, null, null, isReturnLabel);

                            if (!shippingLabelResponse.HasError)
                            {
                                shippingLabelResponse.FinalDocType = processingDocType;
                                break;
                            }
                            else if (shippingLabelResponse.HasError && uspsKnownExceptionDescriptions.Any(desc => shippingLabelResponse.ExceptionDetail.ToLower().Contains(desc.ToLower())) || fallBackDescriptions.Any(desc => shippingLabelResponse.ExceptionDetail.ToLower().Contains(desc.ToLower())))
                            {
                                //Known error so break from while loop and error out record
                                log.Error($"{shippingLabelResponse.HasError} , {shippingLabelResponse.ExceptionCode} , {shippingLabelResponse.ExceptionDetail}");
                                break;
                            }
                            else
                            {
                                log.Error($"MailPieceId : {recipientInfo.MailPieceId} Priority had some unexpected error {shippingLabelResponse.ExceptionDetail}");
                                System.Threading.Thread.Sleep(Config.Core_FailureAttemptInterval);
                                reTrycnt++;
                            }
                        }
                        else
                        {
                            log.Error($"MailPieceId : {recipientInfo.MailPieceId} Priority Express had some unexpected error {shippingLabelResponse.ExceptionDetail}");
                            System.Threading.Thread.Sleep(Config.Core_FailureAttemptInterval);
                            reTrycnt++;
                        }
                    }
                }
            }
            return shippingLabelResponse;
        }

        public ShippingLabelResponse GenerateLastPageWithBarcode(string endPageTemplatePath, string outputDocumentPath, Dictionary<string, string> mailPieceData)
        {
            ShippingLabelResponse response = new ShippingLabelResponse();

            string endPagePDFPath = Path.Combine(outputDocumentPath, string.Format("EndPage_{0}.pdf", mailPieceData["MailPieceId"]));
            try
            {
                PdfUtil.PdfFormFiller(endPageTemplatePath, endPagePDFPath, mailPieceData);
                response.CoverLetterPath = endPagePDFPath;
            }
            catch (Exception ex)
            {
                var msg = $"Error occured while generating end page document '{Path.GetFileNameWithoutExtension(outputDocumentPath)}.pdf'";

                log.Error(msg, ex);
                response.HasError = true;
                response.ExceptionDetail = msg;
                response.ExceptionCode = OutComeCodes.Unknown_Error;
                return response;
            }

            return response;
        }
    }

    public class ShippingLabelResponse
    {
        public string CoverLetterPath { get; set; }
        public string TrackingCode { get; set; }
        public string ShippingServiceType { get; set; }
        public decimal PostageCost { get; set; }
        public int TotalPages { get; set; }
        public bool HasError { get; set; }
        public string ExceptionDetail { get; set; }
        public string ExceptionCode { get; set; }
        public DocType FinalDocType { get; set; }
        public bool IsFallBack { get; set; }
        public string FallBackShippingCarrier { get; set; }
        public string FallBackShippingServiceType { get; set; }
    }

    public class ShippingLabelInformation
    {
        #region Name & Contact Information
        public string RecipientFirstName { get; set; }
        public string RecipientMiddleName { get; set; }
        public string RecipientLastName { get; set; }
        public string RecipientOrganization { get; set; }
        public string RecipientPrefix { get; set; }
        public string RecipientSuffix { get; set; }
        public string RecipientPhone { get; set; }
        public string RecipientEmailAddress { get; set; }
        #endregion

        #region Address Information
        public string RecipientOptionalAddressLine1AboveStreet { get; set; }
        public string RecipientOptionalAddressLine2AboveStreet { get; set; }
        public string RecipientStreet { get; set; }
        public string RecipientOptionalAddressAppOrSuit { get; set; }
        public string RecipientOptionalAddressLine1BelowStreet { get; set; }
        public string RecipientOptionalAddressLine2BelowStreet { get; set; }
        public string RecipientCity { get; set; }
        public string RecipientState { get; set; }
        public string RecipientZip { get; set; }
        public string RecipientCountry { get; set; }
        #endregion

        #region Extra Information
        public string MailPieceId { get; set; }
        public string AppCode { get; set; }
        public string ClientName { get; set; }
        public string FileName { get; set; }
        public DateTime EffectiveReceivedOn { get; set; }
        public string AddressType { get; set; }
        public string LoanNumber { get; set; }
        public string EnvelopeName { get; set; }
        public string CoverTemplateFilePath { get; set; }
        #endregion

        #region SLA & PnS Related Information
        public MailPieceSLAInfo mailPieceSLAInfo { get; set; }
        #endregion
    }

    public class MailPieceSLAInfo
    {
        public int DocTypeId { get; set; }
        public int PrintTrailId { get; set; }
        public int PnSConfigDetailId { get; set; }
        public DateTime EffectiveReceivedOnEst { get; set; }
        public DateTime DueDate { get; set; }
        public int ShipperId { get; set; }
        public string PrintLocation { get; set; }
        public DateTime StdSubmissionTime { get; set; }
        public DateTime MaxSubmissionTime { get; set; }
        public string EnvelopeName { get; set; }
    }
}
