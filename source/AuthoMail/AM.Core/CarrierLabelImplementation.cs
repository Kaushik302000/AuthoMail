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

        public ShippingLabelResponse GenerateLabel(ShipperInformation shipperInformation, DocType docType)
        {
            int reTrycnt = 0;
            while (reTrycnt < Config.Core_NoOfAttemptOnFailure)
            {

            }
            return null;
        }

        public ShippingLabelResponse GenerateFedExLabel(DocType docTypeInfo, MailBatchInfo mailBatchInfo)
        {
            using (ICommonService commonSvc = new CommonService())
            using (IFedExService fedExSvc = new FedExService())
            {
                FedExAccountInfo fedExAccInfo = fedExSvc.GetFedExAccountDetailsByAccountCode(docTypeInfo.ShippingAccountCode);
                ShipperInformation shipperInfo = commonSvc.GetShipperInformationByPrintLocation(mailPiece.PrintLocation, mailPiece.PrintTrailId.Value);

            }
            return null;
        }

        private static eVSLabelRequest GenerateEVSLabelRequest(ShippingLabelInformation recipientInformation, ShippingLabelInformation returnRecipientInformation, string clientName, AM.USPSLib.ServiceType serviceType)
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
            eVSReq.SenderName = clientName;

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
        #endregion
    }
}
