using AM.Entities;
using AM.Lib;
using AM.Services;
using Nordis.Lib;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Transactions;
using System.Xml;
using System.Xml.Schema;

namespace AM.Core
{
    static class PnSProcess
    {
        private static readonly log4net.ILog log = log4net.LogManager.GetLogger(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);
        private static List<EmailChannel> emailChannels = new List<EmailChannel>();

        #region SubmitBatchesDocTypeWise
        public static void SubmitBatchToPrintVendor(string pvCode, bool isBundle, List<string> ptNames)
        {
            using (ICommonService commonSvc = new CommonService())
            {
                emailChannels = commonSvc.GetEmailChannels(null);
            }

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

                    var emailChannel = pvCode.Contains("NORDIS") ? emailChannels.SingleOrDefault(x => x.Title == "PnS_NORDISIssueEmail") : emailChannels.SingleOrDefault(x => x.Title == "PnS_DallasIssueEmail");

                    MailUtility.SendUnexpectedExceptionEmail(emailChannel.To, emailChannel.Cc, subject, connectionMsg);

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

                    var emailChannel = pvCode.Contains("NORDIS") ? emailChannels.SingleOrDefault(x => x.Title == "PnS_NORDISIssueEmail") : emailChannels.SingleOrDefault(x => x.Title == "PnS_DallasIssueEmail");

                    MailUtility.SendUnexpectedExceptionEmail(emailChannel.To, emailChannel.Cc, subject, connectionMsg);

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

                        var emailChannel = ptDetails.PrintVendorCode.Contains("DEL_NORDIS") ? emailChannels.SingleOrDefault(x => x.Title == "PnS_DELSubmitNordisBatchEmail") : ptDetails.VendorCode.Contains("CSS_NORDIS") ? emailChannels.SingleOrDefault(x => x.Title == "PnS_CSSSubmitNordisBatchEmail") : emailChannels.SingleOrDefault(x => x.Title == "PnS_SubmitNordisBatchEmail");

                        var totalMp = mpList.Count;

                        var totalPages = mpList.Sum(c => c.TotalPages);

                        MailUtility.SendBatchSubmittedNotificationEmail(ptDetails.PrintVendorCode, Config.Common_Environment, emailChannel.To, emailChannel.Cc, emailChannel.Subject, emailChannel.BodyTemplate, $"{ptBatchDetails.PrintBatchName}.zip", Common.Now.UtcToEst(), totalMp, totalPages);
                    }

                    scope.Complete();
                }

                log.DebugFormat("Updating status completed For PrintTrailBatchId : {0}", ptBatchDetails.Id);

                sftSite.Disconnect();
            }
        }
        #endregion

        public static void GetSubmittedBatchesPrintVendorResponse(string printVendorCodes)
        {
            log.Debug("Print vendor response download job started.");

            string[] vendorCodes = printVendorCodes.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);

            using (IPnSService pnsSvc = new PnSService())
            {
                foreach (string printVendorCode in vendorCodes)
                {
                    try
                    {
                        var printVendorDetail = pnsSvc.GetPrintVendorDetailByVendorCode(printVendorCode);

                        List<SubmittedBatches> submittedPrintBatches = pnsSvc.GetSubmittedBatches(printVendorCode);

                        if (submittedPrintBatches.Count == 0)
                        {
                            log.Debug("Print vendor - {0}'s job queue is empty.".Fill(printVendorCode));
                            continue;
                        }

                        SFTUtil sftSite = new SFTUtil(printVendorDetail.Protocol.ParseEnum<SFT_ProtocolType>(), printVendorDetail.Host, printVendorDetail.UserName, printVendorDetail.Password, 60000);

                        sftSite.Connect();

                        CheckAndDownloadResponseFile(sftSite, submittedPrintBatches, printVendorDetail);

                        sftSite.Disconnect();
                    }
                    catch (Exception ex)
                    {
                        var msg = "Error occured while downloading report from Print Vendor {0}'s site".Fill(printVendorCode);
                        log.Error(msg, ex);
                        MailUtility.SendUnexpectedExceptionEmail(Config.Exception_EmailTo, Config.Exception_EmailCc, $"{Config.Common_Environment} : {Config.Exception_EmailSubject}", msg + $"<br/> <b>Error Message</b> <br/> {ex}");
                        continue;
                    }
                }
            }
            log.Debug("Print vendor response download job completed.");
        }

        private static void CheckAndDownloadResponseFile(SFTUtil sftSite, List<SubmittedBatches> submittedPrintBatches, PrintVendor printVendorDetail)
        {
            List<string> responseFiles;
            responseFiles = sftSite.ListDirectory(printVendorDetail.ToADEDir);

            switch (printVendorDetail.VendorCode)
            {
                case "NORDIS":
                    var nordisResponseExtention = ".xml";

                    if (string.IsNullOrEmpty(nordisResponseExtention))
                        return;

                    var printVendorResponseFiles = responseFiles
                          .Where(file => Path.GetExtension(file).ToLower() == nordisResponseExtention)
                          .Select(file => new KeyValuePair<string, string>(Path.GetFileNameWithoutExtension(file), file))
                          .ToList();

                    foreach (var batch in submittedPrintBatches)
                    {
                        batch.ReceivedFileList.AddRange(printVendorResponseFiles.Where(resfile => resfile.Key.StartsWith(batch.PrintBatchName, StringComparison.CurrentCultureIgnoreCase)).Select(resfile => resfile.Value));
                    }

                    var downloadableFiles = submittedPrintBatches.Where(c => c.ReceivedFileList != null && c.ReceivedFileList.Count > 0).ToList();

                    if (downloadableFiles.Count == 0)
                    {
                        log.Debug("Print vendor {0}'s responses are not available for download.".Fill(printVendorDetail.VendorCode));
                        return;
                    }

                    #region Download MRDF

                    foreach (var downloadableBatch in downloadableFiles)
                    {
                        log.Debug("Downloading print response For Print Trail Batch-ID : " + downloadableBatch.PrintTrailBatchId.ToString());
                        foreach (string filePath in downloadableBatch.ReceivedFileList)
                        {
                            log.Debug("Downloading Print Vendor Response Job Started For Batch {0}".Fill(Path.GetFileNameWithoutExtension(filePath)));

                            var fileName = Path.GetFileName(filePath);

                            string localPrintVendorResponseFilePath = Path.Combine(Config.PnS_BundlingRootFolder, downloadableBatch.PrintTrailBatchId.ToString(), "Response", fileName);

                            string remoteVendorResponsePath = Path.Combine(printVendorDetail.ToADEDir, filePath);

                            DateTime responseReceivedOn = sftSite.LastModifiedTimeOfFile(remoteVendorResponsePath);

                            DateTime responseDownloadStartTime = Common.Now;

                            bool responseDelete = printVendorDetail.PostDownloadAction == "Archive" ? false : true;

                            sftSite.DownloadFile(remoteVendorResponsePath, localPrintVendorResponseFilePath, responseDelete, false);

                            if (!responseDelete)
                            {
                                sftSite.MoveFile(remoteVendorResponsePath, Path.Combine(printVendorDetail.ToADEDir, "Archive", filePath));
                            }

                            log.Debug($"Response File {fileName} Received On {responseReceivedOn} For PrintTrailBatchId : {downloadableBatch.PrintTrailBatchId}");
                        }
                    }
                    #endregion
                    break;
                default:
                    break;
            }
        }

        internal static void ProcessPnSResponses(string printVendorCodes)
        {
            log.Debug("Print vendor response processing job started.");

            string[] vendorCodes = printVendorCodes.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);

            using (IPnSService pnsSvc = new PnSService())
            {
                foreach (string printVendorCode in vendorCodes)
                {
                    try
                    {
                        var printVendorDetail = pnsSvc.GetPrintVendorDetailByVendorCode(printVendorCode);

                        List<SubmittedBatches> submittedPrintBatches = pnsSvc.GetSubmittedBatches(printVendorCode);

                        if (submittedPrintBatches.Count == 0)
                        {
                            log.Debug("Print vendor - {0}'s job queue is empty.".Fill(printVendorCode));
                            continue;
                        }
                        switch (printVendorCode)
                        {
                            case "NORDIS":
                                ProcessNordisResponses(submittedPrintBatches);
                                break;
                            case "CL_DALLAS":
                            default:
                                break;
                        }
                    }
                    catch (Exception ex)
                    {
                        var msg = "Error occured while downloading report from Print Vendor {0}'s site".Fill(printVendorCode);
                        log.Error(msg, ex);
                        MailUtility.SendUnexpectedExceptionEmail(Config.Exception_EmailTo, Config.Exception_EmailCc, $"{Config.Common_Environment} : {Config.Exception_EmailSubject}", msg + $"<br/> <b>Error Message</b> <br/> {ex}");
                        continue;
                    }
                }
            }
            log.Debug("Process PnS response job is completed.");
        }

        private static void ProcessNordisResponses(List<SubmittedBatches> submittedPrintBatches)
        {
            using (IPnSService pnsSvc = new PnSService())
            {
                foreach (var submittedBatch in submittedPrintBatches)
                {
                    var bundledBatchFolderPath = Path.Combine(Config.PnS_BundlingRootFolder, submittedBatch.PrintTrailBatchId.ToString(), "Response");

                    var newResponseFiles = Directory.EnumerateFiles(bundledBatchFolderPath, "*.xml");

                    if (!newResponseFiles.Any())
                    {
                        log.Debug($"No new batch found for Print Batch Id {submittedBatch.PrintTrailBatchId}");
                        continue;
                    }

                    var ptBatchDetail = pnsSvc.GetPrintBatchDetailByPrintBatchTrailId(submittedBatch.PrintTrailBatchId);

                    var ptDetail = pnsSvc.GetPrintTrailDetailByPrintTrailId(ptBatchDetail.PrintTrailId);

                    var mailPieceData = pnsSvc.GetMailPieceDataByPrintTrailBatchId(submittedBatch.PrintTrailBatchId);

                    foreach (var responseFile in newResponseFiles)
                    {
                        bool isSuspend = false;
                        var suspensionReason = "";
                        PrintResponse printResponse = null;
                        try
                        {
                            printResponse = PrintResponse.LoadXml(File.ReadAllText(responseFile));
                        }
                        catch (XmlException ex)
                        {
                            suspensionReason = $"Print trail batch {submittedBatch.PrintTrailBatchId} is suspended due to xml file is invalid.";

                            log.Error(suspensionReason, ex);

                            var emailChannel = ptDetail.PrintVendorCode.Contains("NORDIS") ? emailChannels.SingleOrDefault(x => x.Title == "PnS_NORDISIssueEmail") : emailChannels.SingleOrDefault(x => x.Title == "PnS_DallasIssueEmail");

                            MailUtility.SendInvalidResponseFoundNotification(Config.Common_Environment, emailChannel.To, emailChannel.Cc, emailChannel.Subject, emailChannel.BodyTemplate, submittedBatch.PrintBatchName, Path.GetFileName(responseFile), suspensionReason, ptDetail.PrintVendorCode);

                            //Renaming file so that if we want to continue by reverting status and want to process new file then system will not pick up that file again and again
                            Path.ChangeExtension(responseFile, ".Suspended");

                            break;
                        }
                        catch (XmlSchemaValidationException ex)
                        {
                            suspensionReason = $"Print trail batch {submittedBatch.PrintTrailBatchId} is suspended due to response XML has some invalid data.";

                            log.Error(suspensionReason, ex);

                            var emailChannel = ptDetail.PrintVendorCode.Contains("NORDIS") ? emailChannels.SingleOrDefault(x => x.Title == "PnS_NORDISIssueEmail") : emailChannels.SingleOrDefault(x => x.Title == "PnS_DallasIssueEmail");

                            MailUtility.SendInvalidResponseFoundNotification(Config.Common_Environment, emailChannel.To, emailChannel.Cc, emailChannel.Subject, emailChannel.BodyTemplate, submittedBatch.PrintBatchName, Path.GetFileName(responseFile), suspensionReason, ptDetail.PrintVendorCode);

                            //Renaming file so that if we want to continue by reverting status and want to process new file then system will not pick up that file again and again
                            Path.ChangeExtension(responseFile, ".Suspended");
                            break;
                        }
                        catch (Exception ex)
                        {
                            suspensionReason = $"Print trail batch {submittedBatch.PrintTrailBatchId} is suspended due to response XML is invalid.";
                            log.Error(suspensionReason, ex);

                            var emailChannel = ptDetail.PrintVendorCode.Contains("NORDIS") ? emailChannels.SingleOrDefault(x => x.Title == "PnS_NORDISIssueEmail") : emailChannels.SingleOrDefault(x => x.Title == "PnS_DallasIssueEmail");

                            MailUtility.SendInvalidResponseFoundNotification(Config.Common_Environment, emailChannel.To, emailChannel.Cc, emailChannel.Subject, emailChannel.BodyTemplate, submittedBatch.PrintBatchName, Path.GetFileName(responseFile), suspensionReason, ptDetail.PrintVendorCode);

                            //Renaming file so that if we want to continue by reverting status and want to process new file then system will not pick up that file again and again
                            Path.ChangeExtension(responseFile, ".Suspended");
                            break;
                        }

                        if (printResponse.PackageReports.Count == 0)
                        {
                            suspensionReason = $"Print trail batch {submittedBatch.PrintTrailBatchId} is suspended because response XML does not contain any valid package count.";
                            log.Error(suspensionReason);
                            var emailChannel = ptDetail.PrintVendorCode.Contains("NORDIS") ? emailChannels.SingleOrDefault(x => x.Title == "PnS_NORDISIssueEmail") : emailChannels.SingleOrDefault(x => x.Title == "PnS_DallasIssueEmail");

                            MailUtility.SendInvalidResponseFoundNotification(Config.Common_Environment, emailChannel.To, emailChannel.Cc, emailChannel.Subject, emailChannel.BodyTemplate, submittedBatch.PrintBatchName, Path.GetFileName(responseFile), suspensionReason, ptDetail.PrintVendorCode);

                            //Renaming file so that if we want to continue by reverting status and want to process new file then system will not pick up that file again and again
                            Path.ChangeExtension(responseFile, ".Suspended");
                            break;
                        }

                        if (printResponse.JobId != submittedBatch.PrintTrailBatchId)
                        {
                            isSuspend = true;
                            suspensionReason = $"PrintTrailBatch {submittedBatch.PrintTrailBatchId} is suspended due to invalid JobId : {printResponse.JobId}";
                            break;
                        }

                        var mismatchedMailPieceId = printResponse.PackageReports.Select(c => c.PieceId).Except(mailPieceData.Select(c => c.MailPieceId.Value)).ToList();

                        if (mismatchedMailPieceId.Count > 0)
                        {
                            isSuspend = true;
                            suspensionReason = $"PrintTrailBatch {submittedBatch.PrintTrailBatchId} is suspended due to invalid PieceId : {string.Join(",", mismatchedMailPieceId)}";
                            break;
                        }

                        if (isSuspend)
                        {
                            var emailChannel = ptDetail.PrintVendorCode.Contains("NORDIS") ? emailChannels.SingleOrDefault(x => x.Title == "PnS_NORDISIssueEmail") : emailChannels.SingleOrDefault(x => x.Title == "PnS_DallasIssueEmail");

                            MailUtility.SendBatchSuspendedNotificationInternalEmail(Config.Common_Environment, emailChannel.To, emailChannel.Cc, emailChannel.Subject, emailChannel.BodyTemplate, submittedBatch.PrintTrailBatchId, suspensionReason);

                            //Renaming files so that if we want to continue by reverting status then system will not pick up that file again and again
                            Path.ChangeExtension(responseFile, ".Suspended");
                            break;
                        }

                        var validationErrorsList = new List<PnSErrorResponse>();

                        printResponse.PackageReports.ForEach(pck =>
                        {
                            var error = ValidatePrintVendorResponses(mailPieceData.SingleOrDefault(x => x.MailPieceId == pck.PieceId), pck, pck.PieceId, ptBatchDetail.SubmittedOn.Value, ptDetail.VendorCode, ptBatchDetail.Id);

                            if (error != null)
                            {
                                validationErrorsList.Add(error);
                            }
                        });

                        if (validationErrorsList.Count > 0)
                        {
                            var emailChannel = ptDetail.PrintVendorCode.Contains("NORDIS") ? emailChannels.SingleOrDefault(x => x.Title == "PnS_NORDISIssueEmail") : emailChannels.SingleOrDefault(x => x.Title == "PnS_DallasIssueEmail");

                            MailUtility.SendInvalidResponseFoundNotification(Config.Common_Environment, emailChannel.To, emailChannel.Cc, emailChannel.Subject, emailChannel.BodyTemplate, submittedBatch.PrintBatchName, Path.GetFileName(responseFile), string.Join(",", validationErrorsList.Select(x => x.ErrorDesc)), ptDetail.PrintVendorCode);
                        }
                        var invalidResponseIdLst = validationErrorsList.Select(x => x.MailPieceId);

                        var validPackageReport = printResponse.PackageReports.Where(x => !invalidResponseIdLst.Contains(x.PieceId)).ToList();

                        //Insert Reponse data here
                        pnsSvc.UpdateNordisResponseData(submittedBatch.PrintTrailBatchId, validPackageReport, ptDetail.PrintVendorCode);
                        //Insert Reponse data end

                        //NOTE : after updating Shipping status of each mail pieces, system will update ShippingResponseReceived status at individual batch level
                        pnsSvc.UpdateShippingResponseReceivedBatch();

                        //If out file is processed successfully than create .Complete File So that if any new file come in it than it will not process it again and again
                        string processedFilePath = Path.Combine(Config.PnS_BundlingRootFolder, submittedBatch.PrintTrailBatchId.ToString(), "Response", Path.GetFileName(responseFile) + ".complete");
                        if (File.Exists(processedFilePath))
                            File.Delete(processedFilePath);
                        File.Move(responseFile, processedFilePath);
                    }
                }
            }
        }

        private static PnSErrorResponse ValidatePrintVendorResponses(MailPieceDetail req, PackageReport res, int pieceId, DateTime submittedOn, string printVendorCode, int printTrailBatchId)
        {
            if (res == null)
            {
                return null;
            }

            var errors = ValidatePrintVendorResponse(req, res, submittedOn).ToList();

            if (errors.Count > 0)
            {
                var errDesc = $"Errors in PieceId : {res.PieceId}";

                errors.ForEach(e =>
                {
                    errDesc = errDesc + Environment.NewLine + e;
                });

                errDesc = errDesc + Environment.NewLine;

                return new PnSErrorResponse { MailPieceId = pieceId, ErrorDesc = errDesc };
            }

            return null;
        }

        private static IEnumerable<string> ValidatePrintVendorResponse(MailPieceDetail req, PackageReport res, DateTime submittedOn)
        {
            if (!req.PDFFileName.Trim().Equals(res.FileName.Trim(), StringComparison.CurrentCultureIgnoreCase))
                yield return $"PDFFileName : Request({req.PDFFileName.Trim()}), Response({res.FileName.Trim()})<br/>";

            if (req.ShippingStatus == PrintStatus.Shipped.ToString() && req.TotalSheets != res.TotalSheets)
                yield return $"TotalSheets : Request({req.TotalSheets}), Response({res.TotalSheets})<br/>";

            if (res.PrintStatus == PrintStatus.PulledBack && !req.IsPullBackRequested)
                yield return $"MailPieceId : {res.PieceId} package was not requested for pull back but received as a pulled back.<br/>";

            if ((req.ShippingStatus == PrintStatus.Shipped.ToString() && res.ShippedOn < submittedOn) || (req.ShippingStatus == PrintStatus.PulledBack.ToString() && res.PulledBackOn < submittedOn))
            {
                var processingTimeStamp = res.PrintStatus == PrintStatus.Shipped ? res.ShippedOn : res.PulledBackOn;
                yield return $"ProcessingTimeStamp Invalid : Submitted({submittedOn.UtcToEst()} EST), ProcessingTimeStamp({processingTimeStamp} EST)";
            }

            yield break;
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
    }
}
