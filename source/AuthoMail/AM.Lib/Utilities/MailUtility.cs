using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Mail;
using System.Text;
using System.Threading.Tasks;

namespace AM.Lib
{
    public static class MailUtility
    {
        public static void SendUnexpectedExceptionEmail(string emailTo, string emailCc, string emailSubject, string emailBody)
        {
            using (SmtpClient smtpClient = new SmtpClient())
            {
                using (MailMessage msg = new MailMessage())
                {
                    msg.IsBodyHtml = true;
                    msg.To.Add(emailTo);
                    msg.CC.Add(emailCc);
                    msg.Subject = emailSubject;
                    msg.Priority = MailPriority.High;
                    msg.Body = emailBody;
                    smtpClient.Send(msg);
                }
            }
        }

        public static bool SendBatchSubmittedNotificationEmail(string vendorCode, string printVendorCode, string fileName, int mailPiecesCount, int totalPages)
        {
            bool isEmailSent = false;

            using (MailMessage msg = new MailMessage())
            {
                StringBuilder sb;
                msg.IsBodyHtml = true;
                if (vendorCode == "NORDIS")
                {
                    if (printVendorCode == "DEL_NORDIS")
                    {
                        msg.To.Add(Common.Email_ToDELNordis);
                        msg.CC.Add(Common.Email_CcDELNordis);
                        //Here subject string contains "Batch Submitted To {Location} : {FileName} at {Time} Total Files : {FileCount} Total Page Count : {PageCount}"
                        msg.Subject = Common.ApplicationEnvironment + " : " + Common.SubmitDELNordisBatchEmailSubject.Fill(vendorCode, Path.GetFileName(fileName), Common.UtcToEst(Common.GetCurrentTime()).ToString("MM/dd/yyyy hh:mm tt") + " EST", mailPiecesCount, totalPages);
                        sb = new StringBuilder(File.ReadAllText(Common.SubmitDELNordisBatchEmailTemplate));
                    }
                    else
                    {
                        msg.To.Add(Common.Email_ToNordis);
                        msg.CC.Add(Common.Email_CcNordis);
                        //Here subject string contains "Batch Submitted To {Location} : {FileName} at {Time} Total Files : {FileCount} Total Page Count : {PageCount}"
                        msg.Subject = Common.ApplicationEnvironment + " : " + Common.SubmitNordisBatchEmailSubject.Fill(vendorCode, Path.GetFileName(fileName), Common.UtcToEst(Common.GetCurrentTime()).ToString("MM/dd/yyyy hh:mm tt") + " EST", mailPiecesCount, totalPages);
                        sb = new StringBuilder(File.ReadAllText(Common.SubmitNordisBatchEmailTemplate));
                    }
                }
                else
                {
                    msg.To.Add(Common.Email_ToPCI);
                    msg.CC.Add(Common.Email_CcPCI);
                    //Here subject string contains "Batch Submitted To {Location} : {FileName} at {Time} Total Files : {FileCount} Total Page Count : {PageCount}"
                    msg.Subject = Common.ApplicationEnvironment + " : " + Common.SubmitPCIBatchEmailSubject.Fill(vendorCode, Path.GetFileName(fileName), Common.UtcToEst(Common.GetCurrentTime()).ToString("MM/dd/yyyy hh:mm tt") + " EST", mailPiecesCount, totalPages);
                    sb = new StringBuilder(File.ReadAllText(Common.SubmitPCIBatchEmailTemplate));
                }
                msg.Priority = MailPriority.Normal;
                sb = sb.Replace("<%FileName%>", Path.GetFileName(fileName));
                sb = sb.Replace("<%PrintLocation%>", vendorCode);
                sb = sb.Replace("<%yyyymmdd%>", Common.UtcToEst(Common.GetCurrentTime()).ToString("MM/dd/yyyy"));
                sb = sb.Replace("<%hhmm%>", Common.UtcToEst(Common.GetCurrentTime()).ToString("hh:mm tt") + " EST");
                sb = sb.Replace("<%TotalMailPieces%>", mailPiecesCount.ToString());
                sb = sb.Replace("<%TotalPageCount%>", totalPages.ToString());

                msg.Body = sb.ToString();
                Common.Email_SMTPClient.Send(msg);

                isEmailSent = true;
            }


            return isEmailSent;
        }
        public static bool SendBatchSuspendedNotificationInternalEmail(int printBatchId, string errorMsg)
        {
            bool isEmailSent = false;

            using (MailMessage msg = new MailMessage())
            {
                msg.IsBodyHtml = true;
                msg.To.Add(Common.SuspendEmail_To);
                msg.CC.Add(Common.SuspendEmail_Cc);
                msg.Subject = Common.ApplicationEnvironment + " : " + Common.SuspendBatchEmailSubject + printBatchId;
                msg.Priority = MailPriority.Normal;

                StringBuilder sb = new StringBuilder(File.ReadAllText(Common.SuspendBatchEmailTemplate));
                sb = sb.Replace("<%Reason%>", errorMsg);

                msg.Body = sb.ToString();
                Common.Email_SMTPClient.Send(msg);

                isEmailSent = true;
            }

            return isEmailSent;
        }
    }
}
