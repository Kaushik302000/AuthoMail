using AM.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.ServiceProcess;
using System.Text;
using System.Threading.Tasks;

namespace AM.Core
{
    static class Program
    {
        /// <summary>
        /// The main entry point for the application.
        /// </summary>
        static void Main(string[] args)
        {
            bool prepFlag, reportPrepFlag;

            string processName, channelCode = string.Empty, pvCode = string.Empty;
            bool isBundle = false;
            processName = args[0];

            if (!string.IsNullOrWhiteSpace(args[1]))
                channelCode = $"{args[1]}_{Config.Common_Environment}";
            else
            {
                pvCode = args[1];
            }

            if (!string.IsNullOrWhiteSpace(args[2]) && args[2] == "Bundle")
                isBundle = true;

            List<string> ptNames = null;
            if (!string.IsNullOrWhiteSpace(args[3]))
            {
                ptNames = args[3].Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries).ToList();
            }

            switch (processName)
            {
                case "PrepBatch":
                    do
                    {
                        prepFlag = AMCore.PrepPnSJobs(channelCode);
                    } while (prepFlag);
                    break;
                case "SubmitBatch":
                    PnSProcess.SubmitBatchToPrintVendor(pvCode, isBundle, ptNames);
                    break;
                case "GetBatchResponse":
                    PnSProcess.GetSubmittedBatchesPrintVendorResponse(pvCode);
                    break;
                case "ParseBatchResponse":
                    PnSProcess.ProcessPnSResponses(pvCode);
                    break;
                case "ReportPrep":
                    do
                    {
                        reportPrepFlag = AMCore.ReportPreppedProcess();
                    } while (reportPrepFlag);
                    break;
                default:
                    break;
            }
        }
    }
}
