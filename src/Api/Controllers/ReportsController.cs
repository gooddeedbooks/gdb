using System;
using System.Collections.Generic;
using System.Linq;
using Core.Data;
using Core.Domain;
using Core.Domain.Financials;
using Core.Domain.Purchases;
using Core.Domain.Sales;
using Dto.Reports;
using Microsoft.AspNetCore.Mvc;

namespace Api.Controllers
{
    [Route("api/reports")]
    public class ReportsController : Controller
    {
        private readonly IRepository<SalesInvoiceHeader> _salesInvoices;
        private readonly IRepository<SalesReceiptHeader> _receipts;
        private readonly IRepository<PurchaseInvoiceHeader> _purchaseInvoices;
        private readonly IRepository<VendorPayment> _payments;
        private readonly IRepository<Bank> _banks;
        private readonly IRepository<GeneralLedgerLine> _ledgerLines;

        public ReportsController(IRepository<SalesInvoiceHeader> salesInvoices, IRepository<SalesReceiptHeader> receipts,
            IRepository<PurchaseInvoiceHeader> purchaseInvoices, IRepository<VendorPayment> payments,
            IRepository<Bank> banks, IRepository<GeneralLedgerLine> ledgerLines)
        {
            _salesInvoices = salesInvoices;
            _receipts = receipts;
            _purchaseInvoices = purchaseInvoices;
            _payments = payments;
            _banks = banks;
            _ledgerLines = ledgerLines;
        }

        [HttpGet("customer-activity")]
        public IActionResult CustomerActivity()
        {
            var invoices = _salesInvoices.GetAllIncluding(i => i.Customer.Party, i => i.GeneralLedgerHeader.GeneralLedgerLines)
                .Where(i => i.GeneralLedgerHeaderId != null).ToList();
            var receipts = _receipts.GetAllIncluding(r => r.Customer!.Party, r => r.GeneralLedgerHeader!.GeneralLedgerLines)
                .Where(r => r.GeneralLedgerHeaderId != null).ToList();
            var result = Services.Sales.CustomerActivity.Create(invoices, receipts);
            return Ok(result.OrderByDescending(row => row.Date).ThenBy(row => row.EntityName).ToList());
        }

        [HttpGet("vendor-activity")]
        public IActionResult VendorActivity()
        {
            var result = new List<ActivityEntry>();
            var invoices = _purchaseInvoices.GetAllIncluding(i => i.Vendor.Party, i => i.GeneralLedgerHeader.GeneralLedgerLines)
                .Where(i => i.GeneralLedgerHeaderId != null).AsEnumerable();
            foreach (var invoice in invoices)
            {
                var amount = PostedAmount(invoice.GeneralLedgerHeader, invoice.Vendor?.AccountsPayableAccountId, DrOrCrSide.Cr);
                result.Add(new ActivityEntry
                {
                    EntityId = invoice.VendorId ?? -1, EntityName = invoice.Vendor?.Party?.Name ?? $"Vendor #{invoice.VendorId}", Date = invoice.Date,
                    Type = "Invoice", Reference = invoice.ReferenceNo, Debit = 0, Credit = amount,
                    Warning = amount.HasValue ? null : "Posted invoice amount unavailable: the payables account no longer matches its ledger entry."
                });
            }

            var payments = _payments.GetAllIncluding(p => p.Vendor.Party)
                .Where(p => p.GeneralLedgerHeaderId != null).AsEnumerable();
            foreach (var payment in payments)
            {
                result.Add(new ActivityEntry
                {
                    EntityId = payment.VendorId, EntityName = payment.Vendor?.Party?.Name ?? $"Vendor #{payment.VendorId}", Date = payment.Date,
                    Type = "Payment", Reference = payment.No, Debit = payment.Amount, Credit = 0
                });
            }
            return Ok(result.OrderByDescending(row => row.Date).ThenBy(row => row.EntityName).ToList());
        }

        [HttpGet("bank-activity")]
        public IActionResult BankActivity()
        {
            var banks = _banks.Table.Where(bank => bank.AccountId.HasValue).ToList();
            var accountIds = banks.Select(bank => bank.AccountId.GetValueOrDefault()).Distinct().ToList();
            var lines = _ledgerLines.GetAllIncluding(line => line.GeneralLedgerHeader)
                .Where(line => accountIds.Contains(line.AccountId)).AsEnumerable().ToList();
            var result = new List<ActivityEntry>();
            foreach (var bank in banks)
            {
                foreach (var line in lines.Where(line => line.AccountId == bank.AccountId))
                {
                    result.Add(new ActivityEntry
                    {
                        EntityId = bank.Id, EntityName = bank.Name, Date = line.GeneralLedgerHeader.Date,
                        Type = line.GeneralLedgerHeader.DocumentType.ToString(), Reference = line.GeneralLedgerHeader.Id.ToString(),
                        Debit = line.DrCr == DrOrCrSide.Dr ? line.Amount : 0,
                        Credit = line.DrCr == DrOrCrSide.Cr ? line.Amount : 0
                    });
                }
            }
            return Ok(result.OrderByDescending(row => row.Date).ThenBy(row => row.EntityName).ToList());
        }

        private static decimal? PostedAmount(GeneralLedgerHeader? ledger, int? accountId, DrOrCrSide side)
        {
            if (ledger == null || !accountId.HasValue)
                return null;
            var lines = ledger.GeneralLedgerLines.Where(line => line.AccountId == accountId.Value && line.DrCr == side).ToList();
            return lines.Count == 0 ? (decimal?)null : lines.Sum(line => line.Amount);
        }
    }
}
