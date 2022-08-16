using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Dapper;
using System.Data;
using AM.Entities;
using AM.Lib;
using System.IO;
using AM.Services.Models;
using System.Data.SqlClient;
using CsvHelper;
using System.Globalization;
using CsvHelper.TypeConversion;

namespace AM.Services
{
    public interface IPnSService : IDisposable
    {
        bool CheckBatchesInQueue(DateTime startTime, DateTime endTime);
        PrintTrailDetail GetPrintTrailDetailByPrintTrailName(string printTrailName, string printVendorCode);
        List<MailPieceDetail> GetMailPieceDataByPrintTrailId(int printTrailId);
        int InsertPrintTrailBatchDetail(PrintTrailBatch printTrailBatchDetail);
        int UpdatePrintBatchId(int printBatchId, List<MailPieceDetail> mpDetails);
        int UpdatePrintTrailBatchDetail(PrintTrailBatch printTrailBatchDetail);
        List<PrintTrailBatch> GetNotSubmittedPrintBatchDetailByPrintVendorCode(string pvCode);
        PrintTrailDetail GetPrintTrailDetailByPrintTrailId(int printTrailId);
        List<MailPieceDetail> GetMailPieceDataByPrintTrailBatchId(int printTrailBatchId, string mailPieceStatus = "ALL");
        List<DallasBatchTiming> GetDallasBatchTimingsFromTable();
        int UpdateBulkFilePathForDallas(List<MailPieceDetail> mpDetails, string filePath);
        int UpdateBarcodeNumberForDallas(List<MailPieceDetail> mpDetails, string barcode);
        int UpdateSubmittedForAllResReceivedBatch(int ptBatchId, DateTime currentDateTime);
        int UpdatePrintTrailBatchStatus(int printTrailBatchId, string pipeLineStatus, DateTime timestamp);
        int UpdateEnvelopeInventory(PrintTrailBatch printTrailBatch, Dictionary<int?, int> envelopeInventory);
    }
    public class PnSService : ServiceBase, IPnSService
    {
        public bool CheckBatchesInQueue(DateTime startTime, DateTime endTime)
        {
            int receivedCount = db.ExecuteScalar<int>("SELECT COUNT(*) FROM [AM].[MailBatches] B WHERE B.ReceivedOn BETWEEN @startTime AND @endTime AND B.IsReceived=1", new { startTime, endTime });

            int amSubmittedOrReportedCount = db.ExecuteScalar<int>("SELECT COUNT(*) FROM [AM].[MailBatches] B WHERE B.ReceivedOn BETWEEN @startTime AND @endTime AND ( B.IsSubmittedToShipping=1 OR B.IsReportedBack=1 OR B.IsReportPrepped=1 OR B.PipelineStatus='SubmittedToEDelivery')", new { startTime, endTime });

            if (receivedCount != amSubmittedOrReportedCount)
                return false;

            return true;
        }

        public PrintTrailDetail GetPrintTrailDetailByPrintTrailName(string printTrailName, string printVendorCode)
        {
            return db.QueryFirstOrDefault<PrintTrailDetail>("usp_GetPrintTrailDetailByPrintTrailName", new { printTrailName, printVendorCode });
        }

        public List<MailPieceDetail> GetMailPieceDataByPrintTrailId(int printTrailId)
        {
            return db.Query<MailPieceDetail>("usp_GetMailPieceDataByPrintTrailId", new { printTrailId }).ToList();
        }

        public int InsertPrintTrailBatchDetail(PrintTrailBatch printTrailBatchDetail)
        {
            return db.ExecuteScalar<int>(@"INSERT INTO [PnS].[PrintTrailBatches]([PrintBatchName],[ShipperId],[PrintTrailId]) OUTPUT INSERTED.Id VALUES(@PrintBatchName,@ShipperId,@PrintTrailId)", new { printTrailBatchDetail.PrintBatchName, printTrailBatchDetail.ShipperId, printTrailBatchDetail.PrintTrailId });
        }

        public int UpdatePrintBatchId(int printBatchId, List<MailPieceDetail> mpDetails)
        {
            return db.ExecuteScalar<int>("UPDATE AM.MailPieces SET PrintBatchId = @printBatchId WHERE Id IN @MailPieceIds", new { printBatchId, MailPieceIds = mpDetails.Select(x => x.MailPieceId.Value).ToList() });
        }

        public int UpdatePrintTrailBatchDetail(PrintTrailBatch printTrailBatchDetail)
        {
            return db.Execute(@"UPDATE [PnS].[PrintTrailBatches] SET [PrintBatchName]= @PrintBatchName,[SubmittedOn] = @SubmittedOn,[MRDFReceivedOn] = @MRDFReceivedOn,[ValidationErrors]=@ValidationErrors,ZipFileSize=@ZipFileSize WHERE Id = @Id", new { printTrailBatchDetail.PrintBatchName, printTrailBatchDetail.SubmittedOn, printTrailBatchDetail.MRDFReceivedOn, printTrailBatchDetail.ValidationErrors, printTrailBatchDetail.ZipFileSize, printTrailBatchDetail.Id });
        }

        public List<PrintTrailBatch> GetNotSubmittedPrintBatchDetailByPrintVendorCode(string pvCode)
        {
            string sqlQuery = $"SELECT PTB.*,PT.IsSinglePdf,PT.[IsManifestRequired] FROM PnS.PrintTrailBatches PTB INNER JOIN Common.PrintTrails PT ON PTB.PrintTrailId = PT.Id INNER JOIN Common.PrintVendors PV ON PT.PrintVendorId = PV.Id WHERE PTB.IsSubmitted=0 AND PT.PrintVendorCode = '{pvCode}'";
            return db.Query<PrintTrailBatch>(sqlQuery).ToList();
        }

        public PrintTrailDetail GetPrintTrailDetailByPrintTrailId(int printTrailId)
        {
            return db.QuerySingleOrDefault<PrintTrailDetail>("usp_GetPrintTrailDetailByPrintTrailId", new { printTrailId });
        }

        public List<MailPieceDetail> GetMailPieceDataByPrintTrailBatchId(int printTrailBatchId, string mailPieceStatus = "ALL")//To Get All Values define "ALL", Records without pdf level errors use "INTERNAL"
        {
            return db.Query<MailPieceDetail>("usp_GetMailPieceDataByPrintTrailBatchId", new { PrintBatchId = printTrailBatchId, ShippingStatus = mailPieceStatus }).ToList();//Here we will create view instaed of SP
        }

        public List<DallasBatchTiming> GetDallasBatchTimingsFromTable()
        {
            return db.Query<DallasBatchTiming>("SELECT * FROM Common.DallasBatchTimings").ToList();
        }

        public int UpdateBulkFilePathForDallas(List<MailPieceDetail> mpDetails, string filePath)
        {
            var mpIds = mpDetails.Select(x => x.MailPieceId).ToList();

            return db.Execute($@"UPDATE [AM].[MailPieces] SET [DallasFileUploadPath]= @DallasFileUploadPath WHERE Id IN @MPIds", new { MPIds = mpIds, DallasFileUploadPath = filePath });
        }

        public int UpdateBarcodeNumberForDallas(List<MailPieceDetail> mpDetails, string barcode)
        {
            var mpIds = mpDetails.Select(x => x.MailPieceId).ToList();
            return db.Execute($@"UPDATE [AM].[MailPieces] SET BarcodeNumber=@BarcodeNumber WHERE Id IN @MPIds", new { BarcodeNumber = barcode, MPIds = mpIds });
        }

        public int UpdateSubmittedForAllResReceivedBatch(int ptBatchId, DateTime currentDateTime)
        {
            return db.Execute(@"UPDATE AM.MailBatches SET SubmittedToShipping = @SubmittedToShipping WHERE Id IN (SELECT DISTINCT MailBatchId FROM AM.MailPieces WHERE PrintBatchId = @PTBatchId))", new { SubmittedToShipping = currentDateTime, PTBatchId = ptBatchId });
        }

        public int UpdatePrintTrailBatchStatus(int printTrailBatchId, string pipeLineStatus, DateTime timestamp)
        {
            return db.Execute($"UPDATE [PnS].[PrintTrailBatches] SET {pipeLineStatus}On = @TimeStamp WHERE Id = @PTBatchId", new { TimeStamp = timestamp, PTBatchId = printTrailBatchId });
        }

        public int UpdateEnvelopeInventory(PrintTrailBatch printTrailBatch, Dictionary<int?, int> envelopeInventory)
        {
            foreach (var envelope in envelopeInventory)
            {
                db.Execute("usp_UpdateEnvelopeUsageDetails", new { PrintTrailBatchId = printTrailBatch.Id, EnvelopeId = envelope.Key, ShipperId = printTrailBatch.ShipperId, Quantity = envelope.Value, CurrentTime = Common.Now });
            }
            return 1;
        }
    }
}
