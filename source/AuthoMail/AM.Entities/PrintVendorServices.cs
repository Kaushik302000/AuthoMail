using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace AM.Entities
{
    public class PrintTrailDetail
    {
        public int PrintTrailId { get; set; }
        public int PrintVendorId { get; set; }
        public int SFTChannelId { get; set; }
        public string PrintVendorName { get; set; }
        public string BusinessCode { get; set; }
        public string PrintVendorCode { get; set; }
        public string VendorCode { get; set; }
        public string TrailName { get; set; }
        public bool SimulateTrail { get; set; }
        public bool IsSinglePdf { get; set; }
        public bool IsManifestRequired { get; set; }
        public string Protocol { get; set; }
        public string Host { get; set; }
        public string UserName { get; set; }
        public string Password { get; set; }
        public string ToADEDir { get; set; }
        public string FromADEDir { get; set; }
        public int ShipperId { get; set; }
    }

    public class DallasBatch
    {
        public string AppCode { get; set; }
        public string BatchName { get; set; }
        public DateTime StartDate { get; set; }
        public DateTime EndDate { get; set; }
        public string ShippingCarrier { get; set; }
        public string ShippingServiceType { get; set; }
    }

    public class DallasBatchTiming
    {
        public string AppCode { get; set; }
        public string BatchName { get; set; }
        public TimeSpan StartTime { get; set; }
        public TimeSpan EndTime { get; set; }
        public string ShippingCarrier { get; set; }
        public string ShippingServiceType { get; set; }
        public bool IsSaturday { get; set; }
    }

    public class MailPieceDetail
    {
        public int MailBatchId { get; set; }
        public int ClientId { get; set; }
        public string AppCode { get; set; }
        public string Alias { get; set; }
        public int DocTypeId { get; set; }
        public int? MailPieceId { get; set; }
        public string ShippingCarrier { get; set; }
        public string ShippingServiceType { get; set; }
        public DateTime? EffectiveReceivedOnEst { get; set; }
        public int SequenceNo { get; set; }
        public DateTime MailPieceDueDate { get; set; }
        public int? EnvelopeId { get; set; }
        public string EnvelopeName { get; set; }
        public string EnvelopePartNo { get; set; }
        public string EnvelopeDesc { get; set; }
        public string PrintSize { get; set; }
        public string PrintFormat { get; set; }
        public int ShipperId { get; set; }
        public string Inserts { get; set; }
        public string InsertsPartNos { get; set; }
        public string InsertsIds { get; set; }
        public string DallasBatchName { get; set; }
        public string CustomerId { get; set; }
        public bool IsForeignAddress { get; set; }
        public string DocumentCode { get; set; }
        public bool IsChecks { get; set; }
        public string ChecksPageNumbers { get; set; }
        public string ShippingStatus { get; set; }
        public int PrintTrailBatchId { get; set; }
        public int TotalPages { get; set; }
        public int TotalSheets { get; set; }
        public string PDFFileName { get; set; }
        public bool IsQCRequested { get; set; }
        public bool IsPullBackRequested { get; set; }
    }

    public class PrintTrailBatch
    {
        public int Id { get; set; }
        public int ShipperId { get; set; }
        public int PrintTrailId { get; set; }
        public string PrintBatchName { get; set; }
        public bool IsSinglePdf { get; set; }
        public bool IsManifestRequired { get; set; }
        public bool IsSubmitted { get; set; }
        public DateTime? SubmittedOn { get; set; }
        public bool IsMRDFReceived { get; set; }
        public DateTime? MRDFReceivedOn { get; set; }
        public bool IsSuspended { get; set; }
        public DateTime? SuspendedOn { get; set; }
        public string ValidationErrors { get; set; }
        public Int64? ZipFileSize { get; set; }
    }

    public class SubmittedBatches
    {
        public int PrintTrailBatchId { get; set; }
        public string PrintBatchName { get; set; }
        public List<string> ReceivedFileList { get; set; }
    }

    public class PnSErrorResponse
    {
        public int MailPieceId { get; set; }
        public string ErrorDesc { get; set; }
    }
}
