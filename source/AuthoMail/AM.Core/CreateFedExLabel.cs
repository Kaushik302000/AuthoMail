using AM.Core.ShipWebServiceRef;
using AM.Entities;
using AM.Services;
using AM.Lib;
using iTextSharp.text;
using iTextSharp.text.pdf;
using log4net;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Mail;
using System.ServiceModel;
using System.Text;
using System.Threading.Tasks;
using System.Net;

namespace AM.Core
{
    class CreateFedExLabel
    {
        private static readonly ILog log = LogManager.GetLogger(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);

        public string GeneratedFedExLabelPath { get; private set; }

        public ShippingLabelResponse Create(ShippingLabelInformation recipientInfo, ShippingLabelInformation retRecipientInfo, DocType docType, MailBatchInfo mbi, ShipperInformation shipperInfo, bool isReturnLabel = false)
        {
            ShippingLabelResponse response = new ShippingLabelResponse();

            FedExAccountInfo fedExAccountInfo;
            using (IFedExService fedExSvc = new FedExService())
            {
                fedExAccountInfo = fedExSvc.GetFedExAccountDetailsByAccountCode(docType.ShippingAccountCode);
            }

            //Here we are assigning No_Error because if we have any general failure or end point exception then we are trying again.

            ProcessShipmentRequest request = CreateShipmentRequest(recipientInfo, retRecipientInfo, fedExAccountInfo, docType, shipperInfo, isReturnLabel);

            // Initialize the service
            ShipPortTypeClient service = new ShipPortTypeClient();

            // For production account we always need to use production URL. Devang sir clarified that until the shipping label barcode is scanned by FedEx we will not get billed. So, if needed for UAT also we can use production URL.

            service.Endpoint.Address = new EndpointAddress(Config.Core_FedExService);

            try
            {
                ServicePointManager.Expect100Continue = true;
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Ssl3 | SecurityProtocolType.Tls | SecurityProtocolType.Tls11 | SecurityProtocolType.Tls12;
                // Call the ship web service passing in a shipment request and returning a shipment reply
                ProcessShipmentReply reply = service.processShipment(request);
                // check if the call was successful
                if ((reply.HighestSeverity != NotificationSeverityType.ERROR) && (reply.HighestSeverity != NotificationSeverityType.FAILURE))
                {
                    GenerateShipmentLabel(reply, mbi, ref response);
                }
                else
                {
                    //If we get saturday delivery failed then we just remove that special handling parameters.
                    if (reply.Notifications[0].Code == "8272" || reply.Notifications[0].Message.Contains("Saturday Delivery is not allowed") || reply.Notifications[0].Message.Contains("SATURDAY_DELIVERY is not allowed"))
                    {
                        log.Error($"MailPieceId - {recipientInfo.MailPieceId} does not support saturday delivery.");

                        request.RequestedShipment.SpecialServicesRequested = null;

                        reply = service.processShipment(request);

                        if ((reply.HighestSeverity != NotificationSeverityType.ERROR) && (reply.HighestSeverity != NotificationSeverityType.FAILURE))
                        {
                            GenerateShipmentLabel(reply, mbi, ref response);
                            return response;
                        }
                    }

                    List<Notification> notificaitons = new List<Notification>(reply.Notifications);

                    StringBuilder sbMessages = new StringBuilder($"MailPiece Id : {recipientInfo.MailPieceId} Error occurred while generating FedEx label for client {mbi.Client.AppCode} and {recipientInfo.LoanNumber}<br/>");
                    notificaitons.ForEach(n => sbMessages = sbMessages.AppendLine(n.Message));

                    log.Error(sbMessages.ToString());

                    response.HasError = true;
                    response.CoverLetterPath = "";
                    response.ExceptionCode = reply.Notifications[0].Code;
                    response.ExceptionDetail = reply.Notifications[0].Message;
                }
            }
            catch (Exception ex)
            {
                var error = $"Error occured while generating FedEx label for MailPieceId : {recipientInfo.MailPieceId} And Exception : {ex}";
                log.Error(error);

                SendUnexpectedExceptionEmail(error);

                response.HasError = true;
                response.CoverLetterPath = "";
                response.ExceptionCode = OutComeCodes.Unknown_Error;
                response.ExceptionDetail = string.Format("{0}|{1}", OutComeCodes.Unknown_Error, ex.Message);
            }

            return response;
        }

        private void SendUnexpectedExceptionEmail(string exception)
        {
            try
            {
                using (SmtpClient smtpClient = new SmtpClient())
                {
                    using (MailMessage msg = new MailMessage())
                    {
                        msg.IsBodyHtml = true;
                        msg.To.Add(Config.Monitor_Exception_Email_To);
                        msg.CC.Add(Config.Monitor_Exception_Email_Cc);
                        msg.Subject = "{0} : {1}".Fill(Config.Common_Environment, Config.Monitor_ExceptionEmail_Subject);
                        msg.Priority = MailPriority.High;
                        msg.Body = "Unexpected exception occured during generating FedEx label :" + Environment.NewLine + exception;
                        smtpClient.Send(msg);
                    }
                }
            }
            catch (Exception ex)
            {
                log.Error(ex);
            }
        }

        private ProcessShipmentRequest CreateShipmentRequest(ShippingLabelInformation recipientInfo, ShippingLabelInformation retRecipientInfo, FedExAccountInfo fedExAccInfo, DocType docType, ShipperInformation shipperInfo, bool isReturnLabel)
        {
            // Build the ShipmentRequest
            ProcessShipmentRequest shipRequest = new ProcessShipmentRequest();

            SetShipmentDetails(shipRequest, recipientInfo, retRecipientInfo, fedExAccInfo, docType, shipperInfo, isReturnLabel);

            SetPackageLineItems(shipRequest, recipientInfo);

            if (!string.IsNullOrEmpty(docType.ShippingSpecialService))
            {
                SetSpecialServiceRequestLineItems(shipRequest, docType.ShippingSpecialService, recipientInfo.EffectiveReceivedOn);
            }
            return shipRequest;
        }

        private void SetShipmentDetails(ProcessShipmentRequest request, ShippingLabelInformation recipientInfo, ShippingLabelInformation retRecipientInfo, FedExAccountInfo fedExAccInfo, DocType docType, ShipperInformation shipperInfo, bool isReturnLabel)
        {
            request.WebAuthenticationDetail = new WebAuthenticationDetail();
            request.WebAuthenticationDetail.UserCredential = new WebAuthenticationCredential();
            request.WebAuthenticationDetail.UserCredential.Key = fedExAccInfo.WebAuthenticationKey;
            request.WebAuthenticationDetail.UserCredential.Password = fedExAccInfo.WebAuthenticationPassword; // Replace "XXX" with the Password
            //
            request.ClientDetail = new ClientDetail();
            request.ClientDetail.AccountNumber = fedExAccInfo.AccountNumber; // Replace "XXX" with the client's account number
            request.ClientDetail.MeterNumber = fedExAccInfo.MeterNumber; // Replace "XXX" with the client's meter number

            request.TransactionDetail = new TransactionDetail();
            request.TransactionDetail.CustomerTransactionId = recipientInfo.MailPieceId; // The client will get the same value back in the response
            //
            request.Version = new VersionId(); // WSDL version information, value is automatically set from wsdl
            //          
            request.RequestedShipment = new RequestedShipment();
            request.RequestedShipment.ShipTimestamp = recipientInfo.EffectiveReceivedOn; // Ship date and time
            request.RequestedShipment.DropoffType = DropoffType.REGULAR_PICKUP;

            if (isReturnLabel)
                request.RequestedShipment.ServiceType = docType.ReturnShippingServiceType.ToString();
            else
                request.RequestedShipment.ServiceType = docType.ShippingServiceType.ToString();

            // For FedEx GROUND packages the packaging type must be "YOUR_PACKAGING".
            if (request.RequestedShipment.ServiceType == ShippingServiceType.FEDEX_GROUND.ToString() || request.RequestedShipment.ServiceType == ShippingServiceType.GROUND_HOME_DELIVERY.ToString())
            {
                request.RequestedShipment.PackagingType = "YOUR_PACKAGING";
            }
            else
            {
                request.RequestedShipment.PackagingType = "FEDEX_ENVELOPE";
            }

            // Packaging type FEDEX_BOK, FEDEX_PAK, FEDEX_TUBE, YOUR_PACKAGING, ...
            request.RequestedShipment.TotalWeight = new Weight(); // Total weight information
            request.RequestedShipment.TotalWeight.Value = 1.0M;
            request.RequestedShipment.TotalWeight.Units = WeightUnits.LB;
            request.RequestedShipment.RateRequestTypes = new RateRequestType[1] { RateRequestType.LIST }; // Rate types requested LIST, MULTIWEIGHT, ...
            request.RequestedShipment.PackageCount = "1";

            SetSender(request, shipperInfo, recipientInfo, isReturnLabel);
            //
            SetRecipient(request, recipientInfo, retRecipientInfo, docType, isReturnLabel);
            //
            SetPayment(request, fedExAccInfo);
            //
            SetLabelDetails(request, recipientInfo, retRecipientInfo, isReturnLabel);
        }

        private void SetSender(ProcessShipmentRequest request, ShipperInformation shipperInfo, ShippingLabelInformation recipientInfo, bool isReturnLabel)
        {
            if (isReturnLabel)
            {
                request.RequestedShipment.Shipper = new Party(); // Sender information
                request.RequestedShipment.Shipper.Contact = new Contact();
                request.RequestedShipment.Shipper.Contact.PersonName = $"{recipientInfo.RecipientFirstName} {recipientInfo.RecipientLastName}";
                request.RequestedShipment.Shipper.Contact.CompanyName = recipientInfo.RecipientOrganization;
                request.RequestedShipment.Shipper.Contact.PhoneNumber = "0000000000";
                request.RequestedShipment.Shipper.Address = new ShipWebServiceRef.Address();
                request.RequestedShipment.Shipper.Address.StreetLines = new string[] { recipientInfo.RecipientStreet, recipientInfo.RecipientOptionalAddressLine1BelowStreet, recipientInfo.RecipientOptionalAddressLine2BelowStreet };

                request.RequestedShipment.Shipper.Address.City = recipientInfo.RecipientCity;
                request.RequestedShipment.Shipper.Address.StateOrProvinceCode = recipientInfo.RecipientState;
                request.RequestedShipment.Shipper.Address.PostalCode = recipientInfo.RecipientZip;
                request.RequestedShipment.Shipper.Address.CountryCode = Config.Core_CountryCode;
            }
            else
            {
                request.RequestedShipment.Shipper = new Party(); // Sender information
                request.RequestedShipment.Shipper.Contact = new Contact();
                request.RequestedShipment.Shipper.Contact.PersonName = shipperInfo.PrintVendorName;
                request.RequestedShipment.Shipper.Contact.CompanyName = shipperInfo.PrintVendorName;
                request.RequestedShipment.Shipper.Contact.PhoneNumber = "0000000000";
                request.RequestedShipment.Shipper.Address = new ShipWebServiceRef.Address();
                request.RequestedShipment.Shipper.Address.StreetLines = new string[] { shipperInfo.PrintVendorStreet };

                request.RequestedShipment.Shipper.Address.City = shipperInfo.PrintVendorCity;
                request.RequestedShipment.Shipper.Address.StateOrProvinceCode = shipperInfo.PrintVendorState;
                request.RequestedShipment.Shipper.Address.PostalCode = shipperInfo.PrintVendorZip;
                request.RequestedShipment.Shipper.Address.CountryCode = Config.Core_CountryCode;
            }
        }

        private void SetRecipient(ProcessShipmentRequest request, ShippingLabelInformation recipientInfo, ShippingLabelInformation retRecipientInfo, DocType docType, bool isReturnLabel)
        {
            if (isReturnLabel)
            {
                request.RequestedShipment.Recipient = new Party(); // Recipient information
                request.RequestedShipment.Recipient.Contact = new Contact();
                request.RequestedShipment.Recipient.Contact.PersonName = $"{retRecipientInfo.RecipientFirstName} {retRecipientInfo.RecipientLastName}";
                request.RequestedShipment.Recipient.Contact.CompanyName = retRecipientInfo.RecipientOrganization;
                request.RequestedShipment.Recipient.Contact.PhoneNumber = string.IsNullOrEmpty(retRecipientInfo.RecipientPhone) ? "0000000000" : "+1" + retRecipientInfo.RecipientPhone;
                request.RequestedShipment.Recipient.Address = new ShipWebServiceRef.Address();
                request.RequestedShipment.Recipient.Address.StreetLines = new string[] { retRecipientInfo.RecipientStreet, retRecipientInfo.RecipientOptionalAddressLine1BelowStreet, retRecipientInfo.RecipientOptionalAddressLine2BelowStreet };
                request.RequestedShipment.Recipient.Address.City = retRecipientInfo.RecipientCity;
                request.RequestedShipment.Recipient.Address.StateOrProvinceCode = retRecipientInfo.RecipientState;// This always has to be a 2 letter code.
                request.RequestedShipment.Recipient.Address.PostalCode = retRecipientInfo.RecipientZip;
                request.RequestedShipment.Recipient.Address.CountryCode = Config.Core_CountryCode;
                request.RequestedShipment.Recipient.Address.Residential = true;
            }
            else
            {
                request.RequestedShipment.Recipient = new Party(); // Recipient information
                request.RequestedShipment.Recipient.Contact = new Contact();
                request.RequestedShipment.Recipient.Contact.PersonName = $"{recipientInfo.RecipientFirstName} {recipientInfo.RecipientLastName}";
                request.RequestedShipment.Recipient.Contact.CompanyName = recipientInfo.RecipientOrganization;
                request.RequestedShipment.Recipient.Contact.PhoneNumber = string.IsNullOrEmpty(recipientInfo.RecipientPhone) ? "0000000000" : "+1" + recipientInfo.RecipientPhone;
                request.RequestedShipment.Recipient.Address = new ShipWebServiceRef.Address();
                request.RequestedShipment.Recipient.Address.StreetLines = new string[] { recipientInfo.RecipientStreet, recipientInfo.RecipientOptionalAddressLine1BelowStreet, recipientInfo.RecipientOptionalAddressLine2BelowStreet };
                request.RequestedShipment.Recipient.Address.City = recipientInfo.RecipientCity;
                request.RequestedShipment.Recipient.Address.StateOrProvinceCode = recipientInfo.RecipientState;// This always has to be a 2 letter code.
                request.RequestedShipment.Recipient.Address.PostalCode = recipientInfo.RecipientZip;
                request.RequestedShipment.Recipient.Address.CountryCode = Config.Core_CountryCode;
                request.RequestedShipment.Recipient.Address.Residential = true;
            }

            // For FedEx GROUND_HOME_DELIVERY packages we must specify below flag.
            if (request.RequestedShipment.ServiceType == ShippingServiceType.GROUND_HOME_DELIVERY.ToString())
            {
                request.RequestedShipment.Recipient.Address.ResidentialSpecified = true;
            }
        }

        private void SetPayment(ProcessShipmentRequest request, FedExAccountInfo fedExAccInfo)
        {
            request.RequestedShipment.ShippingChargesPayment = new Payment(); // Payment information
            request.RequestedShipment.ShippingChargesPayment.PaymentType = PaymentType.SENDER;
            request.RequestedShipment.ShippingChargesPayment.Payor = new Payor();
            request.RequestedShipment.ShippingChargesPayment.Payor.ResponsibleParty = new Party();
            request.RequestedShipment.ShippingChargesPayment.Payor.ResponsibleParty.AccountNumber = fedExAccInfo.AccountNumber; // Replace "XXX" with the payor account number
            request.RequestedShipment.ShippingChargesPayment.Payor.ResponsibleParty.Address = new ShipWebServiceRef.Address();
            request.RequestedShipment.ShippingChargesPayment.Payor.ResponsibleParty.Address.CountryCode = Config.Core_CountryCode;
        }

        private void SetLabelDetails(ProcessShipmentRequest request, ShippingLabelInformation recipientInfo, ShippingLabelInformation retRecipientInfo, bool isReturnLabel)
        {
            request.RequestedShipment.LabelSpecification = new LabelSpecification(); // Label specification
            request.RequestedShipment.LabelSpecification.ImageType = ShippingDocumentImageType.PNG;
            request.RequestedShipment.LabelSpecification.ImageTypeSpecified = true;
            request.RequestedShipment.LabelSpecification.LabelFormatType = LabelFormatType.COMMON2D;
            request.RequestedShipment.LabelSpecification.LabelStockType = LabelStockType.PAPER_4X9;
            request.RequestedShipment.LabelSpecification.LabelStockTypeSpecified = true;
            request.RequestedShipment.LabelSpecification.LabelPrintingOrientation = LabelPrintingOrientationType.BOTTOM_EDGE_OF_TEXT_FIRST;
            request.RequestedShipment.LabelSpecification.LabelPrintingOrientationSpecified = true;

            if (isReturnLabel)
            {
                request.RequestedShipment.LabelSpecification.PrintedLabelOrigin = new ContactAndAddress();
                request.RequestedShipment.LabelSpecification.PrintedLabelOrigin.Contact = new Contact();
                request.RequestedShipment.LabelSpecification.PrintedLabelOrigin.Contact.PersonName = $"{recipientInfo.RecipientFirstName} {recipientInfo.RecipientLastName}";
                request.RequestedShipment.LabelSpecification.PrintedLabelOrigin.Contact.CompanyName = recipientInfo.RecipientOrganization;
                request.RequestedShipment.LabelSpecification.PrintedLabelOrigin.Contact.PhoneNumber = recipientInfo.RecipientPhone.IsNullOrWhiteSpace() ? "0000000000" : recipientInfo.RecipientPhone;

                request.RequestedShipment.LabelSpecification.PrintedLabelOrigin.Address = new ShipWebServiceRef.Address();
                request.RequestedShipment.LabelSpecification.PrintedLabelOrigin.Address.StreetLines = new string[] { recipientInfo.RecipientStreet, recipientInfo.RecipientOptionalAddressLine1BelowStreet, recipientInfo.RecipientOptionalAddressLine2BelowStreet };
                request.RequestedShipment.LabelSpecification.PrintedLabelOrigin.Address.City = recipientInfo.RecipientCity;
                request.RequestedShipment.LabelSpecification.PrintedLabelOrigin.Address.StateOrProvinceCode = recipientInfo.RecipientState;// This always has to be a 2 letter code.
                request.RequestedShipment.LabelSpecification.PrintedLabelOrigin.Address.PostalCode = recipientInfo.RecipientZip;
                request.RequestedShipment.LabelSpecification.PrintedLabelOrigin.Address.CountryCode = Config.Core_CountryCode;
            }
            else
            {
                request.RequestedShipment.LabelSpecification.PrintedLabelOrigin = new ContactAndAddress();
                request.RequestedShipment.LabelSpecification.PrintedLabelOrigin.Contact = new Contact();
                request.RequestedShipment.LabelSpecification.PrintedLabelOrigin.Contact.PersonName = $"{retRecipientInfo.RecipientFirstName} {retRecipientInfo.RecipientLastName}";
                request.RequestedShipment.LabelSpecification.PrintedLabelOrigin.Contact.CompanyName = retRecipientInfo.RecipientOrganization;
                request.RequestedShipment.LabelSpecification.PrintedLabelOrigin.Contact.PhoneNumber = retRecipientInfo.RecipientPhone.IsNullOrWhiteSpace() ? "0000000000" : retRecipientInfo.RecipientPhone;

                request.RequestedShipment.LabelSpecification.PrintedLabelOrigin.Address = new ShipWebServiceRef.Address();
                request.RequestedShipment.LabelSpecification.PrintedLabelOrigin.Address.StreetLines = new string[] { retRecipientInfo.RecipientStreet, retRecipientInfo.RecipientOptionalAddressLine1BelowStreet, retRecipientInfo.RecipientOptionalAddressLine2BelowStreet };
                request.RequestedShipment.LabelSpecification.PrintedLabelOrigin.Address.City = retRecipientInfo.RecipientCity;
                request.RequestedShipment.LabelSpecification.PrintedLabelOrigin.Address.StateOrProvinceCode = retRecipientInfo.RecipientState;// This always has to be a 2 letter code.
                request.RequestedShipment.LabelSpecification.PrintedLabelOrigin.Address.PostalCode = retRecipientInfo.RecipientZip;
                request.RequestedShipment.LabelSpecification.PrintedLabelOrigin.Address.CountryCode = Config.Core_CountryCode;
            }
        }

        private void SetPackageLineItems(ProcessShipmentRequest request, ShippingLabelInformation recipientInfo)
        {
            string refNotes = $"{recipientInfo.MailPieceId}_{Path.GetFileNameWithoutExtension(recipientInfo.FileName)}";
            request.RequestedShipment.RequestedPackageLineItems = new RequestedPackageLineItem[1];
            request.RequestedShipment.RequestedPackageLineItems[0] = new RequestedPackageLineItem();
            request.RequestedShipment.RequestedPackageLineItems[0].SequenceNumber = "1";
            request.RequestedShipment.RequestedPackageLineItems[0].Weight = new Weight(); // Package weight information
            request.RequestedShipment.RequestedPackageLineItems[0].Weight.Value = 1.0M;
            request.RequestedShipment.RequestedPackageLineItems[0].Weight.Units = WeightUnits.LB;
            request.RequestedShipment.RequestedPackageLineItems[0].CustomerReferences = new CustomerReference[1];
            request.RequestedShipment.RequestedPackageLineItems[0].CustomerReferences[0] = new CustomerReference() { CustomerReferenceType = CustomerReferenceType.CUSTOMER_REFERENCE, Value = refNotes.Length > 39 ? refNotes.Substring(0, 39) : refNotes };

            request.RequestedShipment.RequestedPackageLineItems[0].SpecialServicesRequested = new PackageSpecialServicesRequested();
            request.RequestedShipment.RequestedPackageLineItems[0].SpecialServicesRequested.SpecialServiceTypes = new string[1];
            request.RequestedShipment.RequestedPackageLineItems[0].SpecialServicesRequested.SpecialServiceTypes[0] = "SIGNATURE_OPTION";
            request.RequestedShipment.RequestedPackageLineItems[0].SpecialServicesRequested.SignatureOptionDetail = new SignatureOptionDetail();
            request.RequestedShipment.RequestedPackageLineItems[0].SpecialServicesRequested.SignatureOptionDetail.OptionType = SignatureOptionType.INDIRECT;
        }

        private void SetSpecialServiceRequestLineItems(ProcessShipmentRequest request, string shipmentSpecialService, DateTime fedexShipTimeStamp)
        {
            string[] specialServices = shipmentSpecialService.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            request.RequestedShipment.SpecialServicesRequested = new ShipmentSpecialServicesRequested();
            request.RequestedShipment.SpecialServicesRequested.SpecialServiceTypes = new string[specialServices.Length];

            List<string> specialServiceList = new List<string>();

            for (int i = 0; i < specialServices.Length; i++)
            {
                //Here we have to check that If SATURDAY_DELIVERY option is enabled then ShipTimeStamp day should be Friday, otherwise it will considered as an error for that mail piece.
                if (specialServices[i] == "SATURDAY_DELIVERY")
                {
                    if (fedexShipTimeStamp.DayOfWeek == DayOfWeek.Friday)
                    {
                        specialServiceList.Add(specialServices[i]);
                    }
                }
                else if (specialServices[i] == "SATURDAY_PICKUP")
                {
                    if (fedexShipTimeStamp.DayOfWeek == DayOfWeek.Saturday)
                    {
                        specialServiceList.Add(specialServices[i]);
                    }
                }
            }
            request.RequestedShipment.SpecialServicesRequested.SpecialServiceTypes = specialServiceList.ToArray();
        }

        // FedEx shipping service will return the label in landscape orientation and with different margins etc.; so we will create PDF having content in center area from the image returned by FedEx shipping service.
        private void GenerateShipmentLabel(ProcessShipmentReply reply, MailBatchInfo mbi, ref ShippingLabelResponse response)
        {
            string LabelFileName = string.Empty;
            FileStream LabelFile = null;

            // Rate details for each package
            foreach (CompletedPackageDetail packageDetail in reply.CompletedShipmentDetail.CompletedPackageDetails)
            {
                log.Info("Label File Creation : Started");
                LabelFileName = Path.Combine(mbi.PnSRequestPath, string.Format("{0}.pdf", packageDetail.TrackingIds[0].TrackingNumber));
                LabelFile = new FileStream(LabelFileName, FileMode.Create);
                log.Info("Label File Creation : Completed");

                using (Document doc = new Document(PageSize.LETTER))
                {
                    PdfWriter writer1 = PdfWriter.GetInstance(doc, LabelFile);
                    doc.Open();
                    var logo1 = Image.GetInstance(packageDetail.Label.Parts[0].Image);
                    logo1.Alignment = Element.ALIGN_CENTER;
                    logo1.ScaleToFit(430, 600);
                    // logo1.SetDpi(600, 600);
                    logo1.Border = 0;
                    PdfPCell image1Cell = new PdfPCell();
                    image1Cell.AddElement(logo1);
                    image1Cell.Border = PdfPCell.NO_BORDER;
                    image1Cell.PaddingLeft = Utilities.InchesToPoints(-0.5f);
                    image1Cell.PaddingTop = Utilities.InchesToPoints(1.5f);
                    image1Cell.HorizontalAlignment = Element.ALIGN_LEFT;
                    PdfPTable table = new PdfPTable(1);
                    table.AddCell(image1Cell);
                    doc.Add(table);
                    doc.Close();
                }

                GeneratedFedExLabelPath = LabelFileName;
                response.CoverLetterPath = LabelFileName;
                response.ExceptionCode = OutComeCodes.No_Error;
                response.ExceptionDetail = string.Empty;
                response.HasError = false;
                response.PostageCost = packageDetail.PackageRating == null ? 0.00M : packageDetail.PackageRating.PackageRateDetails[0].NetCharge == null ? 0.00M : packageDetail.PackageRating.PackageRateDetails[0].NetCharge.Amount;
                response.TrackingCode = packageDetail.TrackingIds[0].TrackingNumber;
            }
        }
    }
}
