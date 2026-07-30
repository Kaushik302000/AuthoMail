using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace AM.Services.Models
{
    public class DelfusPrintDetails
    {
        public string pdfFileName { get; set; }
        public DateTime? LetterGeneratedOn { get; set; }
        public DateTime? PrintedOn { get; set; }
        public DateTime? ShippedOn { get; set; }
    }
}
