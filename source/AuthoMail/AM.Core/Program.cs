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
            bool prepFlag, submitFlag, getResponseFlag, parseResFlag, reportPrepFlag;
            var processValue = args[0];
            switch (processValue)
            {
                case "Prep":
                    do
                    {
                        prepFlag = AMCore.PrepPnSJobs();
                    } while (prepFlag);
                    break;
                case "Submit":
                    do
                    {
                        submitFlag = AMCore.SubmitBatchesDocTypeWiseToPrintVendor();
                    } while (submitFlag);
                    break;
                case "GetResponse":
                    do
                    {
                        getResponseFlag = AMCore.GetSubmittedPnSResponses();
                    } while (getResponseFlag);
                    break;
                case "ParseResponse":
                    do
                    {
                        parseResFlag = AMCore.ProcessPnSResponses();
                    } while (parseResFlag);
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
