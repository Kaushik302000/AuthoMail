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
    }
}
