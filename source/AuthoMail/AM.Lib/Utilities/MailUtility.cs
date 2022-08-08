using System;
using System.Collections.Generic;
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
            try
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
            catch (Exception ex)
            {
                log.Error(ex);
            }
        }
    }
}
