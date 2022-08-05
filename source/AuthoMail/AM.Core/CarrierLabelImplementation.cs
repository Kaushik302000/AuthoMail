using AM.Entities;
using AM.Lib;
using AM.Services;
using AM.USPSLib;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace AM.Core
{
    public class CarrierLabelImplementation
    {
        private static readonly log4net.ILog log = log4net.LogManager.GetLogger(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);

        private static readonly List<string> fallBackCodes = new List<string>() { "3051", "3049", "3052" };
        private static readonly List<string> fallBackDescriptions = new List<string>() { "Recipient Postal Code not found", "Recipient Postal-State Mismatch", "DPO that does not allow the requested mail service", "does not allow the requested mail service", "service not supported" };
        private static readonly List<string> returnfallBackDescriptions = new List<string>() { "Shipper Postal Code not found" };
        private static readonly List<string> fedExExceptionCodes = new List<string>() { "3022", "1000", "2998", "Unknown_Error" };
        private static readonly List<string> fedExExceptionDescriptions = new List<string>() { "General Failure" };
        private static readonly List<string> uspsExceptionCodes = new List<string>() { "80040B18", "Unknown_Error" };
        private static readonly List<string> uspsExceptionDescriptions = new List<string>() { "error has occurred with the service", "connected party did not properly respond", "existing connection was forcibly closed", "contact the system administrator", "an unexpected system error has occurred", "underlying connection was closed" };
        private static readonly List<string> uspsKnownExceptionDescriptions = new List<string>() { "zip code you have entered is invalid", "may not exceed 50 characters", "must be specified when sending", "may not exceed 100 characters", "may not exceed 28 characters", "invalid value" };

        public ShippingLabelResponse GenerateLabel(string sysUserId, ShippingLabelInformation recipientInfo, ShippingLabelInformation returnRecipientInfo, MailBatchInfo mailBatchInfo, ShipperInformation shipperInformation, DocType originalDocType, DocType fallBackDocType1, DocType fallBackDocType2, bool isReturnLabel = false)
        {
            int reTrycnt = 0;

            var processingDocType = originalDocType;

            ShippingLabelResponse shippingLabelResponse = new ShippingLabelResponse();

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
                                            processingDocType = docTypeSvc.GetFallBackDocTypeByPnSConfigId(mailBatchInfo.Client.Id, fallBackDocType1.Id, recipientInfo.EffectiveReceivedOn, fallBackDocType1.ShippingCarrier, fallBackDocType1.ShippingServiceType, int.Parse(recipientInfo.MailPieceId));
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
                                    shippingLabelResponse = USPSLabelRequests.GenerateUSPSIMBCoverLetter(recipientInfo.AppCode, recipientInfo.CoverTemplateFilePath, mailBatchInfo.AMRequestPath, null, isReturnLabel);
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
                                        break;
                                    }
                                    else if (shippingLabelResponse.HasError && (fallBackCodes.Any(code => code == shippingLabelResponse.ExceptionCode) || fallBackDescriptions.Any(desc => shippingLabelResponse.ExceptionDetail.ToLower().Contains(desc.ToLower()))))
                                    {
                                        var msg = $"FedEx is not supporting shipping to provided address for MailPieceId : {recipientInfo.MailPieceId} with Error :{shippingLabelResponse.ExceptionDetail}. So AM is doing fallback to other shipping carrier.";
                                        log.Error(msg);

                                        using (IDocTypeService docTypeSvc = new DocTypeService())
                                        {
                                            processingDocType = docTypeSvc.GetFallBackDocTypeByPnSConfigId(mailBatchInfo.Client.Id, fallBackDocType1.Id, recipientInfo.EffectiveReceivedOn, fallBackDocType1.ShippingCarrier, fallBackDocType1.ShippingServiceType, int.Parse(recipientInfo.MailPieceId));
                                        }

                                        if (processingDocType != null)
                                        {

                                        }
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
            return shippingLabelResponse;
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
    }
}
