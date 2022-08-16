using AM.Entities;
using AM.Services;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using AM.Lib;
using System.Threading;
using System.Net.Mail;
using AM.USPSLib;
using System.IO.Compression;
using System.Transactions;
using System.Diagnostics;
using Nordis.Lib;

namespace AM.Core
{
    static class AMCore
    {
        private static readonly log4net.ILog log = log4net.LogManager.GetLogger(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);

        private static Random random = new Random();

        #region PrepPnSJob
        internal static bool PrepPnSJobs(int clientId)
        {
            log.Debug("PrepPnSJob Started");

            using (IMailBatchService mailBatchService = new MailBatchService())
            {
                List<MailBatchDTO> mailBatches = mailBatchService.GetBatchesByPipelineStatusAndClientId(BatchPipelineStatus.Acknowledged, clientId);

                if (mailBatches.Count == 0)
                {
                    log.Debug($"Prep Job queue is empty for client-Id {clientId}");
                    log.Debug("Prep Job Completed");
                    return false;
                }

                Parallel.ForEach(mailBatches, (mailBatch) =>
                {
                    using (IMailBatchService mailBatchSvc = new MailBatchService())
                    using (IClientService clientSvc = new ClientService())
                    using (ICommonService commonSvc = new CommonService())
                    using (IMailPieceService mailPieceSvc = new MailPieceService())
                    using (IDocTypeService docTypeSvc = new DocTypeService())
                    using (IFedExService fedExSvc = new FedExService())
                    {
                        try
                        {
                            string systemUserId = commonSvc.GetSystemUserId();

                            Client client = clientSvc.GetClientById(mailBatch.ClientId);

                            MailBatchInfo mbi = new MailBatchInfo(mailBatch, client, Config.Common_AuthoMailRootFolder);

                            var batchData = mailBatchSvc.GetMailBatchDetailsByBatchId(mbi.MailBatch.Id);

                            List<MailPieceDTO> validMailPieces = batchData.MailPieces.Where(c => c.ErrorCode == OutComeCodes.No_Error && c.ShippingStatus == ShippingStatus.InProgress.ToString() && ((string.IsNullOrWhiteSpace(c.TrackingNo)) || c.IsPrintReady)).ToList();

                            List<MailPieceDTO> errorMailPieces = batchData.MailPieces.Where(c => c.ShippingStatus == ShippingStatus.Error.ToString()).ToList();

                            foreach (MailPieceDTO mailPiece in validMailPieces)
                            {
                                DocType docType = docTypeSvc.GetDocTypeById(mailPiece.DocTypeId.Value, mailPiece.PnSConfigDetailId.Value);

                                int mailPieceId = mailPiece.Id;

                                string pdfFilePath = Path.Combine(mbi.AMRequestPath, mailPiece.FileName);
                                string outputFilePath = Path.Combine(mbi.PnSRequestPath, "{0}_{1}".Fill(mailPieceId, mailPiece.FileName));


                                List<PnSConfigDetailCoverLetter> coverLetters = docTypeSvc.GetDocumentCoverLetterTemplates(mailPiece.PnSConfigDetailId.Value);

                                string coverLetterTemplateFileName = coverLetters.SingleOrDefault(x => x.SeqId == 1).CoverLetterTemplatePath;
                                string endLetterTemplateFileName = coverLetters.SingleOrDefault(x => x.SeqId == 101).CoverLetterTemplatePath;

                                //Note : Folder structure and file naming convention should be Root/AppCode/AppCode_DocTypeCode_SeqNo.pdf
                                string coverLetterTemplatePath = coverLetterTemplateFileName.IsNullOrWhiteSpace() ? null : Path.Combine(Config.Core_CoverTemplateFolder, client.AppCode, coverLetterTemplateFileName);
                                string endLetterTemplatePath = coverLetterTemplateFileName.IsNullOrWhiteSpace() ? null : Path.Combine(Config.Core_CoverTemplateFolder, client.AppCode, endLetterTemplateFileName);


                                #region From Address
                                ShippingLabelInformation fromAddress = new ShippingLabelInformation();
                                fromAddress.RecipientOrganization = mailPiece.RetRcptOrganization;
                                fromAddress.RecipientFirstName = mailPiece.RetRcptFirstName;
                                fromAddress.RecipientLastName = mailPiece.RetRcptLastName;
                                fromAddress.RecipientMiddleName = mailPiece.RetRcptMiddleName;
                                fromAddress.RecipientSuffix = mailPiece.RetRcptSuffix;
                                fromAddress.RecipientPrefix = mailPiece.RetRcptPrefix;
                                fromAddress.RecipientPhone = mailPiece.RetRcptPhone;
                                fromAddress.RecipientOptionalAddressLine1AboveStreet = mailPiece.RetRcptAddrOptionalLine1AboveStreet;
                                fromAddress.RecipientOptionalAddressLine2AboveStreet = mailPiece.RetRcptAddrOptionalLine2AboveStreet;
                                fromAddress.RecipientOptionalAddressLine1BelowStreet = mailPiece.RetRcptAddrOptionalLine1BelowStreet;
                                fromAddress.RecipientOptionalAddressLine2BelowStreet = mailPiece.RetRcptAddrOptionalLine2BelowStreet;
                                fromAddress.RecipientStreet = mailPiece.RetRcptAddressStreet;
                                fromAddress.RecipientOptionalAddressAppOrSuit = mailPiece.RetRcptAddressAptOrSuiteOrOther;
                                fromAddress.RecipientCity = mailPiece.RetRcptAddressCity;
                                fromAddress.RecipientState = mailPiece.RetRcptAddressState;
                                fromAddress.RecipientZip = mailPiece.RetRcptAddressZIP;
                                fromAddress.RecipientCountry = mailPiece.RetRcptAddressCountry;
                                fromAddress.AppCode = client.AppCode;
                                fromAddress.MailPieceId = mailPiece.Id.ToString();
                                fromAddress.FileName = mailPiece.FileName;
                                fromAddress.ClientName = client.Name;
                                fromAddress.EnvelopeName = mailPiece.EnvelopeName;
                                fromAddress.CoverTemplateFilePath = coverLetterTemplatePath;
                                fromAddress.MailPieceUniqueId = mailPiece.UniqueId.ToString();
                                #endregion

                                #region To Address
                                ShippingLabelInformation toAddress = new ShippingLabelInformation();
                                toAddress.RecipientOrganization = mailPiece.RcptOrganization;
                                toAddress.RecipientFirstName = mailPiece.RcptFirstName;
                                toAddress.RecipientLastName = mailPiece.RcptLastName;
                                toAddress.RecipientMiddleName = mailPiece.RcptMiddleName;
                                toAddress.RecipientSuffix = mailPiece.RcptSuffix;
                                toAddress.RecipientPrefix = mailPiece.RcptPrefix;
                                toAddress.RecipientPhone = mailPiece.RcptPhone;
                                toAddress.RecipientOptionalAddressLine1AboveStreet = mailPiece.RcptAddrOptionalLine1AboveStreet;
                                toAddress.RecipientOptionalAddressLine2AboveStreet = mailPiece.RcptAddrOptionalLine2AboveStreet;
                                toAddress.RecipientOptionalAddressLine1BelowStreet = mailPiece.RcptAddrOptionalLine1BelowStreet;
                                toAddress.RecipientOptionalAddressLine2BelowStreet = mailPiece.RcptAddrOptionalLine2BelowStreet;
                                toAddress.RecipientStreet = mailPiece.RcptAddressStreet;
                                toAddress.RecipientOptionalAddressAppOrSuit = mailPiece.RcptAddressAptOrSuiteOrOther;
                                toAddress.RecipientCity = mailPiece.RcptAddressCity;
                                toAddress.RecipientState = mailPiece.RcptAddressState;
                                toAddress.RecipientZip = mailPiece.RcptAddressZIP;
                                toAddress.RecipientCountry = mailPiece.RcptAddressCountry;
                                toAddress.AppCode = client.AppCode;
                                toAddress.MailPieceId = mailPiece.Id.ToString();
                                toAddress.FileName = mailPiece.FileName;
                                toAddress.AddressType = mailPiece.RcptAddressTypes;
                                toAddress.LoanNumber = mailPiece.BusinessFriendlyIdValue;
                                toAddress.ClientName = client.Name;
                                toAddress.EnvelopeName = mailPiece.EnvelopeName;
                                toAddress.CoverTemplateFilePath = coverLetterTemplatePath;
                                toAddress.MailPieceUniqueId = mailPiece.UniqueId.ToString();
                                #endregion

                                #region Coversheet Data
                                string fromAddressStr = string.Empty;
                                if (fromAddress != null)
                                {
                                    fromAddressStr = fromAddress.RecipientFirstName + " " + fromAddress.RecipientLastName + "\n";

                                    if (!string.IsNullOrEmpty(fromAddress.RecipientOrganization))
                                        fromAddressStr += fromAddress.RecipientOrganization + "\n";
                                    if (!string.IsNullOrEmpty(fromAddress.RecipientOptionalAddressLine1AboveStreet))
                                        fromAddressStr += fromAddress.RecipientOptionalAddressLine1AboveStreet + "\n";
                                    if (!string.IsNullOrEmpty(fromAddress.RecipientOptionalAddressLine2AboveStreet))
                                        fromAddressStr += fromAddress.RecipientOptionalAddressLine2AboveStreet + "\n";

                                    //Because Street address is must field
                                    fromAddressStr += fromAddress.RecipientStreet + "\n";

                                    if (!string.IsNullOrEmpty(fromAddress.RecipientOptionalAddressLine1BelowStreet))
                                        fromAddressStr += fromAddress.RecipientOptionalAddressLine1BelowStreet + "\n";
                                    if (!string.IsNullOrEmpty(fromAddress.RecipientOptionalAddressLine2BelowStreet))
                                        fromAddressStr += fromAddress.RecipientOptionalAddressLine2BelowStreet + "\n";
                                    if (!string.IsNullOrEmpty(fromAddress.RecipientOptionalAddressAppOrSuit))
                                        fromAddressStr += fromAddress.RecipientOptionalAddressAppOrSuit + "\n";

                                    //Because City,state,zip are must field for all client
                                    fromAddressStr += fromAddress.RecipientCity + " " + fromAddress.RecipientState + " " + fromAddress.RecipientZip;
                                }

                                string toAddressStr = string.Empty;
                                if (toAddress != null)
                                {
                                    toAddressStr = toAddress.RecipientFirstName + " " + toAddress.RecipientLastName + "\n";

                                    if (!string.IsNullOrEmpty(toAddress.RecipientOrganization))
                                        toAddressStr += toAddress.RecipientOrganization + "\n";
                                    if (!string.IsNullOrEmpty(toAddress.RecipientOptionalAddressLine1AboveStreet))
                                        toAddressStr += toAddress.RecipientOptionalAddressLine1AboveStreet + "\n";
                                    if (!string.IsNullOrEmpty(toAddress.RecipientOptionalAddressLine2AboveStreet))
                                        toAddressStr += toAddress.RecipientOptionalAddressLine2AboveStreet + "\n";

                                    //Because Street address is must field
                                    toAddressStr += toAddress.RecipientStreet + "\n";

                                    if (!string.IsNullOrEmpty(toAddress.RecipientOptionalAddressLine1BelowStreet))
                                        toAddressStr += toAddress.RecipientOptionalAddressLine1BelowStreet + "\n";
                                    if (!string.IsNullOrEmpty(toAddress.RecipientOptionalAddressLine2BelowStreet))
                                        toAddressStr += toAddress.RecipientOptionalAddressLine2BelowStreet + "\n";
                                    if (!string.IsNullOrEmpty(toAddress.RecipientOptionalAddressAppOrSuit))
                                        toAddressStr += toAddress.RecipientOptionalAddressAppOrSuit + "\n";

                                    //Because City,state,zip are must field for all client
                                    toAddressStr += toAddress.RecipientCity + " " + toAddress.RecipientState + " " + toAddress.RecipientZip;
                                }

                                Dictionary<string, string> coversheetData = new Dictionary<string, string>
                                {
                                    { "FromAddress", fromAddressStr.Trim() },
                                    { "ToAddress", toAddressStr.Trim() },
                                    { "MailPieceId", mailPieceId.ToString() },
                                    { "Date", Common.Now.UtcToEst().ToString("MMMM dd, yyyy") },//USAA Specific
                                    { "Free3OF9Barcode", "*" + mailPiece.Id.ToString() + "*" },//Barcode for non-IMBarcode cover letter
                                    { "UniqueId", "*" + mailPieceId.ToString() + "*" },//Humanreadable code which is used for barcode
                                    { "MailPieceZip", mailPiece.RcptAddressZIP },
                                    { "LoanNbr", mailPiece.BusinessFriendlyIdValue },
                                    { "AddressType", mailPiece.RcptAddressTypes }
                                };
                                #endregion

                                string returnCoverLetterPath = string.Empty;
                                string coverLetterPdfPath = string.Empty;

                                if (!docType.IsPrintReady)
                                {
                                    DocType docTypeFallBack1 = null, docTypeFallBack2 = null;

                                    docTypeFallBack1 = docTypeSvc.GetFallBackDocType(mailPiece.ClientId, mailPiece.DocTypeId.Value, mailPiece.ReceivedOn.UtcToEst(), "USPS", "PRIORITY_EXPRESS");

                                    if (docTypeFallBack1 == null)
                                    {
                                        docTypeFallBack1 = docTypeSvc.GetFallBackDocType(mailPiece.ClientId, mailPiece.DocTypeId.Value, mailPiece.ReceivedOn.UtcToEst(), "USPS", "PRIORITY");
                                    }
                                    else
                                    {
                                        docTypeFallBack2 = docTypeSvc.GetFallBackDocType(mailPiece.ClientId, mailPiece.DocTypeId.Value, mailPiece.ReceivedOn.UtcToEst(), "USPS", "PRIORITY");
                                    }

                                    ShipperInformation shipperInformation = commonSvc.GetShipperInformationByPrintLocation(mailPiece.PrintLocation, mailPiece.PrintTrailId.Value);

                                    ShippingLabelResponse shippingLabelResponse = new ShippingLabelResponse();

                                    CarrierLabelImplementation carrierLabelRequest = new CarrierLabelImplementation();

                                    shippingLabelResponse = carrierLabelRequest.GenerateLabel(systemUserId, toAddress, fromAddress, mbi, shipperInformation, docType, docTypeFallBack1, docTypeFallBack2, coversheetData, false);

                                    if (shippingLabelResponse.HasError)
                                    {
                                        mailPiece.TotalPages = 0;
                                        mailPiece.ShippingStatus = ShippingStatus.Error.ToString();
                                        mailPiece.ErrorDesc = shippingLabelResponse.ExceptionDetail;
                                        mailPiece.ErrorCode = shippingLabelResponse.ExceptionCode;
                                        mailPiece.DueDate = null;
                                        mailPiece.PrintLocation = null;
                                        mailPiece.PrintTrailId = null;
                                        mailPieceSvc.UpdateBatchMailPieceDetails(mailPiece);
                                        continue;
                                    }

                                    coverLetterPdfPath = shippingLabelResponse.CoverLetterPath;

                                    docType = shippingLabelResponse.FinalDocType;

                                    commonSvc.GetUpdatedDueDateAndPrintLocation(mailPiece.ReceivedOn, mailPiece, docType, client);

                                    mailPiece.TrackingNo = shippingLabelResponse.TrackingCode;

                                    //Here system will generate return label if require before rear cover letters.
                                    if (docType.HasReturnLabel)
                                    {
                                        var returnAddressType = USPSLabelRequests.CheckReturnAddressType(fromAddress, systemUserId);

                                        ShippingLabelResponse retShippingLabelResponse = new ShippingLabelResponse();

                                        CarrierLabelImplementation retCarrierLabelRequest = new CarrierLabelImplementation();

                                        retShippingLabelResponse = carrierLabelRequest.GenerateLabel(commonSvc.GetSystemUserId(), toAddress, fromAddress, mbi, shipperInformation, docType, docTypeFallBack1, docTypeFallBack2, true);

                                        if (retShippingLabelResponse.HasError)
                                        {
                                            //NOTE : If result false then mark as an error and update status for that mail piece
                                            mailPiece.TotalPages = 0;
                                            mailPiece.PrintLocation = null;
                                            mailPiece.PrintTrailId = null;
                                            mailPiece.DueDate = null;
                                            mailPiece.ShippingStatus = ShippingStatus.Error.ToString();
                                            mailPiece.ErrorCode = OutComeCodes.Invalid_ShippingDetail;
                                            mailPiece.ErrorDesc = string.Format("Error occured while generating return label {0}|{1}", OutComeCodes.Invalid_ShippingDetail, retShippingLabelResponse.ExceptionDetail);
                                            mailPieceSvc.UpdateBatchMailPieceDetails(mailPiece);
                                            continue;
                                        }

                                        mailPiece.ReturnTrackingNo = retShippingLabelResponse.TrackingCode;

                                        returnCoverLetterPath = retShippingLabelResponse.CoverLetterPath;
                                    }

                                    string blankPdfPath = Path.Combine(Config.Core_CoverTemplateFolder, Config.Common_BlankPage);

                                    if (docType.PrintFormat == "Duplex" || docType.PrintFormat == "Duplex_Color")
                                    {
                                        PdfUtil.MergePDFs(coverLetterPdfPath, blankPdfPath, coverLetterPdfPath);
                                    }
                                }

                                if (endLetterTemplatePath.IsNullOrWhiteSpace())
                                {
                                    ShippingLabelResponse shippingLabelResponse = new ShippingLabelResponse();

                                    CarrierLabelImplementation carrierLabelRequest = new CarrierLabelImplementation();

                                    coversheetData.Add("Free3OF9ReverseBarcode", "*" + new string((mailPiece.TrackingNo).Reverse().ToArray()) + "*");

                                    shippingLabelResponse = carrierLabelRequest.GenerateLastPageWithBarcode(endLetterTemplatePath, mbi.PnSRequestPath, coversheetData);

                                    if (shippingLabelResponse.HasError)
                                    {
                                        mailPiece.ErrorCode = OutComeCodes.Unknown_Error;
                                        mailPiece.TotalPages = 0;
                                        mailPiece.ShippingStatus = ShippingStatus.Error.ToString();
                                        mailPiece.ErrorDesc = shippingLabelResponse.ExceptionDetail;
                                        mailPiece.DueDate = null;
                                        mailPiece.PrintLocation = null;
                                        mailPiece.PrintTrailId = null;
                                        mailPieceSvc.UpdateBatchMailPieceDetails(mailPiece);
                                        continue;
                                    }
                                }

                                //Here we are finally updating BRE  envelope in inserts field because now shipping method is not going to change.
                                if (docType.IsBRE)
                                {
                                    var breEnvelopeName = commonSvc.GetEnvelopeCodeByEnvelopeId(docType.BREEnvelopeId);

                                    mailPiece.Inserts = $"{breEnvelopeName},{mailPiece.Inserts}".TrimEnd(',');
                                }

                                //Print Inserts / Envelopes Names on coverletter
                                if (mailPiece.PrintLocation == "Dallas CL")
                                {
                                    SmartDocs doc = new SmartDocs();

                                    if (mailPiece.Inserts.IsNullOrWhiteSpace() && !coverLetterPdfPath.IsNullOrWhiteSpace())
                                    {
                                        doc.WriteTextOnLabel(coverLetterPdfPath, mailPiece.Inserts, true);
                                    }

                                    if (mailPiece.EnvelopeName.IsNullOrWhiteSpace() && !coverLetterPdfPath.IsNullOrWhiteSpace())
                                    {
                                        doc.WriteTextOnLabel(coverLetterPdfPath, mailPiece.EnvelopeName);
                                    }
                                }

                                if (!File.Exists(pdfFilePath) && docType.AllowInsertsOnly)
                                {
                                    if (File.Exists(outputFilePath))
                                        File.Delete(outputFilePath);

                                    File.Move(coverLetterPdfPath, outputFilePath);

                                    mailPiece.TotalPages = PdfUtil.GetPageCount(outputFilePath);
                                }
                                else
                                {
                                    SmartDocs doc = new SmartDocs();

                                    SmartDocResponse smartDocResponse = new SmartDocResponse();

                                    smartDocResponse = doc.GenerateFinalDoc(coverLetterPdfPath, pdfFilePath, outputFilePath, docType.ContentScalePercent, docType.NoOfCopies, returnCoverLetterPath, endLetterTemplatePath);

                                    if (smartDocResponse.HasError)
                                    {
                                        mailPiece.ErrorCode = OutComeCodes.Invalid_PDF_File;
                                        mailPiece.TotalPages = 0;
                                        mailPiece.DueDate = null;
                                        mailPiece.PrintTrailId = null;
                                        mailPiece.PrintLocation = null;
                                        mailPiece.ShippingStatus = ShippingStatus.Error.ToString();
                                        mailPiece.ErrorDesc = smartDocResponse.ExceptionDetail;
                                        continue;
                                    }

                                    mailPiece.TotalPages = smartDocResponse.TotalPages;
                                }

                                List<string> checkNumbers = null;

                                if (docType.IsChecks)
                                    checkNumbers = batchData.MailPieceCustomInfo.SingleOrDefault(d => d.MailPieceId == mailPiece.Id && d.Key == "CheckPageNumbers") != null ? batchData.MailPieceCustomInfo.SingleOrDefault(d => d.MailPieceId == mailPiece.Id && d.Key == "CheckPageNumbers").Value.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries).ToList() : null;

                                PdfUtil.ProcessPdf(docType.PrintSize, outputFilePath, outputFilePath, docType.ContentScalePercent, checkNumbers, Config.Core_ChecksKey, Config.Core_NonChecksKey);

                                mailPiece.TotalSheets = docType.PrintFormat == "Duplex" || docType.PrintFormat == "Duplex_Color" ? Convert.ToInt32(Math.Ceiling(mailPiece.TotalPages / 2f)) : mailPiece.TotalPages;

                                mailPieceSvc.UpdateBatchMailPieceDetails(mailPiece);
                            }

                            try
                            {
                                Deliverable reportDeliverable = commonSvc.GetDeliverableByReportType(client.Id, ReportTypes.Error);

                                List<MailPieces> mailPieces;
                                using (IReportService reportSvc = new ReportService())
                                {
                                    mailPieces = reportSvc.GetMailPiecesDataFromMailBatchId(mbi.MailBatch.Id);
                                }

                                if (mailPieces != null)
                                {
                                    var validMailPiecesList = mailPieces.Where(c => c.ErrorCode == OutComeCodes.No_Error && c.ShippingStatus == ShippingStatus.InProgress.ToString()).ToList();

                                    if (validMailPiecesList.Count == 0)
                                    {
                                        //TODO: Remove after proper logic implementation client wise switch case implemented
                                        GenerateImmidiateReports(clientSvc, commonSvc, mbi, mailPieces, reportDeliverable);

                                        mailBatchSvc.MarkMailBatchAsInvalid(mbi.MailBatch.Id, (mbi.MailBatch.ValidationErrors + Environment.NewLine + "Some documents could not be processed.")).Wait();
                                        commonSvc.UpdateBatchStatus(mbi.MailBatch.Id, AM.Entities.BatchStatus.Failed.ToString()).Wait();

                                        //NOTE: Inserting Error Notification in this because system is not going to update any further status for batch due to full batch is invalid
                                        commonSvc.InsertErrorNotifications(mbi.MailBatch.Id);
                                        SendSubscribedErrorNotificationEmail(mbi, mailPieces, commonSvc.GetErrorNotificationEmailSubscriberList(mbi.Client.Id));
                                    }
                                    else if (validMailPiecesList.Count < mailPieces.Count)
                                    {
                                        var errMpIds = mailPieces.Select(mp => mp.Id).Except(errorMailPieces.Select(errMp => errMp.Id));
                                        GenerateLabelErrorReport(clientSvc, commonSvc, mbi, mailPieces.Where(mp => errMpIds.Contains(mp.Id)).ToList(), reportDeliverable);
                                        commonSvc.UpdateBatchValidationStatus(mbi.MailBatch.Id, BatchValidationStatus.PartiallyValid, mailBatch.ValidationErrors);
                                        commonSvc.UpdateBatchPipeLineStatus(mbi.MailBatch.Id, BatchPipelineStatus.Prepped, Common.Now).Wait();
                                    }
                                    else
                                    {
                                        commonSvc.UpdateBatchPipeLineStatus(mbi.MailBatch.Id, BatchPipelineStatus.Prepped, Common.Now).Wait();
                                    }
                                }
                            }
                            catch (Exception ex)
                            {
                                var msg = "Error occured while preparing batches for printing for Batch Id - {0} and error - {1}".Fill(mbi.MailBatch.Id, ex.Message);
                                log.Error(msg, ex);
                                MailUtility.SendUnexpectedExceptionEmail(Config.Exception_EmailTo, Config.Exception_EmailCc, $"{Config.Common_Environment} : {Config.Exception_EmailSubject}", msg);
                            }
                        }
                        catch (Exception ex)
                        {
                            var msg = $"Error occured in PrepPnSJobs Method For Mail Batch Id: {mailBatch.Id} with Error : {ex.Message}";

                            log.Error(msg, ex);

                            MailUtility.SendUnexpectedExceptionEmail(Config.Exception_EmailTo, Config.Exception_EmailCc, $"{Config.Common_Environment} : {Config.Exception_EmailSubject}", msg);
                        }
                    }
                });
            }
            log.Debug("PrepPnSJob Completed");
            return true;
        }

        private static void GenerateLabelErrorReport(IClientService clientSvc, ICommonService commonSvc, MailBatchInfo mbi, List<MailPieces> mailPieces, Deliverable deliverable)
        {
            var erroredMPs = mailPieces.Where(mp => mp.ShippingStatus == ShippingStatus.Error.ToString()).ToList();
            //If System do not find new errors in mail pieces apart from already provided error reports then it will just return.
            if (erroredMPs.Count() == 0)
                return;


            SFTChannel sftChannel = clientSvc.GetSFTChannelDetailsBySFTChannelId(mbi.MailBatch.SFTChannelId).Result;
            SFTUtil sftSite = new SFTUtil(Common.GetProtocolType(sftChannel.Protocol), sftChannel.Host, sftChannel.UserName, sftChannel.Password, 300000);
            sftSite.Connect();
            switch (sftChannel.Code.Split('_')[0])
            {
                case "ALASKA":
                    break;
                case "AMC":
                    using (IAMCService amcSvc = new AMCService())
                    {
                        string errorGoFileName = "ErrReport.go";
                        string errorGoFilePath = Path.Combine(mbi.AMResponsePath, errorGoFileName);
                        string ftpErrorGoUploadPath = Path.Combine(deliverable.UploadPath, errorGoFileName);

                        string errorReportFileName = $"Error-{mbi.BatchName}-{mbi.Client.AppCode}-{commonSvc.GetReportingSequence()}-{Common.Now.ToString("yyyyMMdd-HHmmss")}.txt";

                        string localErrorReportPath = Path.Combine(mbi.AMResponsePath, errorReportFileName);
                        string ftpErrorReportPath = Path.Combine(deliverable.UploadPath, errorReportFileName);


                        StringBuilder errorData = amcSvc.AMCErrorReport(mailPieces);
                        if (errorData != null)
                        {
                            File.WriteAllText(localErrorReportPath, errorData.ToString());

                            sftSite.UploadFile(localErrorReportPath, ftpErrorReportPath);

                            // Upload Error.GO file after uploading error report
                            File.WriteAllText(errorGoFilePath, string.Empty);
                            sftSite.UploadFile(errorGoFilePath, ftpErrorGoUploadPath);

                            if (File.Exists(localErrorReportPath))
                                File.Move(localErrorReportPath, Path.ChangeExtension(localErrorReportPath, ".Uploaded"));
                        }
                    }
                    break;
                case "PENFED":
                    using (IGeneralService generalSvc = new GeneralService())
                    {
                        //NOTE : Below zip file naming convention is EDG Naming convention.
                        string zipFileName = "{0}FAGOS.ZYONT.N0010362.PenFedPNSOUTPUT.D{1}.T{2}.zip".Fill(Config.Common_EnvironmentInitial, Common.Now.ToString("yyyyMMdd"), Common.Now.ToString("hhmmss"));
                        string zipFilePath = Path.Combine(mbi.AMResponsePath, zipFileName);
                        string errorReportFileName = "{0}-{1}-{2}.xml".Fill(mbi.Client.AppCode, mbi.MailBatch.Id, commonSvc.GetReportingSequence());
                        string localErrorReportPath = Path.Combine(mbi.AMResponsePath, errorReportFileName);

                        string ftpUploadPath = Path.Combine(deliverable.UploadPath, zipFileName);
                        string responseReport = generalSvc.GeneralXMLReport(erroredMPs, mbi.MailBatch, mbi.Client.AppCode);
                        if (!string.IsNullOrWhiteSpace(responseReport))
                        {
                            File.WriteAllText(localErrorReportPath, responseReport);
                        }

                        using (ZipArchive newFile = ZipFile.Open(zipFilePath, ZipArchiveMode.Create))
                        {
                            newFile.CreateEntryFromFile(localErrorReportPath, errorReportFileName);
                        }
                        sftSite.UploadFile(zipFilePath, ftpUploadPath);
                        Thread.Sleep(1000);//This line is added to avoid any duplication of file name.

                        File.Move(zipFilePath, Path.ChangeExtension(zipFilePath, ".ZipUploaded"));

                        if (File.Exists(localErrorReportPath))
                            File.Move(localErrorReportPath, Path.ChangeExtension(localErrorReportPath, ".Uploaded"));
                    }
                    break;
                case "BECU":
                    using (IGeneralService generalSvc = new GeneralService())
                    {
                        //NOTE : Below zip file naming convention is EDG Naming convention.
                        string zipFileName = "{0}FAGOS.ZYONT.N0010376.BECUPNSOUTPUT.D{1}.T{2}.zip".Fill(Config.Common_EnvironmentInitial, Common.Now.ToString("yyyyMMdd"), Common.Now.ToString("hhmmss"));
                        string zipFilePath = Path.Combine(mbi.AMResponsePath, zipFileName);
                        string errorReportFileName = "{0}-{1}-{2}.xml".Fill(mbi.Client.AppCode, mbi.MailBatch.Id, commonSvc.GetReportingSequence());
                        string localErrorReportPath = Path.Combine(mbi.AMResponsePath, errorReportFileName);

                        string ftpUploadPath = Path.Combine(deliverable.UploadPath, zipFileName);
                        string responseReport = generalSvc.GeneralXMLReport(erroredMPs, mbi.MailBatch, mbi.Client.AppCode);
                        if (!string.IsNullOrWhiteSpace(responseReport))
                        {
                            File.WriteAllText(localErrorReportPath, responseReport);
                        }

                        using (ZipArchive newFile = ZipFile.Open(zipFilePath, ZipArchiveMode.Create))
                        {
                            newFile.CreateEntryFromFile(localErrorReportPath, errorReportFileName);
                        }
                        sftSite.UploadFile(zipFilePath, ftpUploadPath);
                        Thread.Sleep(1000);//This line is added to avoid any duplication of file name.

                        File.Move(zipFilePath, Path.ChangeExtension(zipFilePath, ".ZipUploaded"));

                        if (File.Exists(localErrorReportPath))
                            File.Move(localErrorReportPath, Path.ChangeExtension(localErrorReportPath, ".Uploaded"));
                    }
                    break;
                default:
                    using (IGeneralService generalSvc = new GeneralService())
                    {
                        string errorReportFileName = "{0}-{1}-{2}.xml".Fill(mbi.Client.AppCode, mbi.MailBatch.Id, commonSvc.GetReportingSequence());
                        string errorGoFileName = "ErrReport.go";
                        string errorGoFilePath = Path.Combine(mbi.AMResponsePath, errorGoFileName);
                        string ftpErrorGoUploadPath = Path.Combine(deliverable.UploadPath, errorGoFileName);

                        string localErrorReportPath = Path.Combine(mbi.AMResponsePath, errorReportFileName);
                        string ftpErrorReportPath = Path.Combine(deliverable.UploadPath, errorReportFileName);

                        string responseReport = generalSvc.GeneralXMLReport(erroredMPs, mbi.MailBatch, mbi.Client.AppCode);
                        if (!string.IsNullOrWhiteSpace(responseReport))
                        {
                            File.WriteAllText(localErrorReportPath, responseReport);

                            sftSite.UploadFile(localErrorReportPath, ftpErrorReportPath);

                            // Upload Error.GO file after uploading error report
                            File.WriteAllText(errorGoFilePath, string.Empty);
                            sftSite.UploadFile(errorGoFilePath, ftpErrorGoUploadPath);

                            if (File.Exists(localErrorReportPath))
                                File.Move(localErrorReportPath, Path.ChangeExtension(localErrorReportPath, ".Uploaded"));
                        }
                    }
                    break;
            }

            if (sftSite.IsConnected)
                sftSite.Disconnect();
        }

        private static bool SendSubscribedErrorNotificationEmail(MailBatchInfo mbi, List<MailPieces> mailPieces, string emailList)
        {
            bool isEmailSent = false;

            try
            {
                if (string.IsNullOrWhiteSpace(emailList))
                {
                    return true;
                }

                using (SmtpClient smtpClient = new SmtpClient())
                {
                    using (MailMessage msg = new MailMessage())
                    {
                        msg.IsBodyHtml = true;
                        msg.To.Add(emailList);
                        msg.CC.Add(Config.Common_ErrorSubscribedEmailCc);
                        msg.Subject = "{0} : {1} {2}".Fill(Config.Common_Environment, mbi.Client.AppCode, Config.Common_ErrorSubscribedEmailSubject);
                        msg.Priority = MailPriority.High;

                        if (mailPieces.Count > 0)
                        {
                            #region Prepare email body

                            string downloadEmail_TD_SrNoStyle = "style='width:10%;border:solid windowtext 1.0pt;border-top:none;padding:0in 5.4pt 0in 5.4pt' valign='top' width='213'><p>";
                            string downloadEmail_TD_DescriptionStyle = "style='width:45%;border-top:none;border-left:none;border-bottom:solid windowtext 1.0pt;border-right:solid windowtext 1.0pt;padding:0in 5.4pt 0in 5.4pt'' valign='top' width='213'><p>";

                            StringBuilder sb = new StringBuilder(File.ReadAllText(Config.Common_ErrorSubscribedEmailTemplate));
                            sb = sb.Replace("<%FileName%>", mbi.MailBatch.BatchName);
                            sb = sb.Replace("<%yyyymmdd%>", Common.Now.UtcToClientTimeZone(mbi.Client.TimeZone).ToString("MM/dd/yyyy"));
                            sb = sb.Replace("<%hhmm%>", Common.Now.UtcToClientTimeZone(mbi.Client.TimeZone).ToString("hh:mm tt"));

                            var errorMPs = mailPieces.Where(mp => mp.ShippingStatus == ShippingStatus.Error.ToString());
                            StringBuilder errData = new StringBuilder();
                            foreach (var errMp in errorMPs)
                            {
                                errData.AppendLine("<tr><td {0}>{1}</td><td {2}>{3}</td><td{4}>{5}</td></tr>".Fill(downloadEmail_TD_SrNoStyle, errMp.BusinessFriendlyIdValue, downloadEmail_TD_DescriptionStyle, errMp.ErrorCode, downloadEmail_TD_DescriptionStyle, errMp.ErrorDesc));
                            }
                            sb = sb.Replace("<%trdata%>", errData.ToString());
                            msg.Body = sb.ToString();

                            #endregion
                        }

                        if (msg.Body.Length > 0)
                        {
                            smtpClient.Send(msg);
                            isEmailSent = true;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                log.Error(ex);
            }

            return isEmailSent;
        }

        private static void GenerateImmidiateReports(IClientService clientSvc, ICommonService commonSvc, MailBatchInfo mbi, List<MailPieces> mailPieces, Deliverable deliverable)
        {

            SFTChannel sftChannel = clientSvc.GetSFTChannelDetailsBySFTChannelId(mbi.MailBatch.SFTChannelId).Result;

            switch (sftChannel.Code.Split('_')[0])
            {
                case "AMC":
                    using (IAMCService amcSvc = new AMCService())
                    {
                        var errorRecords = mailPieces.Where(x => x.ShippingStatus == ShippingStatus.Error.ToString()).ToList();

                        if (errorRecords.Count > 0)
                        {
                            string errorReportFileName = $"Error-{mbi.BatchName}-{mbi.Client.AppCode}-{commonSvc.GetReportingSequence()}-{Common.Now.ToString("yyyyMMdd-HHmmss")}.txt";

                            string errorReportPath = Path.Combine(mbi.AMResponsePath, errorReportFileName);

                            StringBuilder errorData = amcSvc.AMCErrorReport(mailPieces);

                            File.WriteAllText(errorReportPath, errorData.ToString());
                        }

                        var pulledBackRecords = mailPieces.Where(x => x.ShippingStatus == ShippingStatus.PulledBack.ToString()).ToList();

                        if (pulledBackRecords.Count > 0)
                        {
                            string deliveryReportFileName = $"Delivery-{mbi.BatchName}-{mbi.Client.AppCode}-{commonSvc.GetReportingSequence()}-{Common.Now.ToString("yyyyMMdd-HHmmss")}.txt";

                            string deliveryReportPath = Path.Combine(mbi.AMResponsePath, deliveryReportFileName);

                            StringBuilder deliveryReport = amcSvc.AMCDeliveryReport(pulledBackRecords);

                            File.WriteAllText(deliveryReportPath, deliveryReport.ToString());

                        }
                        commonSvc.UpdateBatchPipeLineStatus(mbi.MailBatch.Id, BatchPipelineStatus.ReportPrepped, Common.Now).Wait();
                    }
                    break;
                case "ALASKA":
                    using (IAlaskaService alaskaSvc = new AlaskaService())
                    {
                        string errorReportFileName = "ER_{0}.csv".Fill(mbi.BatchName);
                        string errorReportPath = Path.Combine(mbi.AMResponsePath, errorReportFileName);
                        StringBuilder errorData = alaskaSvc.AlaskaErrorReport(mailPieces, mbi.Client.TimeZone, deliverable.Delimeter);
                        if (errorData != null)
                        {
                            File.WriteAllText(errorReportPath, errorData.ToString());
                        }
                        commonSvc.UpdateBatchPipeLineStatus(mbi.MailBatch.Id, BatchPipelineStatus.ReportPrepped, Common.Now).Wait();
                    }
                    break;
                default:
                    using (IGeneralService generalSvc = new GeneralService())
                    {
                        var errorOrPullbackMps = mailPieces.Where(mp => mp.ShippingStatus == ShippingStatus.Error.ToString() || mp.ShippingStatus == ShippingStatus.PulledBack.ToString()).ToList();
                        string responseReport = generalSvc.GeneralXMLReport(errorOrPullbackMps, mbi.MailBatch, mbi.Client.AppCode);

                        if (!string.IsNullOrWhiteSpace(responseReport))
                        {
                            string deliveryReportFileName = "{0}-{1}-{2}.xml".Fill(mbi.Client.AppCode, mbi.MailBatch.Id, commonSvc.GetReportingSequence());
                            string deliveryReportPath = Path.Combine(mbi.AMResponsePath, deliveryReportFileName);

                            File.WriteAllText(deliveryReportPath, responseReport);
                        }

                        commonSvc.UpdateBatchPipeLineStatus(mbi.MailBatch.Id, BatchPipelineStatus.ReportPrepped, Common.Now).Wait();

                        if (!mbi.Client.IsResponseRequired)
                        {
                            commonSvc.UpdateBatchPipeLineStatus(mbi.MailBatch.Id, BatchPipelineStatus.ReportedBack, Common.Now).Wait();
                        }
                    }
                    break;
            }
        }

        #endregion

        #region SubmitBatchesDocTypeWise
        public static void SubmitBatchToPrintVendor(string pvCode, bool isBundle, List<string> ptNames)
        {
            List<string> unprocessedPrintTrails = new List<string>();

            log.Info("SubmitBatchToPrintVendor Checking isBundle");

            if (isBundle)
            {
                try
                {
                    DateTime startDateTime = Common.EstToday.EstToUtc();
                    DateTime toDateTime = Common.Now;
                    DateTime endDateTime = new DateTime(toDateTime.Year, toDateTime.Month, toDateTime.Day, toDateTime.Hour, toDateTime.Minute, 0);
                    int bundlingTime = 0;

                    //Waiting Code for AuthoMail as well as BatchSummary
                    using (IPnSService pnsSvc = new PnSService())
                    {
                        while (!pnsSvc.CheckBatchesInQueue(startDateTime, endDateTime))
                        {
                            log.Debug("Queue Check Waiting...");

                            Thread.Sleep(6000);

                            //NOTE: If bundling is continueously running for 6 minutes then system will continue further for submitting batches to print vendor.
                            bundlingTime += 6000;
                            if (bundlingTime >= 360000)
                                break;
                        }
                    }
                }
                catch (Exception ex)
                {
                    var msg = "SubmitBatchToPrintVendor : Error occured in PCIJob Monitor while checking for batches in queue.";

                    log.Error(msg, ex);

                    MailUtility.SendUnexpectedExceptionEmail(Config.Exception_EmailTo, Config.Exception_EmailCc, $"{Config.Common_Environment} : {Config.Exception_EmailSubject}", msg);

                    //NOTE: Reprocess if any exception occured while getting bundling queue data check
                    Thread.Sleep(9000);

                    SubmitBatchToPrintVendor(pvCode, isBundle, ptNames);
                    return;
                }
            }

            log.Info("SubmitBatchToPrintVendor Completed Checking isBundle");

            log.Info("SubmitBatchToPrintVendor Inserting Loop Started");

            foreach (string ptName in ptNames)
            {
                try
                {
                    log.Info("Inserting Process Started For Print Trail {0}".Fill(ptName));
                    InsertStage(ptName, pvCode);
                    log.Info("Inserting Process Completed For Print Trail {0}".Fill(ptName));
                }
                catch (Exception ex)
                {
                    var msg = $"SubmitBatchToPrintVendor : Error occured while insert print trail batch details for PrintTrail - {ptName} with Error {ex.Message}";

                    log.Error(msg, ex);

                    MailUtility.SendUnexpectedExceptionEmail(Config.Exception_EmailTo, Config.Exception_EmailCc, Config.Exception_EmailSubject, msg);

                    //NOTE: Here System will add unprocessed print trails to process it once all other print trails are getting processed successfully.
                    unprocessedPrintTrails.Add(ptName);

                    continue;
                }
            }
            log.Info("SubmitBatchToPrintVendor Inserting Loop Ended");

            //NOTE: Here System will process unprocessed print trails.
            if (unprocessedPrintTrails.Count > 0)
            {
                log.Info("Processing Again Unprocessed PrintTrails {0}".Fill(unprocessedPrintTrails));
                SubmitBatchToPrintVendor(pvCode, isBundle, unprocessedPrintTrails);
                log.Info("Processing Completed Unprocessed PrintTrails {0}".Fill(unprocessedPrintTrails));
                return;
            }
            log.Info("SubmitBatchToPrintVendor Submit Process Call Started");
            //NOTE : Here system will try to submit bundle batches 5 times if any error is coming during execution

            30.TimesAttempt(() => SubmitBundledBatches(pvCode), Config.Exception_EmailTo, Config.Exception_EmailCc, Config.Exception_EmailSubject);

            log.Info("SubmitBatchToPrintVendor Submit Process Call Ended");
        }

        private static void InsertStage(string ptName, string pvCode)
        {
            using (IPnSService pnsSvc = new PnSService())
            {
                PrintTrailDetail ptDetail = pnsSvc.GetPrintTrailDetailByPrintTrailName(ptName, pvCode);

                if (ptDetail == null)
                {
                    log.Info("SubmitBatchToPrintVendor : Print Trail {0} is not exist in the system. Please verify it.".Fill(ptName));
                    return;
                }

                List<MailPieceDetail> mpDetails = pnsSvc.GetMailPieceDataByPrintTrailId(ptDetail.PrintTrailId);

                if (mpDetails == null || mpDetails.Count == 0)
                {
                    log.Info("SubmitBatchToPrintVendor : Submit Batches job queue is empty for Print Trail {0}".Fill(ptName));
                    return;
                }

                if (ptDetail.VendorCode == "NORDIS")
                {
                    var mpDetailsGroupByShipperId = mpDetails.GroupBy(mp => mp.ShipperId);
                    foreach (var mailPieces in mpDetailsGroupByShipperId)
                    {
                        var mpByDueDate = mailPieces.GroupBy(mp => mp.MailPieceDueDate.UtcToEst().Date).ToList();

                        foreach (var dueDate in mpByDueDate)
                        {
                            InsertPrintTrailBatchDetails(dueDate.ToList(), ptDetail, dueDate.Key);
                        }
                    }
                }
                else
                {
                    InsertPrintTrailBatchDetails(mpDetails, ptDetail, null);
                }
            }
        }

        private static void InsertPrintTrailBatchDetails(List<MailPieceDetail> mpDetails, PrintTrailDetail ptDetail, DateTime? dueDate)
        {
            //For divert primary key issue we are using starting number as 90001
            int sequenceNo = 90001;
            PrintTrailBatch ptBatchDetail;

            ptBatchDetail = new PrintTrailBatch()
            {
                PrintTrailId = ptDetail.PrintTrailId,
                ShipperId = ptDetail.ShipperId
            };

            using (IPnSService pnsSvc = new PnSService())
            {
                using (TransactionScope scope = new TransactionScope())
                {
                    log.Info("Inserting Data Started.");
                    ptBatchDetail.Id = pnsSvc.InsertPrintTrailBatchDetail(ptBatchDetail);
                    log.Info("Inserting Data Successfull.");

                    mpDetails.ForEach(mp =>
                    {
                        if (mp.ShippingStatus == ShippingStatus.PulledBack.ToString() || mp.ShippingStatus == ShippingStatus.Error.ToString())
                            mp.SequenceNo = -1;
                        else
                        {
                            mp.PrintTrailBatchId = ptBatchDetail.Id;
                            mp.SequenceNo = sequenceNo++;
                        }
                    });

                    var maxSequenceNo = mpDetails.Max(p => p.SequenceNo);

                    mpDetails.ForEach(mrdf =>
                    {
                        if (mrdf.SequenceNo == -1)
                        {
                            mrdf.SequenceNo = ++maxSequenceNo;
                        }
                    });

                    pnsSvc.UpdatePrintBatchId(ptBatchDetail.Id, mpDetails);

                    if (ptDetail.VendorCode == "NORDIS")
                    {
                        if (ptDetail.TrailName.Contains("FIRSTCLASS"))
                        {
                            if (dueDate.Value.Date == Common.EstToday.Date)
                            {
                                ptBatchDetail.PrintBatchName = $"{ptDetail.BusinessCode}_{ptBatchDetail.Id}_{ptDetail.TrailName}_SAMEDAY";
                            }
                            else
                            {
                                ptBatchDetail.PrintBatchName = $"{ptDetail.BusinessCode}_{ptBatchDetail.Id}_{ptDetail.TrailName}_NEXTDAY";
                            }
                        }
                        else
                        {
                            ptBatchDetail.PrintBatchName = $"{ptDetail.BusinessCode}_{ptBatchDetail.Id}_{ptDetail.TrailName}";
                        }
                    }
                    else
                    {
                        ptBatchDetail.PrintBatchName = $"{ptDetail.BusinessCode}_{ptBatchDetail.Id}_{ptDetail.TrailName}";
                    }

                    log.Info("Updating Data Started For PrintTrailBatch.");
                    pnsSvc.UpdatePrintTrailBatchDetail(ptBatchDetail);
                    log.Info("Updating Data Started For PrintTrailBatch.");

                    scope.Complete();
                }
            }
        }

        public static void SubmitBundledBatches(string pvCode)
        {
            using (IPnSService pnsSvc = new PnSService())
            {
                //NOTE : Here system will process not submitted batches if any error occured while getting any type of data. 
                //NOTE : It will be used specifically for those print vendors because they all have fix sweeps.
                var notSubmittedList = pnsSvc.GetNotSubmittedPrintBatchDetailByPrintVendorCode(pvCode);

                while (notSubmittedList.Count > 0)
                {
                    log.Info("Submit Bundle Process Started");
                    SubmitBatches(notSubmittedList, pvCode);
                    log.Info("Submit Bundle Process Completed");

                    notSubmittedList = pnsSvc.GetNotSubmittedPrintBatchDetailByPrintVendorCode(pvCode);
                }
            }
        }

        private static void SubmitBatches(List<PrintTrailBatch> ptBatchList, string pvCode)
        {
            Parallel.ForEach(ptBatchList, (ptBatch) =>
            {
                ProcessPrintTrailBatches(ptBatch, pvCode);
            });
        }

        private static void ProcessPrintTrailBatches(PrintTrailBatch ptBatch, string pvCode)
        {
            try
            {
                log.Info("Prepped Stage Execution Started For PrintTrailBatchId - {0}".Fill(ptBatch.Id));
                PrepAndUploadStage(ptBatch);
                log.Info("Prepped Stage Execution Completed For PrintTrailBatchId - {0}".Fill(ptBatch.Id));
            }
            catch (Exception ex)
            {
                if (ex.Message.Contains("connection attempt failed") || ex.Message.Contains("connected party did not properly respond") || ex.Message.Contains("established connection failed") || ex.Message.Contains("target machine actively refused it"))
                {
                    var subject = Config.Common_Environment + $" : {pvCode} SFT Site Connection issue";
                    var connectionMsg = "Error occured while connecting to Print Vendor {0}'s SFT Site with <br/> below exception <br/>{1}".Fill(pvCode, ex.Message);
                    log.Error(ex);
                    MailUtility.SendUnexpectedExceptionEmail(Config.Exception_EmailTo, Config.Exception_EmailCc, subject, connectionMsg);
                    Thread.Sleep(60000);
                    return;
                }

                var msg = "SubmitBatchToPrintVendor : Error occured while uploading batch to print vendor for PrintTrailBatchId - {0}".Fill(ptBatch.Id);
                log.Error(msg, ex);

                MailUtility.SendUnexpectedExceptionEmail(Config.Exception_EmailTo, Config.Exception_EmailCc, $"{Config.Common_Environment} : {Config.Exception_EmailSubject}", msg + $"<br/> <b>Error Message</b> <br/> {ex}");

                return;
            }

            try
            {
                log.Info("Submitted Stage Execution Started For PrintTrailBatchId - {0}".Fill(ptBatch.Id));
                SubmitStage(ptBatch);
                log.Info("Submitted Stage Execution Completed For PrintTrailBatchId - {0}".Fill(ptBatch.Id));
            }
            catch (Exception ex)
            {
                if (ex.Message.Contains("connection attempt failed") || ex.Message.Contains("connected party did not properly respond") || ex.Message.Contains("established connection failed") || ex.Message.Contains("target machine actively refused it"))
                {
                    var subject = Config.Common_Environment + $" : {pvCode} SFT Site Connection issue";
                    var connectionMsg = "Error occured while connecting to Print Vendor {0}'s SFT Site with <br/> below exception <br/>{1}".Fill(pvCode, ex.Message);
                    log.Error(ex);
                    MailUtility.SendUnexpectedExceptionEmail(Config.Exception_EmailTo, Config.Exception_EmailCc, subject, connectionMsg);
                    Thread.Sleep(60000);
                    return;
                }

                var msg = "SubmitBatchToPrintVendor : Error occured while updating Batch Status for PrintTrailBatchId - {0}".Fill(ptBatch.Id);
                log.Error(msg, ex);

                MailUtility.SendUnexpectedExceptionEmail(Config.Exception_EmailTo, Config.Exception_EmailCc, $"{Config.Common_Environment} : {Config.Exception_EmailSubject}", msg + $"<br/> <b>Error Message</b> <br/> {ex}");

                return;
            }
        }

        private static void PrepAndUploadStage(PrintTrailBatch ptBatchDetails)
        {
            log.Info($"PrepAndUploadStage Processing Started For PrintTrailBatchId : {ptBatchDetails.Id}");

            using (IPnSService pnsSvc = new PnSService())
            {
                var ptDetails = pnsSvc.GetPrintTrailDetailByPrintTrailId(ptBatchDetails.PrintTrailId);

                log.Info($"Fetching MailPiece List : {ptBatchDetails.Id}");

                var mpList = pnsSvc.GetMailPieceDataByPrintTrailBatchId(ptBatchDetails.Id);

                if (mpList.Count == 0)
                {
                    log.Info("System did not find any records with PrintTrailBatchId : {0}.".Fill(ptBatchDetails.Id));
                    return;
                }

                if (ptDetails.SimulateTrail == false)
                {
                    if (ptDetails.VendorCode == "CL_DALLAS")
                    {
                        log.InfoFormat("Uploading Dallas Started For PrintTrailBatchId : {0}", ptBatchDetails.Id);
                        CreateDallasBatch(mpList, ptDetails, ptBatchDetails);
                        log.InfoFormat("Uploading Dallas Completd For PrintTrailBatchId : {0}", ptBatchDetails.Id);
                    }
                    else
                    {
                        log.InfoFormat("Preparing Nordis Started For PrintTrailBatchId : {0}", ptBatchDetails.Id);

                        //NOTE: Bundling folder structure will be like : BundlingRoot/PrintTrailBatchId/Request & Response
                        var batchRequestPath = Path.Combine(Config.PnS_BundlingRootFolder, ptBatchDetails.Id.ToString(), Config.PnS_BundlingRequestFolderName);

                        var batchResponsePath = Path.Combine(Config.PnS_BundlingRootFolder, ptBatchDetails.Id.ToString(), Config.PnS_BundlingResponseFolderName);

                        log.InfoFormat("Creating Batch Folders For PrintTrailBatchId : {0}", ptBatchDetails.Id);
                        batchRequestPath.CreateDirectoryIfNotExist();
                        Thread.Sleep(1000);
                        batchResponsePath.CreateDirectoryIfNotExist();

                        //For NORDIS OR Any Other Print Vendor
                        var zipFilePath = Path.Combine(batchRequestPath, ptBatchDetails.PrintBatchName + ".zip");
                        var xmlFilePath = Path.Combine(batchRequestPath, ptBatchDetails.PrintBatchName + ".xml");

                        log.InfoFormat("Creating Batch For PrintTrailBatchId : {0}", ptBatchDetails.Id);
                        string batchPath = CreateNordisBatch(mpList, ptBatchDetails, zipFilePath, xmlFilePath);
                        log.InfoFormat("Creating Batch For PrintTrailBatchId : {0}", ptBatchDetails.Id);

                        log.InfoFormat("Uploading Started For PrintTrailBatchId : {0}", ptBatchDetails.Id);
                        UploadBatchToPrintVendorSite(batchPath, ptDetails);
                        log.InfoFormat("Uploading Completd For PrintTrailBatchId : {0}", ptBatchDetails.Id);

                        log.InfoFormat("Preparing Nordis Completd For PrintTrailBatchId : {0}", ptBatchDetails.Id);
                    }
                }
            }

            log.Info($"PrepAndUploadStage Processing Completed For PrintTrailBatchId : {ptBatchDetails.Id}");
        }



        #region Dallas Upload
        private static void CreateDallasBatch(List<MailPieceDetail> mpList, PrintTrailDetail ptDetails, PrintTrailBatch ptBatchDetail)
        {
            SFTUtil sftSite = new SFTUtil(ptDetails.Protocol.ParseEnum<SFT_ProtocolType>(), ptDetails.Host, ptDetails.UserName, ptDetails.Password,
                60000);

            sftSite.Connect();
            var sw = new Stopwatch();
            sw.Start();

            UploadBatchToInternalPrintVendorSite(Config.Common_AuthoMailRootFolder, sftSite, mpList, ptDetails, ptBatchDetail);

            sw.Stop();
            var time = sw.Elapsed;

            log.DebugFormat("Total time spent : {0} For Dallas Batch", time);
            sftSite.Disconnect();
        }

        private static void UploadBatchToInternalPrintVendorSite(string amRootPath, SFTUtil sftSite, List<MailPieceDetail> mailPiecesDetails, PrintTrailDetail printTrailDetail, PrintTrailBatch ptBatchDetail)
        {
            using (IPnSService pnsSvc = new PnSService())
            {
                var dallasBatchTimings = pnsSvc.GetDallasBatchTimingsFromTable();

                mailPiecesDetails.ForEach(mp =>
                {
                    mp.DallasBatchName = dallasBatchTimings.SingleOrDefault(x => x.IsSaturday == mp.EffectiveReceivedOnEst.Value.IsSaturday() && x.AppCode == mp.AppCode && x.ShippingCarrier == mp.ShippingCarrier && x.ShippingServiceType == mp.ShippingServiceType && (mp.EffectiveReceivedOnEst.Value >= (mp.EffectiveReceivedOnEst.Value.Date + x.StartTime) && mp.EffectiveReceivedOnEst.Value <= (mp.EffectiveReceivedOnEst.Value.Date + x.EndTime))).BatchName;
                });

                var mpGroupesBySweep = mailPiecesDetails.GroupBy(x => new { x.AppCode, x.DallasBatchName, EffectiveDate = x.EffectiveReceivedOnEst.Value.Date });

                foreach (var mpGroup in mpGroupesBySweep)
                {
                    if (ptBatchDetail.IsSinglePdf)
                    {
                        var batchUploadPath = Path.Combine(printTrailDetail.FromADEDir, mpGroup.Key.AppCode, mpGroup.Key.EffectiveDate.ToString("MMddyyyy"), mpGroup.Key.DallasBatchName);

                        var batchRequestPath = Path.Combine(Config.PnS_BundlingRootFolder, ptBatchDetail.Id.ToString(), Config.PnS_BundlingRequestFolderName);

                        log.InfoFormat("Creating Dallas Batch Folders For Single Pdf PrintTrailBatchId : {0}", ptBatchDetail.Id);
                        batchRequestPath.CreateDirectoryIfNotExist();
                        Thread.Sleep(1000);

                        if (!sftSite.IsDownloadDirectoryAvailable(batchUploadPath))
                            sftSite.CreateDirectory(batchUploadPath);

                        var mpgroupedByConfiguration = mpGroup.GroupBy(x => new { x.ShippingCarrier, x.ShippingServiceType, x.EnvelopeName, x.Inserts, x.PrintSize });

                        foreach (var mpByConfig in mpgroupedByConfiguration)
                        {
                            var insertsNames = !mpByConfig.Key.Inserts.IsNullOrWhiteSpace() ? $"-{mpByConfig.Key.Inserts.Replace(",", "_")}" : "";

                            var mpFilePathsData = mpByConfig.Select(x => Path.Combine(Path.Combine(amRootPath, mpGroup.Key.AppCode, x.MailBatchId.ToString(), "PnSRequest", x.PDFFileName))).ToList();

                            string mergedPdfFileName = $"{ptBatchDetail.Id}-{mpGroup.Key.DallasBatchName}-{mpGroup.Key.AppCode}-{mpByConfig.Key.ShippingCarrier}-{mpByConfig.Key.ShippingServiceType}-{mpByConfig.Key.EnvelopeName}{insertsNames}.pdf";

                            string mergedPdfFilePath = Path.Combine(batchRequestPath, mergedPdfFileName);

                            if (mpFilePathsData.Count == 1)
                            {
                                File.Copy(mpFilePathsData.SingleOrDefault(), mergedPdfFilePath, true);
                            }
                            else
                            {
                                mpFilePathsData.Add(mergedPdfFilePath);

                                if (File.Exists(mergedPdfFilePath))
                                {
                                    File.Delete(mergedPdfFilePath);
                                }

                                PdfUtil.MergePDFs(mpFilePathsData.ToArray());
                            }

                            string pdfDestPath = Path.Combine(batchUploadPath, mergedPdfFileName);

                            sftSite.UploadFile(Path.Combine(batchRequestPath, mergedPdfFileName), pdfDestPath);

                            pnsSvc.UpdateBulkFilePathForDallas(mpGroup.ToList(), pdfDestPath);
                        }
                    }
                    else
                    {
                        var mpgroupedByConfiguration = mpGroup.GroupBy(x => new { x.ShippingCarrier, x.ShippingServiceType, x.EnvelopeName, x.Inserts, x.PrintSize });

                        foreach (var mpByConfig in mpgroupedByConfiguration)
                        {
                            var insertsNames = !mpByConfig.Key.Inserts.IsNullOrWhiteSpace() ? $"-INSERTS" : "";

                            var batchUploadPath = Path.Combine(printTrailDetail.FromADEDir, mpGroup.Key.AppCode, mpGroup.Key.EffectiveDate.ToString("MMddyyyy"), mpGroup.Key.DallasBatchName, mpByConfig.Key.ShippingCarrier + "_" + mpByConfig.Key.ShippingServiceType + "_" + mpByConfig.Key.PrintSize, $"{mpByConfig.Key.EnvelopeName}{insertsNames}");

                            if (!sftSite.IsDownloadDirectoryAvailable(batchUploadPath))
                                sftSite.CreateDirectory(batchUploadPath);

                            foreach (var mailPiece in mpByConfig)
                            {
                                string localFilePath = Path.Combine(amRootPath, mailPiece.AppCode, mailPiece.MailBatchId.ToString(), "PnSRequest", mailPiece.PDFFileName);

                                string fullFilePath = Path.Combine(batchUploadPath, mailPiece.PDFFileName);

                                sftSite.UploadFile(localFilePath, fullFilePath);

                                pnsSvc.UpdateBulkFilePathForDallas(new List<MailPieceDetail>() { mailPiece }, fullFilePath);
                            }
                        }
                    }

                    if (ptBatchDetail.IsManifestRequired)
                    {
                        var manifestUploadPath = Path.Combine(printTrailDetail.FromADEDir, mpGroup.Key.AppCode, mpGroup.Key.EffectiveDate.ToString("MMddyyyy"), mpGroup.Key.DallasBatchName);

                        var batchRequestPath = Path.Combine(Config.PnS_BundlingRootFolder, ptBatchDetail.Id.ToString(), Config.PnS_BundlingRequestFolderName);

                        var barcode = $"BS{ptBatchDetail.Id}{mpGroup.Key.AppCode}{mpGroup.Key.DallasBatchName}{mpGroup.Key.EffectiveDate.ToString("MMddyyyy")}";

                        log.InfoFormat("Creating Dallas Batch Folders For Barcode Manifest Pdf PrintTrailBatchId : {0}", ptBatchDetail.Id);
                        batchRequestPath.CreateDirectoryIfNotExist();
                        Thread.Sleep(1000);

                        GenerateBarcodeManifest(barcode, batchRequestPath, manifestUploadPath, ptBatchDetail, mpGroup.ToList(), sftSite);

                        pnsSvc.UpdateBarcodeNumberForDallas(mpGroup.ToList(), barcode);
                    }
                }
            }
        }

        private static void GenerateBarcodeManifest(string barcode, string batchRequestPath, string submitDir, PrintTrailBatch ptBatchDetail, List<MailPieceDetail> mailPiecesDetails, SFTUtil sftSite)
        {
            var manifestPdfFileName = $"{barcode}-Manifest.pdf";

            var manifestOutputPath = Path.Combine(batchRequestPath, manifestPdfFileName);

            var groupingData = mailPiecesDetails.GroupBy(x => new { x.AppCode, x.ShippingCarrier, x.ShippingServiceType, IsBRE = x.Inserts.IsNullOrWhiteSpace() ? false : true });

            var smartDocData = groupingData.Select(x => new { x.Key.AppCode, x.Key.ShippingCarrier, x.Key.ShippingServiceType, x.Key.IsBRE, TotalPackages = x.Count(), TotalPages = x.Sum(p => p.TotalPages) }).ToList();

            dynamic objData = new { Barcode = barcode, smartDocData };

            PdfUtil.GenerateBarcodeManifest(Config.Common_DocGen_API, Config.PnS_ManifestTemplatePath, manifestOutputPath, objData);

            string manifestDestPath = Path.Combine(submitDir, manifestPdfFileName);

            sftSite.UploadFile(manifestOutputPath, manifestDestPath);
        }
        #endregion

        #region Nordis Upload
        private static string CreateNordisBatch(List<MailPieceDetail> mpList, PrintTrailBatch ptBatchDetail, string zipFilePath, string xmlFilePath)
        {
            var shippingMethod = mpList.Select(x => new { x.ShippingCarrier, ShippingServiceType = x.ShippingServiceType == "IMB" ? "FIRSTCLASS" : x.ShippingServiceType }).Distinct().First();

            List<Package> packageData = new List<Package>();
            PrintRequest printRequestXml = new PrintRequest();
            printRequestXml.JobId = ptBatchDetail.Id;
            printRequestXml.ShippingMethod = shippingMethod.ShippingCarrier.ParseEnum<ShippingMethod>();
            printRequestXml.ShippingServiceType = shippingMethod.ShippingServiceType.ParseEnum<Nordis.Lib.ShippingServiceType>();

            if (File.Exists(zipFilePath))
            {
                log.Debug("File was already exist on path {0}.".Fill(zipFilePath));
                File.Delete(zipFilePath);
            }

            using (ZipArchive newFile = ZipFile.Open(zipFilePath, ZipArchiveMode.Create))
            {
                foreach (var package in mpList)
                {
                    var packageInfo = new Package()
                    {
                        PieceId = package.MailPieceId.Value,
                        FileName = package.PDFFileName,
                        DueDate = package.MailPieceDueDate.UtcToEst(),
                        TotalSheets = package.TotalSheets,
                        ClientCode = package.Alias == "DELFUS" ? $"{package.Alias}_{package.CustomerId}" : package.Alias,
                        IsForeignAddress = package.IsForeignAddress,
                        TotalImages = package.TotalPages,
                        PaperSize = package.PrintSize,
                        PrintFormat = package.PrintFormat.ParseEnum<PrintFormat>(),
                        BREPartNo = package.InsertsPartNos,
                        BREDesc = package.Inserts,
                        DocumentCode = package.DocumentCode,
                        QCReqd = package.IsQCRequested
                    };

                    if (package.IsChecks)
                    {
                        var totalChecks = package.ChecksPageNumbers.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Length;

                        packageInfo.NT_DOCID_1_TotalImages = totalChecks;
                        packageInfo.NT_DOCID_1_TotalSheets = totalChecks;

                        packageInfo.NT_DOCID_2_TotalImages = (package.TotalPages - totalChecks);
                        packageInfo.NT_DOCID_2_TotalSheets = (package.TotalPages - totalChecks);
                    }

                    printRequestXml.Packages.Add(packageInfo);

                    //NOTE:Here we are directly creating Zip with Bundling into another path
                    //We have folder structure like PCIRoot/AppCode/JobId/PCIRequest
                    var localFilePath = Path.Combine(Config.Common_AuthoMailRootFolder, package.AppCode, package.MailBatchId.ToString(), "PnSRequest", package.PDFFileName);
                    newFile.CreateEntryFromFile(localFilePath, package.PDFFileName);
                }

                File.WriteAllText(xmlFilePath, printRequestXml.ToXml());
                //make an entry for mrdf file after making entries of files into zip
                newFile.CreateEntryFromFile(xmlFilePath, Path.GetFileName(xmlFilePath));
            }

            //NOTE : Here system is storing file size of received pdf in KB
            FileInfo fileInfo = new FileInfo(zipFilePath);
            ptBatchDetail.ZipFileSize = (fileInfo.Length / 1024);

            using (IPnSService pnsSvc = new PnSService())
            {
                pnsSvc.UpdatePrintTrailBatchDetail(ptBatchDetail);
            }

            return zipFilePath;
        }

        private static void UploadBatchToPrintVendorSite(string zipFilePath, PrintTrailDetail ptDetails)
        {
            log.Debug("Started SFT Connection To {0}".Fill(ptDetails.VendorCode));
            SFTUtil sftSite = new SFTUtil(ptDetails.Protocol.ParseEnum<SFT_ProtocolType>(), ptDetails.Host, ptDetails.UserName, ptDetails.Password,
               60000);
            sftSite.Connect();
            log.Debug("SFT Connection successfull To {0}".Fill(ptDetails.VendorCode));
            var sw = new Stopwatch();
            sw.Start();

            sftSite.UploadFile(zipFilePath, string.Format("{0}/{1}.uploading", ptDetails.FromADEDir, Path.GetFileNameWithoutExtension(zipFilePath)), false, false);

            sw.Stop();
            var time = sw.Elapsed;
            log.DebugFormat("Total time spent : {0} For Batch : {1}", time, Path.GetFileNameWithoutExtension(zipFilePath));

            sftSite.Disconnect();
            log.Debug("SFT Connection disconnected with {0}".Fill(ptDetails.VendorCode));

        }
        #endregion

        private static void SubmitStage(PrintTrailBatch ptBatchDetails)
        {

            using (IPnSService pnsSvc = new PnSService())
            {
                //Get total counts of envelope / BRE envelopes used for valid mail pieces.
                Dictionary<int?, int> envelopeData = new Dictionary<int?, int>();

                var ptDetails = pnsSvc.GetPrintTrailDetailByPrintTrailId(ptBatchDetails.PrintTrailId);

                var mpList = pnsSvc.GetMailPieceDataByPrintTrailBatchId(ptBatchDetails.Id);

                #region Envelope Stock Update
                //After Updating status of Batch System is going to update envelope inventory stock.
                var envelopes = mpList.GroupBy(c => c.EnvelopeId);

                #region Calculate Inserts used in data
                var insertIds = mpList.Where(e => !e.Inserts.IsNullOrWhiteSpace()).Select(c => c.InsertsIds);

                Dictionary<int, int> insertCounts = new Dictionary<int, int>();
                foreach (var inserts in insertIds)
                {
                    var insertIdValues = inserts.Split(new string[] { "|" }, StringSplitOptions.RemoveEmptyEntries).Select(id => int.Parse(id));

                    foreach (var id in insertIdValues)
                    {
                        if (insertCounts.ContainsKey(id))
                        {
                            insertCounts[id] += 1;
                        }
                        else
                        {
                            insertCounts.Add(id, 1);
                        }
                    }
                }
                #endregion

                foreach (var env in envelopes.Where(e => e.Key != null))
                {
                    envelopeData.Add(env.Key, mpList.Count(mp => mp.EnvelopeId == env.Key));
                }

                foreach (var insertEnv in insertCounts)
                {
                    if (envelopeData.ContainsKey(insertEnv.Key))
                    {
                        envelopeData[insertEnv.Key] += insertEnv.Value;
                    }
                    else
                    {
                        envelopeData.Add(insertEnv.Key, insertEnv.Value);
                    }
                }
                #endregion

                SFTUtil sftSite = new SFTUtil(ptDetails.Protocol.ParseEnum<SFT_ProtocolType>(), ptDetails.Host, ptDetails.UserName, ptDetails.Password,
                   60000);

                sftSite.Connect();

                log.DebugFormat("Updating status started For PrintTrailBatchId : {0}", ptBatchDetails.Id);

                using (TransactionScope scope = new TransactionScope())
                {
                    //Reason for maintaining this time because it should reflect same for 
                    var currentTime = Common.Now;

                    pnsSvc.UpdateSubmittedForAllResReceivedBatch(ptBatchDetails.Id, currentTime);

                    pnsSvc.UpdatePrintTrailBatchStatus(ptBatchDetails.Id, BatchPipelineStatus.SubmittedToShipping, currentTime);

                    //NOTE : Here we are inserting used envelope stock by PrintTrailBatch in EnvelopeUsage table
                    pnsSvc.UpdateEnvelopeInventory(ptBatchDetails, envelopeData);

                    if (ptDetails.VendorCode != "CL_DALLAS")
                    {
                        string serverFilePath = "{0}/{1}.uploading".Fill(ptDetails.FromADEDir, ptBatchDetails.PrintBatchName);
                        if (sftSite.IsFileAvailable(serverFilePath))
                            sftSite.RenameFile(serverFilePath, "{0}/{1}.zip".Fill(ptDetails.FromADEDir, ptBatchDetails.PrintBatchName));

                        MailUtility.SendBatchSubmittedNotificationEmail(ptDetails.VendorCode, ptDetails.PrintVendorCode, "{0}.zip".Fill(ptBatchDetails.PrintBatchName), mpList.Count, mpList.Sum(c => c.TotalPages));
                    }

                    scope.Complete();
                }

                log.DebugFormat("Updating status completed For PrintTrailBatchId : {0}", ptBatchDetails.Id);

                sftSite.Disconnect();
            }
        }
        #endregion

        internal static bool GetSubmittedPnSResponses()
        {
            var processedCount = 0;

            using (IMailBatchService mailBatchService = new MailBatchService())
            {
                log.Debug("Get submitted job started.");
                var submittedPrintBatches = mailBatchService.GetSubmittedPrintBatchDetails();

                if (submittedPrintBatches.Count == 0)
                {
                    log.Debug("Response download Job queue is empty.");
                    return false;
                }

                Parallel.ForEach(submittedPrintBatches, (printBatch) =>
                {
                    using (ICommonService commonSvc = new CommonService())
                    {
                        try
                        {
                            string triggerFilePath = Path.Combine(Config.Core_PnS_SFT_RootDir, printBatch.AppCode, $"{printBatch.SubmittedBatchName}.rpt");
                            string responseFileName = $"{printBatch.SubmittedBatchName}-res.xml";
                            string responseFilePath = Path.Combine(Config.Core_PnS_SFT_RootDir, printBatch.AppCode, responseFileName);

                            if (!File.Exists(triggerFilePath))
                            {
                                return;
                            }

                            string amPnSResponseDir = Path.Combine(Config.Common_AuthoMailRootFolder, printBatch.AppCode, Util.PnSResponsesFolderName);
                            string amPnSResponseFilePath = Path.Combine(amPnSResponseDir, responseFileName);

                            DateTime responseReceivedOn = File.GetLastWriteTimeUtc(responseFilePath);

                            Directory.CreateDirectory(amPnSResponseDir);

                            File.Copy(responseFilePath, amPnSResponseFilePath, true);

                            File.Delete(triggerFilePath);

                            File.Delete(responseFilePath);

                            commonSvc.UpdatePrintBatchPipeLineStatus(printBatch.PrintBatchId, BatchPipelineStatus.ShippingResponseReceived, responseReceivedOn);

                            Interlocked.Increment(ref processedCount);
                        }
                        catch (Exception ex)
                        {
                            var errorMsg = "Error occured while downloading response from PnS Service : {0} ".Fill(ex);
                            log.Error(errorMsg, ex);
                            MailUtility.SendUnexpectedExceptionEmail(Config.Exception_EmailTo, Config.Exception_EmailCc, $"{Config.Common_Environment} : {Config.Exception_EmailSubject}", errorMsg);
                        }
                    }
                });
                log.Debug("Get submitted job completed.");
            }
            return processedCount > 0;
        }

        internal static bool ProcessPnSResponses()
        {
            log.Debug("Process PnS response job is started.");

            using (IMailBatchService mailBatchService = new MailBatchService())
            {
                var responseReceivedPrintBatches = mailBatchService.GetResponseReceivedPrintBatchDetails();

                if (responseReceivedPrintBatches.Count == 0)
                {
                    log.Debug("Response process job queue is empty.");
                    return false;
                }

                //Parallel.ForEach(responseReceivedPrintBatches, (printBatch) =>
                //{
                foreach (var printBatch in responseReceivedPrintBatches)
                {
                    using (IMailBatchService mailBatchSvc = new MailBatchService())
                    using (IClientService clientSvc = new ClientService())
                    using (ICommonService commonSvc = new CommonService())
                    using (IMailPieceService mailPieceSvc = new MailPieceService())
                    using (IReportService reportSvc = new ReportService())
                    {
                        try
                        {
                            var printBatchMailPieces = reportSvc.GetMailPiecesDataFromPrintBatchId(printBatch.PrintBatchId);

                            // Here we have changed path of pnsresponse to process from "AMRoot/ClientCode/PnSResponses/AppCode_PrintBatchId-res.xml" because now we have multiple batches mail pieces in printbatch table

                            string printbatchResponseFilePath = Path.Combine(Config.Common_AuthoMailRootFolder, printBatch.AppCode, Util.PnSResponsesFolderName, $"{printBatch.SubmittedBatchName}-res.xml");

                            var pnsResponse = PnSResponse.LoadXml(File.ReadAllText(printbatchResponseFilePath));

                            var responseLookup = new Dictionary<Guid, PCI.Lib.MailPieceReport>();

                            pnsResponse.MailPackageReport.ForEach(mpr => responseLookup.Add(mpr.UniqueId, mpr));

                            printBatchMailPieces.ForEach(row =>
                            {
                                var mailPackage = responseLookup[row.UniqueId];

                                if (mailPackage.MailPieceStatus == MailPieceStatus.Error)
                                {
                                    row.ErrorCode = Enum.ToObject(typeof(ErrorTypes), mailPackage.ErrId).ToString();
                                    row.ErrorDesc = mailPackage.ErrDesc;
                                    row.MissedSLAReason = MissedSLAReason.NA;
                                }
                                else if (mailPackage.MailPieceStatus == MailPieceStatus.PulledBack)
                                {
                                    row.PulledBackOn = mailPackage.PulledBackOn;
                                    row.MissedSLAReason = MissedSLAReason.NA;
                                }
                                else if (mailPackage.MailPieceStatus == MailPieceStatus.Shipped)
                                {
                                    row.PrintedOn = mailPackage.PrintedOn;
                                    row.ShippedOn = mailPackage.ShippedOn;
                                    row.ShippingCost = mailPackage.PostageCost != 0.00M ? mailPackage.PostageCost : row.ShippingCost;
                                    row.Weight = mailPackage.WeightMeasured;
                                    row.IsQCPerformed = mailPackage.IsQCPerformed;
                                    row.MissedSLAReason = GetMissedSLAReason(mailPieceSvc, commonSvc, row);
                                }
                                row.ShippingStatus = mailPackage.MailPieceStatus.ToString();

                                mailPieceSvc.UpdateBatchMailPieceShippingStatusDetails(row);
                            });

                            //Updates PrintBatches Status values
                            commonSvc.UpdatePrintBatchStatus(printBatch.PrintBatchId, pnsResponse.BatchStatus.ToString(), pnsResponse.StatusDescription);

                            var increamentalReportingChannels = Config.Core_IncrementalReportingChannelCodes.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries).ToList();

                            increamentalReportingChannels = increamentalReportingChannels.Select(c => c + "_" + Config.Common_Environment).ToList();

                            string channelCode = clientSvc.GetSFTChannelDetailsBySFTChannelId(printBatch.SFTChannelId).Result.Code;

                            MailBatches mailBatch = reportSvc.GetMailBatchDataFromMailBatchId(printBatch.MailBatchId);

                            Client client = clientSvc.GetClientById(mailBatch.ClientId.Value);

                            if (increamentalReportingChannels.Contains(channelCode))
                            {
                                string amResponsePath = Path.Combine(Config.Common_AuthoMailRootFolder, printBatch.AppCode, Util.AMResponseFolderName, printBatch.PrintBatchId.ToString());

                                amResponsePath.CreateDirectoryIfNotExist();

                                switch (channelCode.Split('_')[0].ToUpper())
                                {
                                    case "AMC":
                                        using (IAMCService amcSvc = new AMCService())
                                        {
                                            StringBuilder deliveryReport = amcSvc.AMCDeliveryReport(printBatchMailPieces);

                                            if (deliveryReport != null)
                                            {
                                                string deliveryReportFileName = $"Delivery-{mailBatch.BatchName}-{client.AppCode}-{commonSvc.GetReportingSequence()}-{Common.Now.ToString("yyyyMMdd-HHmmss")}.txt";

                                                string deliveryReportPath = Path.Combine(amResponsePath, deliveryReportFileName);

                                                File.WriteAllText(deliveryReportPath, deliveryReport.ToString());
                                            }
                                        }
                                        break;
                                    default:
                                        using (IGeneralService generalSvc = new GeneralService())
                                        {
                                            string responseReport = generalSvc.GeneralXMLReport(printBatchMailPieces, mailBatch);

                                            if (!string.IsNullOrWhiteSpace(responseReport))
                                            {
                                                string deliveryReportFileName = "{0}-{1}-{2}.xml".Fill(mailBatch.Clients.AppCode, mailBatch.Id, commonSvc.GetReportingSequence());
                                                string deliveryReportPath = Path.Combine(amResponsePath, deliveryReportFileName);

                                                File.WriteAllText(deliveryReportPath, responseReport);
                                            }
                                        }
                                        break;
                                }

                                mailBatchSvc.UpdatePrintBatchPipelineStatus(printBatch.PrintBatchId, BatchPipelineStatus.ReportPrepped, Common.Now);
                            }

                            var mailPiecesData = mailPieceSvc.GetMailPiecesByMailBatchId(printBatch.MailBatchId);
                            var pendingMailPieces = mailPiecesData.Count(data => data.ShippingStatus == ShippingStatus.InProgress.ToString());

                            if (pendingMailPieces == 0)
                            {
                                if (mailPiecesData.All(data => data.ShippingStatus == ShippingStatus.Shipped.ToString()))
                                {
                                    commonSvc.UpdateBatchStatus(printBatch.MailBatchId, AM.Entities.BatchStatus.ShippedAll.ToString()).Wait();
                                }
                                else if (mailPiecesData.All(data => data.ShippingStatus == ShippingStatus.PulledBack.ToString()))
                                {
                                    commonSvc.UpdateBatchStatus(printBatch.MailBatchId, AM.Entities.BatchStatus.PulledBack.ToString()).Wait();
                                }
                                else if (mailPiecesData.All(data => data.ShippingStatus == ShippingStatus.Error.ToString()))
                                {
                                    commonSvc.UpdateBatchStatus(printBatch.MailBatchId, AM.Entities.BatchStatus.Failed.ToString()).Wait();
                                }
                                else
                                {
                                    commonSvc.UpdateBatchStatus(printBatch.MailBatchId, AM.Entities.BatchStatus.ShippedPartial.ToString()).Wait();
                                }

                                commonSvc.UpdateBatchPipeLineStatus(printBatch.MailBatchId, BatchPipelineStatus.ShippingResponseReceived, Common.Now).Wait();
                            }
                        }
                        catch (Exception ex)
                        {
                            var errorMsg = "Error occured while processing PnS response for PrintBatchId : {0} And Error : {1} ".Fill(printBatch.PrintBatchId, ex);
                            log.Error(errorMsg, ex);
                            MailUtility.SendUnexpectedExceptionEmail(Config.Exception_EmailTo, Config.Exception_EmailCc, $"{Config.Common_Environment} : {Config.Exception_EmailSubject}", errorMsg);
                        }
                    }
                }
                //});
            }
            log.Debug("Process PnS response job is completed.");
            return true;
        }

        private static string GetMissedSLAReason(IMailPieceService mailPieceSvc, ICommonService commonSvc, MailPieces mailPiece)
        {
            if (mailPiece.ShippedOn <= mailPiece.DueDate)
                return MissedSLAReason.NA;

            BatchSummary pnsBatchSummary = mailPieceSvc.GetBatchSummaryDetailByUniqueId(mailPiece.UniqueId);

            string vendorCode = commonSvc.GetPrintVendorDetailsByPrintTrailId(mailPiece.PrintTrailId.Value).VendorCode;

            if ((pnsBatchSummary.SubmittedOn - mailPiece.MaxSubmissionTime.Value).TotalMinutes > Config.Common_ProcessingBufferTime)
                return MissedSLAReason.AM;

            if (vendorCode == "CL_DALLAS")
                return MissedSLAReason.DALLAS_CL;

            if (vendorCode == "PCI")
                return MissedSLAReason.PCI;

            if (vendorCode == "NORDIS")
                return MissedSLAReason.NORDIS;

            return MissedSLAReason.AM;
        }

        #region ReportPreppedProcess
        internal static bool ReportPreppedProcess()
        {
            log.Debug("Report prepped job is started.");

            using (IMailBatchService mailBatchService = new MailBatchService())
            {
                List<MailBatchDTO> resReceivedBatches = mailBatchService.GetBatchesByPipelineStatusAndClientId(BatchPipelineStatus.ShippingResponseReceived);
                if (resReceivedBatches.Count == 0)
                {
                    log.Debug("Report prepped job queue is empty.");
                    return false;
                }

                //Parallel.ForEach(resReceivedBatches, (mailBatch) =>
                //{
                foreach (var mailBatch in resReceivedBatches)
                {
                    using (IMailBatchService mailBatchSvc = new MailBatchService())
                    using (IClientService clientSvc = new ClientService())
                    using (ICommonService commonSvc = new CommonService())
                    using (IAMCService amcSvc = new AMCService())
                    using (IReportService reportSvc = new ReportService())
                    {
                        try
                        {
                            Client client = clientSvc.GetClientById(mailBatch.ClientId);

                            List<Deliverable> deliverables = commonSvc.GetDeliverablesByClientId(client.Id);

                            MailBatchInfo mbi = new MailBatchInfo(mailBatch, client, Config.Common_AuthoMailRootFolder);
                            SFTChannel sftChannel = clientSvc.GetSFTChannelDetailsBySFTChannelId(mbi.MailBatch.SFTChannelId).Result;

                            List<MailPieces> mailPieces = reportSvc.GetMailPiecesDataFromMailBatchId(mbi.MailBatch.Id);

                            if (mailPieces != null)
                            {
                                try
                                {
                                    bool isReportGenerated = false;

                                    isReportGenerated = GenerateFinalReports(commonSvc, mbi, mailPieces, deliverables, sftChannel);

                                    if (isReportGenerated)
                                        commonSvc.UpdateBatchPipeLineStatus(mbi.MailBatch.Id, BatchPipelineStatus.ReportPrepped, Common.Now).Wait();
                                }
                                catch (Exception ex)
                                {
                                    var errorMsg = "Error occured while generating reports : {0}".Fill(ex);
                                    log.Error(errorMsg, ex);
                                    MailUtility.SendUnexpectedExceptionEmail(Config.Exception_EmailTo, Config.Exception_EmailCc, $"{Config.Common_Environment} : {Config.Exception_EmailSubject}", errorMsg);
                                }
                            }
                        }
                        catch (Exception ex)
                        {
                            var msg = "Error occured in ReportPreppedProcess Method For Mail Batch Id: {0} with Error : {1}".Fill(mailBatch.Id, ex.Message);
                            log.Error(msg, ex);
                            MailUtility.SendUnexpectedExceptionEmail(Config.Exception_EmailTo, Config.Exception_EmailCc, $"{Config.Common_Environment} : {Config.Exception_EmailSubject}", msg);
                        }
                    }
                }
                //});
            }

            log.Debug("Report prepped job is completed.");
            return true;
        }

        private static bool GenerateFinalReports(ICommonService commonSvc, MailBatchInfo mbi, List<MailPieces> mailPieces, List<Deliverable> deliverables, SFTChannel sftChannel)
        {
            // #ChannelCode
            string sftChannelCode = sftChannel.GetChannelCode().ToUpper();
            var increamentalReportingChannels = Config.Core_IncrementalReportingChannelCodes.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries).ToList();

            increamentalReportingChannels = increamentalReportingChannels.Select(c => c + "_" + Config.Common_Environment).ToList();
            var inProgressMailPiece = mailPieces.Where(m => m.ShippingStatus == ShippingStatus.InProgress.ToString()).Count();

            if (inProgressMailPiece == 0)
            {
                if (increamentalReportingChannels.Contains(sftChannel.Code))
                {
                    switch (sftChannelCode)
                    {
                        case "AMC":
                            using (IAMCService amcSvc = new AMCService())
                            {
                                var pulledBackMailPieces = mailPieces.Where(m => (m.ShippingStatus == ShippingStatus.PulledBack.ToString() && m.PrintBatchId == null)).ToList();
                                if (pulledBackMailPieces.Count > 0)
                                {
                                    StringBuilder deliveryReport = amcSvc.AMCDeliveryReport(pulledBackMailPieces);

                                    string deliveryReportFileName = $"Delivery-{mbi.BatchName}-{mbi.Client.AppCode}-{commonSvc.GetReportingSequence()}-{Common.Now.ToString("yyyyMMdd-HHmmss")}.txt";

                                    string deliveryReportPath = Path.Combine(mbi.AMResponsePath, deliveryReportFileName);

                                    File.WriteAllText(deliveryReportPath, deliveryReport.ToString());
                                }

                                StringBuilder errorReport = amcSvc.AMCErrorReport(mailPieces);
                                if (errorReport != null)
                                {
                                    string errorReportFileName = $"Error-{mbi.BatchName}-{mbi.Client.AppCode}-{commonSvc.GetReportingSequence()}-{Common.Now.ToString("yyyyMMdd-HHmmss")}.txt";

                                    string errorReportPath = Path.Combine(mbi.AMResponsePath, errorReportFileName);

                                    File.WriteAllText(errorReportPath, errorReport.ToString());
                                }
                            }
                            break;
                        default:
                            using (IGeneralService generalSvc = new GeneralService())
                            {
                                var filteredMPs = mailPieces.Where(m => (m.ShippingStatus == ShippingStatus.PulledBack.ToString() && m.PrintBatchId == null) || (m.ShippingStatus == ShippingStatus.Error.ToString())).ToList();

                                if (filteredMPs.Count == 0)
                                    return true;

                                string responseReport = generalSvc.GeneralXMLReport(filteredMPs, mbi.MailBatch, mbi.Client.AppCode);

                                if (!string.IsNullOrWhiteSpace(responseReport))
                                {
                                    string deliveryReportFileName = "{0}-{1}-{2}.xml".Fill(mbi.Client.AppCode, mbi.MailBatch.Id, commonSvc.GetReportingSequence());
                                    string deliveryReportPath = Path.Combine(mbi.AMResponsePath, deliveryReportFileName);

                                    File.WriteAllText(deliveryReportPath, responseReport);
                                }
                            }
                            break;
                    }
                }
                else
                {
                    switch (sftChannelCode)
                    {
                        case "ALASKA":
                            using (IAlaskaService alaskaSvc = new AlaskaService())
                            {
                                var deliverayReportDeliverable = deliverables.Single(r => r.ReportType == ReportTypes.Delivery);
                                StringBuilder deliveryReport = alaskaSvc.AlaskaDeliveryReport(mailPieces, mbi.Client.TimeZone, deliverayReportDeliverable.Delimeter);

                                if (deliveryReport != null)
                                {
                                    string deliveryReportFileName = "DR_{0}.csv".Fill(mbi.BatchName);
                                    string deliveryReportPath = Path.Combine(mbi.AMResponsePath, deliveryReportFileName);

                                    File.WriteAllText(deliveryReportPath, deliveryReport.ToString());
                                }

                                var errorReportDeliverable = deliverables.Single(r => r.ReportType == ReportTypes.Error);
                                StringBuilder errorReport = alaskaSvc.AlaskaErrorReport(mailPieces, mbi.Client.TimeZone, errorReportDeliverable.Delimeter);

                                if (errorReport != null)
                                {
                                    string errorReportFileName = "ER_{0}.csv".Fill(mbi.BatchName);
                                    string errorReportPath = Path.Combine(mbi.AMResponsePath, errorReportFileName);

                                    File.WriteAllText(errorReportPath, errorReport.ToString());
                                }
                            }
                            break;
                        case "API_ELLIEMAE":
                            using (IGeneralService generalSvc = new GeneralService())
                            {
                                //NOTE : Reason to use FirstOrDefault : AM will get only single request using API
                                string responseReport = generalSvc.GeneralJsonReport(mailPieces.FirstOrDefault().UniqueId.ToString());

                                if (!string.IsNullOrWhiteSpace(responseReport))
                                {
                                    string deliveryReportFileName = "{0}-{1}-{2}.json".Fill(mbi.Client.AppCode, mbi.MailBatch.Id, commonSvc.GetReportingSequence());
                                    string deliveryReportPath = Path.Combine(mbi.AMResponsePath, deliveryReportFileName);

                                    File.WriteAllText(deliveryReportPath, responseReport);
                                }
                            }
                            break;
                        default:
                            using (IGeneralService generalSvc = new GeneralService())
                            {
                                string responseReport = generalSvc.GeneralXMLReport(mailPieces, mbi.MailBatch, mbi.Client.AppCode);

                                if (!string.IsNullOrWhiteSpace(responseReport))
                                {
                                    string deliveryReportFileName = "{0}-{1}-{2}.xml".Fill(mbi.Client.AppCode, mbi.MailBatch.Id, commonSvc.GetReportingSequence());
                                    string deliveryReportPath = Path.Combine(mbi.AMResponsePath, deliveryReportFileName);

                                    File.WriteAllText(deliveryReportPath, responseReport);
                                }
                            }
                            break;
                    }
                }
                return true;
            }

            return false;
        }
        #endregion
    }
}
