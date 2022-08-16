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

        public static bool SendBatchSubmittedNotificationEmail(string printVendorCode, string environment, string emailTo, string emailCc, string emailSubject, string emailTemplate, string fileName, DateTime currentTime, int mailPiecesCount, int totalPages)
        {
            bool isEmailSent = false;

            using (SmtpClient smtpClient = new SmtpClient())
            using (MailMessage msg = new MailMessage())
            {
                StringBuilder sb;
                msg.IsBodyHtml = true;
                msg.To.Add(emailTo);
                msg.CC.Add(emailCc);
                //Here subject string contains "Batch Submitted To {Location} : {FileName} at {Time} Total Files : {FileCount} Total Page Count : {PageCount}"
                msg.Subject = $"{environment} : {emailSubject.Fill(printVendorCode, fileName, currentTime.ToString("MM/dd/yyyy hh:mm tt") + " EST", mailPiecesCount, totalPages)}";
                sb = new StringBuilder(File.ReadAllText(emailTemplate));

                msg.Priority = MailPriority.Normal;
                sb = sb.Replace("<%FileName%>", Path.GetFileName(fileName));
                sb = sb.Replace("<%PrintLocation%>", printVendorCode);
                sb = sb.Replace("<%yyyymmdd%>", currentTime.ToString("MM/dd/yyyy"));
                sb = sb.Replace("<%hhmm%>", currentTime.ToString("hh:mm tt") + " EST");
                sb = sb.Replace("<%TotalMailPieces%>", mailPiecesCount.ToString());
                sb = sb.Replace("<%TotalPageCount%>", totalPages.ToString());

                msg.Body = sb.ToString();
                smtpClient.Send(msg);

                isEmailSent = true;
            }


            return isEmailSent;
        }

        public static bool SendBatchSuspendedNotificationInternalEmail(string appEnvironment, string emailTo, string emailCc, string subject, string template, int printBatchId, string errorMsg)
        {
            bool isEmailSent = false;
            using (SmtpClient smtpClient = new SmtpClient())
            using (MailMessage msg = new MailMessage())
            {
                msg.IsBodyHtml = true;
                msg.To.Add(emailTo);
                msg.CC.Add(emailCc);
                msg.Subject = appEnvironment + " : " + subject + printBatchId;
                msg.Priority = MailPriority.Normal;

                StringBuilder sb = new StringBuilder(File.ReadAllText(template));
                sb = sb.Replace("<%Reason%>", errorMsg);

                msg.Body = sb.ToString();
                smtpClient.Send(msg);

                isEmailSent = true;
            }

            return isEmailSent;
        }

        public static bool SendInvalidResponseFoundNotification(string environment, string emailTo, string emailCc, string subject, string template, string printFileName, string fileName, string errorMsg, string printVendorCode)
        {
            bool isEmailSent = false;

            using (SmtpClient smtpClient = new SmtpClient())
            using (MailMessage msg = new MailMessage())
            {
                msg.IsBodyHtml = true;
                msg.To.Add(emailTo);
                msg.CC.Add(emailCc);
                msg.Subject = environment + " : " + subject;
                msg.Priority = MailPriority.High;

                StringBuilder sb = new StringBuilder(File.ReadAllText(template));
                sb = sb.Replace("<%Reason%>", errorMsg + "<br/><br/>Batch Name: {0} <br/><br/>".Fill(Path.GetFileNameWithoutExtension(printFileName)) + " <br/>File Name : {0}".Fill(fileName));

                msg.Body = sb.ToString();
                smtpClient.Send(msg);

                isEmailSent = true;
            }

            return isEmailSent;
        }
    }
}
