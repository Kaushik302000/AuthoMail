using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Dapper;
using System.Data;
using AM.Lib;
using AM.Entities;
using System.IO;
using AM.Services.Models;
using System.IO.Compression;
using System.Data.Common;
using NPOI.SS.Formula.Functions;
using System.Net.Mail;
using System.Runtime.InteropServices;

namespace AM.Services
{
    public interface IDelfusCommonService : IDisposable
    {
        Task SubmitToStellentWithPrintShipData(int batchId, List<DelfusPrintDetails> delfusPrintDetails);
    }
    public class DelfusCommonService : DelfusServiceBase, IDelfusCommonService //It implements Interfaces 
    {
        private static readonly log4net.ILog log = log4net.LogManager.GetLogger(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);
        public static class BatchFileType
        {
            public const string Regular = "Regular";
            public const string Pdf_A = "Pdf_A";
        }
        public static class BatchPipelineStatus
        {
            public const string Acknowledged = "Acknowledged";
            public const string SubmittedToStellent = "SubmittedToStellent";
        }
        public static class RecordStatus
        {
            public const string LetterGenerated = "LetterGenerated";
            public const string SubmittedToStellent = "SubmittedToStellent";
        }
        public async Task SubmitToStellentWithPrintShipData(int batchId, List<DelfusPrintDetails> delfusPrintDetails)
        {

            var batches = await GetBatchesByPipelineStatus(batchId);
            foreach (var batch in batches)
            {
                try
                {
                    log.Error("AM - Print details from Batch -> " + batchId);
                    var lienData = await GetLienDataByBatchId(batch.Id);

                    var letterGeneratedRecords = lienData.Where(rd => rd.RecordStatus == RecordStatus.LetterGenerated);

                    var batchGenerated = GenerateStellentPackageWithPrintShipData(letterGeneratedRecords, batch, delfusPrintDetails);

                    if (batchGenerated)
                        await UpdateBatchPipelineStatus(batch.Id, BatchPipelineStatus.SubmittedToStellent);
                }
                catch (Exception ex)
                {
                    LogAndSendUnexpectedEmailNotification(ex, $"AM - Error occured while submitting delfus batch to stellent {batch.Id}");
                }
            }
        }
        private bool GenerateStellentPackageWithPrintShipData(IEnumerable<LienData> letterGeneratedRecords, DelfusBatch batch
            , List<DelfusPrintDetails> delfusPrintDetails)
        {
            try
            {
                string returnZipFileName = string.Empty;
                string returnFolderName = string.Empty;
                if (batch.FileType == BatchFileType.Regular)
                {
                    returnFolderName = $"LEAPVEN1.{batch.Id.ToString().PadLeft(6, '0')}";
                    returnZipFileName = $"{Config.Delfus_AppEnvironment}ASFA.ZYINT.CL.{returnFolderName}.zip";
                }
                else
                {
                    returnFolderName = $"LEAPVEN2.{batch.Id.ToString().PadLeft(6, '0')}";
                    returnZipFileName = $"{Config.Delfus_AppEnvironment}ASFA.ZYINT.CL.{returnFolderName}.zip";
                }

                var returnTextFileName = $"{returnFolderName}.txt";

                DelfusBatchInfo batchInfo = new DelfusBatchInfo(batch.Id, Config.Delfus_RootPath, batch.BatchName);

                Directory.CreateDirectory(batchInfo.StellentPath);

                var returnTextFilePath = Path.Combine(batchInfo.StellentPath, returnTextFileName);

                var destFilePath = Path.Combine(batchInfo.StellentPath, returnFolderName);
                Directory.CreateDirectory(Path.Combine(batchInfo.StellentPath, returnFolderName));
                var returnZipFilePath = Path.Combine(batchInfo.LettersPath, returnZipFileName);

                StringBuilder returnFileData = new StringBuilder();

                foreach (var lien in letterGeneratedRecords)
                {
                    var shippingInfo = delfusPrintDetails?.Where(x => x.pdfFileName == lien.PdfFileName)?.Count() > 0
                            ? delfusPrintDetails?.Where(x => x.pdfFileName == lien.PdfFileName).First()
                        : delfusPrintDetails?.Where(x => x.pdfFileName.Contains(lien.RD_LOAN_ID))?.Count() > 0
                            ? delfusPrintDetails?.Where(x => x.pdfFileName.Contains(lien.RD_LOAN_ID)).First()
                        : delfusPrintDetails?.First();
                    DateTime? printedOn = shippingInfo?.PrintedOn;
                    DateTime? shippedOn = shippingInfo.ShippedOn;
                    DateTime? letterGeneratedOn = shippingInfo.LetterGeneratedOn;
                    var record = String.Join("|", $@"C:\IMAGE\{returnFolderName}\{lien.PdfFileName}", lien.RD_LTR_PDF_DOC_ID, lien.RD_SUBAPPL_CD_OL,
                        lien.RD_TMPLT_CD, lien.RD_CNTRCT_ID_OL, lien.RD_TINET_SEQ_NBR_OL, lien.RD_CUST_ID, lien.RD_LOAN_ID, lien.RD_TAX_ID,
                        lien.RD_AGENCY_ID, letterGeneratedOn?.ToString("MM'/'dd'/'yyyy"), lien.RD_PRFL_ID_OL,
                        printedOn?.UtcToEst().ToString("MM'/'dd'/'yyyy HH:mm:ss"), shippedOn?.UtcToEst().ToString("MM'/'dd'/'yyyy HH:mm:ss"),
                        lien.RD_SUBAPPL_CD_OL == "GNR" ? "96 - Generic Letter Mailed" : "97 - Delfus Letter Mailed");

                    var AttorneyLettersOnlyClientsWithSpecifiedTemplates = Config.AttorneyLettersOnlyClientsWithSpecifiedTemplates.ContainsKey(lien.RD_CUST_ID);
                    #region Logic For Attorney Letters
                    if (lien.IsAttorneyRecord && !AttorneyLettersOnlyClientsWithSpecifiedTemplates)
                    {
                        var attorneyPdfFilePath = Path.Combine(batchInfo.LettersPath, $"Attorney_{lien.PdfFileName}");
                        var coverletterFilePath = Path.Combine(batchInfo.LettersPath, lien.PdfFileName);
                        var finalPdfFilePath = Path.Combine(batchInfo.LettersPath, $"Stellent_{lien.PdfFileName}");

                        PdfUtil.MergePDFs(attorneyPdfFilePath, coverletterFilePath, finalPdfFilePath);

                        if (File.Exists(coverletterFilePath))
                            File.Delete(coverletterFilePath);

                        File.Move(finalPdfFilePath, coverletterFilePath);
                    }
                    #endregion

                    var localFilePath = Path.Combine(batchInfo.LettersPath, lien.PdfFileName);
                    File.Copy(localFilePath, Path.Combine(destFilePath, lien.PdfFileName));

                    returnFileData.AppendLine($"{record}|");
                }
                File.WriteAllText(returnTextFilePath, returnFileData.ToString());

                ZipFile.CreateFromDirectory(batchInfo.StellentPath, returnZipFilePath);

                Directory.Delete(batchInfo.StellentPath, true);

                File.Copy(returnZipFilePath, Path.Combine(Config.Delfus_StellentPath, Path.GetFileName(returnZipFilePath)));

                return true;
            }
            catch (Exception ex)
            {
                LogAndSendUnexpectedEmailNotification(ex, $"AM - Error occured while generating delfus stellent batch {batch.Id}");
            }

            return false;
        }

        public async Task<IEnumerable<DelfusBatch>> GetBatchesByPipelineStatus(int batchId)
        {
            string query = "SELECT * FROM [dbo].[Batches] WHERE id = @BatchId AND PipelineStatus=@PipelineStatus";

            return await db.QueryAsync<DelfusBatch>(query, new { BatchId = batchId, PipelineStatus = BatchPipelineStatus.Acknowledged });
        }
        public async Task<IEnumerable<LienData>> GetLienDataByBatchId(int batchId)
        {
            string query = @"SELECT L.*, ISNULL(COUNT(*), 0) AS BillCount FROM [dbo].[vLienData] L
                            LEFT OUTER JOIN[dbo].[vBillData] B ON B.LienDataId = L.Id
                            WHERE L.BatchId = @batchId
                            GROUP  BY L.Id, L.BatchId, L.RecordStatus, L.DisqualifyReason, L.DocumentType, L.LogoFileName, L.PdfFileName, L.IsAttorneyRecord, L.RD_LIEN_OUT, L.RD_CNTRCT_ID_OL, L.RD_TINET_SEQ_NBR_OL, L.RD_TA_ORDR_ID, L.RD_TA_ORDR_MOD_ID, L.RD_TA_LNDR_BRNCH_ID, L.RD_TMPLT_CD, L.RD_BRRW_FRST_NM, L.RD_BRRW_LAST_NM, L.RD_BRRW_ADDR1_TXT, L.RD_BRRW_ADDR2_TXT, L.RD_BRRW_CITY_NM, L.RD_BRRW_FOREIGN_ADDR_TXT, L.RD_BRRW_STATE_ABBR, L.RD_BRRW_CNTRY_CD, L.RD_BRRW_ZIP_CD, L.RD_SITUS_STR_NBR, L.RD_SITUS_STR_NM, L.RD_SITUS_CITY_NM, L.RD_SITUS_CNTRY_CD, L.RD_SITUS_STATE_ABBR, L.RD_SITUS_ZIP_CD, L.RD_TAX_ID, L.RD_AGENCY_ID, L.RD_AGENCY_NM, L.RD_AGCY_ADDR1_TXT, L.RD_AGCY_CNTRY_CD, L.RD_AGCY_PAYEE_NM, L.RD_AGCY_PHONE_TXT, L.RD_AGCY_STATE_ABBR, L.RD_AGCY_ZIP_CD, L.RD_AGNCY_CITY_NM, L.RD_BATCH_NBR, L.RD_BEG_DELQ_YR, L.RD_CNTCT_NM, L.RD_CURR_YR_BASE_AMT, L.RD_CURR_YR_DELQ_AMT, L.RD_CURR_YR_SUPP_AMT, L.RD_CUST_ID, L.RD_CUST_NM, L.RD_CUST_ADDR1_TXT, L.RD_CUST_ADDR2_TXT, L.RD_CUST_CITY_NM, L.RD_CUST_CNTRY_CD, L.RD_CUST_FAX_TXT, L.RD_CUST_LTR_CD, L.RD_CUST_STATE_ABBR, L.RD_CUST_ZIP_CD, L.RD_DELQ_LTR_DOWNLOAD_DT, L.RD_DELQ_LTR_WIP_NBR, L.RD_DELQ_POST_DT, L.RD_DELQ_POST_DT_TXT, L.RD_DLVR_ADDR1_TXT, L.RD_DLVR_CITY_NM, L.RD_DLVR_EMAIL_ADDR_TXT, L.RD_DLVR_STATE_ABBR, L.RD_DLVR_TYP_CD, L.RD_DLVR_ZIP_CD, L.RD_FIRST_INSTL_FOR_YR, L.RD_INSRT_TYP_CD, L.RD_INVESTOR_ID, L.RD_LANG_CD, L.RD_DLVR_NM, L.RD_LIEN_SEARCH_DT, L.RD_LIEN_SEARCH_DT_TXT, L.RD_LOAN_ID, L.RD_LTR_PDF_DOC_ID, L.RD_NOTE_CD, L.RD_NOTE_CD_DESC, L.RD_PRFL_ID_OL, L.RD_PRIOR_YR_DELQ_AMT, L.RD_REDEM1_AMT, L.RD_REDEM1_DT, L.RD_REDEM2_DT, L.RD_REDEM2_AMT, L.RD_RT_TAXR_ID, L.RD_SIMPLEX_DUPLEX_FLG, L.RD_STATUS_MSG_DESC, L.RD_SUBAPPL_CD_OL, L.RD_SUBMIT_DT, L.RD_TOT_BASE_AMT, L.RD_OUT_ENVLP_TYP_ID, L.RD_IN_ENVLP_TYP_ID, L.RD_CARR_CD, L.RD_PAPER_TYP_ID, L.RD_ELD_DT, L.RD_ELD_DT_TXT, L.RD_PROCESS_CD, L.FILLER";

            return await db.QueryAsync<LienData>(query, new { batchId });
        }
        public async Task<int> UpdateBatchPipelineStatus(int batchId, string pipelineStatus, DbTransaction t = null)
        {
            var _db = t == null ? db : t.Connection;

            string query = $"UPDATE [dbo].[Batches] SET PipelineStatus = @PipelineStatus, {pipelineStatus}On = @TimeStamp WHERE Id = @BatchId";

            return await db.ExecuteAsync(query, new { PipelineStatus = pipelineStatus, TimeStamp = Common.Now, BatchId = batchId }, transaction: t);
        }
        public static void LogAndSendUnexpectedEmailNotification(Exception exception, string errorMsg)
        {
            var msg = $"{errorMsg} < br/> {exception}";

            log.Error(errorMsg, exception);
            SendUnexpectedExceptionEmail(msg);
        }
        private static void SendUnexpectedExceptionEmail(string exception)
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
                        msg.Body = "Unexpected exception occured during processing documents for print and ship." + Environment.NewLine + exception;
                        smtpClient.Send(msg);
                    }
                }
            }
            catch (Exception ex)
            {
                log.Error(ex);
            }
        }

    }
}