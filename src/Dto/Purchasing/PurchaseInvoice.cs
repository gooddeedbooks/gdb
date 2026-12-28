using System;

namespace Dto.Purchasing
{
    public class PurchaseInvoice : BaseDto
    {
        public string? No { get; set; }
        public int? PurchaseOrderHeaderId { get; set; }
        public string? VendorInvoiceNo { get; set; }
        public int VendorId { get; set; }
        public string? VendorName { get; set; }
        public DateTime InvoiceDate { get; set; }
        public decimal Amount { get { return PostedAmount ?? GetTotalAmount(); } }
        public decimal? TaxAmount { get; set; } = 0m;
        public decimal Shipping { get; set; }
        public decimal? PostedAmount { get; set; }
        public decimal AmountPaid { get; set; }
        public bool IsPaid { get; set; } = false;
        public bool Posted { get; set; }
        public int? FromPurchaseOrderId { get; set; }
        public int? PaymentTermId { get; set; }
        public string? ReferenceNo { get; set; }
        public string? PurchaseOrderNumber { get; set; }
        public bool? ReadyForPosting { get; set; }
        public System.Collections.Generic.IList<PurchaseInvoiceLine> PurchaseInvoiceLines { get; set; }

        public PurchaseInvoice()
        {
            PurchaseInvoiceLines = new System.Collections.Generic.List<PurchaseInvoiceLine>();
        }

        private decimal GetTotalAmount()
        {
            return GetTotalAmountLessTax() + Shipping + TaxAmount.GetValueOrDefault();
        }

        private decimal GetTotalAmountLessTax()
        {
            decimal total = 0;
            foreach (var line in PurchaseInvoiceLines)
            {
                decimal quantityXamount = (line.Amount!.Value * line.Quantity!.Value);
                decimal discount = 0;
                if (line.Discount.HasValue)
                    discount = (line.Discount.Value / 100) > 0 ? (quantityXamount * (line.Discount.Value / 100)) : 0;
                total += Math.Round((line.Amount.Value * line.Quantity.Value) - discount, 2, MidpointRounding.ToEven);
            }
            return total;
        }
    }

    public class PurchaseInvoiceLine : BaseDto
    {
        public int? PurchaseOrderLineId { get; set; }
        public int? MeasurementId { get; set; }
        public int? ItemId { get; set; }
        public int? TaxGroupId { get; set; }
        public decimal? Quantity { get; set; }
        public decimal? Amount { get; set; }
        public decimal? Discount { get; set; }
    }
}
