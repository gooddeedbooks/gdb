using System.Collections.Generic;
using System.Linq;
using Core.Domain;
using Core.Domain.Financials;
using Core.Domain.Sales;
using Dto.Reports;

namespace Services.Sales
{
    public static class CustomerActivity
    {
        public static List<ActivityEntry> Create(IEnumerable<SalesInvoiceHeader> invoices, IEnumerable<SalesReceiptHeader> receipts)
        {
            var result = new List<ActivityEntry>();
            foreach (var invoice in invoices.Where(i => i.GeneralLedgerHeaderId.HasValue))
            {
                var amount = PostedAmount(invoice.GeneralLedgerHeader, invoice.Customer?.AccountsReceivableAccountId, DrOrCrSide.Dr);
                result.Add(new ActivityEntry
                {
                    EntityId = invoice.CustomerId,
                    EntityName = invoice.Customer?.Party?.Name ?? $"Customer #{invoice.CustomerId}",
                    Date = invoice.Date,
                    Type = "Invoice",
                    Reference = invoice.No,
                    Debit = amount,
                    Credit = 0,
                    Warning = amount.HasValue ? null : "Posted invoice amount unavailable: the receivables account no longer matches its ledger entry."
                });
            }

            foreach (var receipt in receipts.Where(r => r.GeneralLedgerHeaderId.HasValue))
            {
                var amount = PostedAmount(receipt.GeneralLedgerHeader, receipt.AccountToDebitId, DrOrCrSide.Dr);
                result.Add(new ActivityEntry
                {
                    EntityId = receipt.CustomerId,
                    EntityName = receipt.Customer?.Party?.Name ?? $"Customer #{receipt.CustomerId}",
                    Date = receipt.Date,
                    Type = "Payment",
                    Reference = receipt.No,
                    Debit = 0,
                    Credit = amount,
                    Warning = amount.HasValue ? null : "Posted payment amount unavailable: its bank account does not match the ledger entry."
                });
            }
            return result;
        }

        private static decimal? PostedAmount(GeneralLedgerHeader ledger, int? accountId, DrOrCrSide side)
        {
            if (ledger == null || !accountId.HasValue)
                return null;
            var lines = ledger.GeneralLedgerLines.Where(line => line.AccountId == accountId.Value && line.DrCr == side).ToList();
            return lines.Count == 0 ? (decimal?)null : lines.Sum(line => line.Amount);
        }
    }
}
