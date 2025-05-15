using iTextSharp.text;
using System.Collections.Generic;
using System.Linq;

namespace AM.Services
{
    public class ClientWhiteListDomains
    {
        public int ClientId { get; set; }
        public string IPs { get; set; }
        public string DomainString { get; set; }
        public List<string> Domains
        {
            get
            {
                return DomainString.ToLower().Trim().Split(',').ToList();
            }
        }
    }
}