//-----------------------------------------------------------------------
// <copyright file="PurchasingService.cs" company="AccountGo">
// Copyright (c) AccountGo. All rights reserved.
// <author>Marvin Perez</author>
// <date>1/11/2015 9:48:38 AM</date>
// </copyright>
//-----------------------------------------------------------------------

using Core.Data;
using Core.Domain;
using Core.Domain.Financials;
using Core.Domain.Items;
using Core.Domain.Purchases;
using Core.Domain.TaxSystem;
using Services.Financial;
using Services.Inventory;
using System.Collections.Generic;
using System.Linq;
using System;
using System.Threading;
using Microsoft.Extensions.Logging;
using Services.Sales;

namespace Services.Purchasing
{
    public partial class PurchasingService : BaseService, IPurchasingService
    {
        private readonly IFinancialService _financialService;
        private readonly IInventoryService _inventoryService;

        private readonly ILogger<PurchasingService> _logger;

        private readonly IRepository<PurchaseOrderHeader> _purchaseOrderRepo;
        private readonly IRepository<PurchaseOrderLine> _purchaseOrderLineRepo;
        private readonly IRepository<PurchaseInvoiceHeader> _purchaseInvoiceRepo;
        private readonly IRepository<PurchaseReceiptHeader> _purchaseReceiptRepo;
        private readonly IRepository<Vendor> _vendorRepo;
        private readonly IRepository<Account> _accountRepo;
        private readonly IRepository<Item> _itemRepo;
        private readonly IRepository<Measurement> _measurementRepo;
        private readonly IRepository<SequenceNumber> _sequenceNumberRepo;
        private readonly IRepository<VendorPayment> _vendorPaymentRepo;
        private readonly IRepository<GeneralLedgerSetting> _generalLedgerSettingRepo;
        private readonly IRepository<PaymentTerm> _paymentTermRepo;
        private readonly IRepository<Bank> _bankRepo;
        private readonly IRepository<Contact> _contactRepo;
        private readonly IPurchaseOrderRepository _purchaseOrderHeaderRepository;

        public PurchasingService(IFinancialService financialService,
            IInventoryService inventoryService,
            IRepository<PurchaseOrderHeader> purchaseOrderRepo,
            IRepository<PurchaseOrderLine> purchaseOrderLineRepo,
            IRepository<PurchaseInvoiceHeader> purchaseInvoiceRepo,
            IRepository<PurchaseReceiptHeader> purchaseReceiptRepo,
            IRepository<Vendor> vendorRepo,
            IRepository<Account> accountRepo,
            IRepository<Item> itemRepo,
            IRepository<Measurement> measurementRepo,
            IRepository<SequenceNumber> sequenceNumberRepo,
            IRepository<VendorPayment> vendorPaymentRepo,
            IRepository<GeneralLedgerSetting> generalLedgerSettingRepo,
            IRepository<PaymentTerm> paymentTermRepo,
            IRepository<Bank> bankRepo,
            IRepository<Contact> contactRepo,
            IPurchaseOrderRepository purchaseOrderHeaderRepository,
            ILogger<PurchasingService> logger
            )
            : base(sequenceNumberRepo, generalLedgerSettingRepo, paymentTermRepo, bankRepo)
        {
            _financialService = financialService;
            _inventoryService = inventoryService;
            _purchaseOrderRepo = purchaseOrderRepo;
            _purchaseOrderLineRepo = purchaseOrderLineRepo;
            _purchaseInvoiceRepo = purchaseInvoiceRepo;
            _purchaseReceiptRepo = purchaseReceiptRepo;
            _vendorRepo = vendorRepo;
            _accountRepo = accountRepo;
            _itemRepo = itemRepo;
            _measurementRepo = measurementRepo;
            _sequenceNumberRepo = sequenceNumberRepo;
            _vendorPaymentRepo = vendorPaymentRepo;
            _generalLedgerSettingRepo = generalLedgerSettingRepo;
            _paymentTermRepo = paymentTermRepo;
            _bankRepo = bankRepo;
            _purchaseOrderHeaderRepository = purchaseOrderHeaderRepository;
            _contactRepo = contactRepo;
            _logger = logger;
        }

        public void AddPurchaseInvoice(PurchaseInvoiceHeader purchaseIvoice, int? purchaseOrderId)
        {
            #region Auto create purchase order
            if (!purchaseOrderId.HasValue)
            {
                var po = new PurchaseOrderHeader()
                {
                    Date = purchaseIvoice.Date,
                    No = GetNextNumber(SequenceNumberTypes.PurchaseOrder).ToString(),
                    Vendor = purchaseIvoice.Vendor,
                    VendorId = purchaseIvoice.VendorId.Value,
                    Description = purchaseIvoice.Description,
                };
                foreach (var line in purchaseIvoice.PurchaseInvoiceLines)
                {
                    var item = _inventoryService.GetItemById(line.ItemId);

                    var orderLine = new PurchaseOrderLine()
                    {
                        ItemId = item.Id,
                        MeasurementId = item.PurchaseMeasurementId ?? item.SmallestMeasurementId,
                        TaxGroupId = line.TaxGroupId,
                        Quantity = line.Quantity,
                        Cost = item.Cost.Value,
                        Discount = line.Discount.HasValue ? line.Discount.Value : 0,
                        Amount = line.Amount,
                    };
                    po.PurchaseOrderLines.Add(orderLine);
                    line.PurchaseOrderLine = orderLine;
                }
                purchaseIvoice.PurchaseOrders.Add(po);
                //var poReceipt = new PurchaseReceiptHeader()
                //{
                //    Date = DateTime.Now,
                //    VendorId = po.VendorId.Value,
                //    PurchaseOrderHeaderId = po.Id,
                //};

                //foreach (var line in purchaseIvoice.PurchaseInvoiceLines)
                //{
                //    poReceipt.PurchaseReceiptLines.Add(new PurchaseReceiptLine()
                //    {
                //        ItemId = line.ItemId,
                //        MeasurementId = line.MeasurementId,
                //        Quantity = line.Quantity,
                //        ReceivedQuantity = (line.ReceivedQuantity.HasValue ? line.ReceivedQuantity.Value : 0),
                //        Cost = line.Cost.Value,
                //        Amount = line.Cost.Value * (line.ReceivedQuantity.HasValue ? line.ReceivedQuantity.Value : 0),
                //    });
                //}

                //po.PurchaseReceipts.Add(poReceipt);

                //AddPurchaseOrderReceipt(poReceipt);
            }
            #endregion

            purchaseIvoice.GeneralLedgerHeader = CreatePurchaseInvoiceLedger(purchaseIvoice);
            purchaseIvoice.No = GetNextNumber(SequenceNumberTypes.PurchaseInvoice).ToString();
            _purchaseInvoiceRepo.Insert(purchaseIvoice);
            if (purchaseOrderId.HasValue)
                _purchaseOrderRepo.Update(GetPurchaseOrderById(purchaseOrderId.Value));
        }

        public void AddPurchaseOrder(PurchaseOrderHeader purchaseOrder, bool toSave)
        {
            purchaseOrder.No = GetNextNumber(SequenceNumberTypes.PurchaseOrder).ToString();

            if (toSave)
                _purchaseOrderRepo.Insert(purchaseOrder);
        }

        public void UpdatePurchaseOrder(PurchaseOrderHeader purchaseOrder)
        {
            _purchaseOrderRepo.Update(purchaseOrder);
        }

        public void AddPurchaseOrderReceipt(PurchaseReceiptHeader purchaseOrderReceipt)
        {
            var glLines = new List<GeneralLedgerLine>();
            decimal totalAmount = purchaseOrderReceipt.PurchaseReceiptLines.Sum(d => d.Amount);
            decimal taxAmount = purchaseOrderReceipt.GetTotalTax();
            decimal totalDiscount = 0;

            foreach (var lineItem in purchaseOrderReceipt.PurchaseReceiptLines)
            {
                var item = _inventoryService.GetItemById(lineItem.ItemId);
                decimal lineItemTotalAmountAfterTax = lineItem.Amount - lineItem.LineTaxAmount;

                GeneralLedgerLine debitInventory = _financialService.CreateGeneralLedgerLine(DrOrCrSide.Dr, item.InventoryAccount.Id, lineItemTotalAmountAfterTax);
                glLines.Add(debitInventory);

                GeneralLedgerLine creditGRNClearingAccount = _financialService.CreateGeneralLedgerLine(DrOrCrSide.Cr, GetGeneralLedgerSetting().GoodsReceiptNoteClearingAccountId.Value, lineItemTotalAmountAfterTax);
                glLines.Add(creditGRNClearingAccount);

                lineItem.InventoryControlJournal = _inventoryService.CreateInventoryControlJournal(lineItem.ItemId,
                    item.PurchaseMeasurementId.HasValue ? item.PurchaseMeasurementId.Value : 1,
                    DocumentTypes.PurchaseReceipt,
                    lineItem.ReceivedQuantity,
                    null,
                    lineItem.ReceivedQuantity * item.Cost,
                    null);
            }

            if (taxAmount > 0)
            {
            }

            if (totalDiscount > 0)
            {
            }

            GeneralLedgerHeader glHeader = _financialService.CreateGeneralLedgerHeader(DocumentTypes.PurchaseReceipt, purchaseOrderReceipt.Date, string.Empty);
            glHeader.GeneralLedgerLines = glLines;

            if (_financialService.ValidateGeneralLedgerEntry(glHeader))
            {
                purchaseOrderReceipt.GeneralLedgerHeader = glHeader;

                purchaseOrderReceipt.No = GetNextNumber(SequenceNumberTypes.PurchaseReceipt).ToString();
                _purchaseReceiptRepo.Insert(purchaseOrderReceipt);
            }
        }

        public IEnumerable<Vendor> GetVendors()
        {
            System.Linq.Expressions.Expression<Func<Vendor, object>>[] includeProperties = {
                v => v.Party,
                v => v.PrimaryContact,
                v => v.PrimaryContact.Party,
                v => v.PaymentTerm,
                v => v.PurchaseAccount,
                v => v.PurchaseDiscountAccount,
                v => v.AccountsPayableAccount,
                v => v.VendorPayments,
                v => v.TaxGroup,
                v => v.PurchaseInvoices,
                v => v.PurchaseOrders,
                v => v.PurchaseReceipts
            };

            var vendors = _vendorRepo.GetAllIncluding(includeProperties);

            foreach (var vendor in vendors)
            {
                foreach (var invoice in vendor.PurchaseInvoices)
                {
                    var loaded = GetPurchaseInvoiceById(invoice.Id);
                    invoice.PurchaseInvoiceLines = loaded.PurchaseInvoiceLines;
                    invoice.GeneralLedgerHeader = loaded.GeneralLedgerHeader;
                    invoice.Vendor = vendor;
                }
            }

            return vendors;
        }

        public Vendor GetVendorById(int id)
        {
            var vendor = _vendorRepo.GetAllIncluding(
                v => v.Party,
                v => v.PrimaryContact,
                v => v.PrimaryContact.Party,
                v => v.PaymentTerm,
                v => v.PurchaseAccount,
                v => v.PurchaseDiscountAccount,
                v => v.AccountsPayableAccount,
                v => v.VendorPayments,
                v => v.TaxGroup,
                v => v.PurchaseInvoices,
                v => v.PurchaseOrders,
                v => v.PurchaseReceipts,
                v => v.VendorContact
                )
                .Where(v => v.Id == id)
                .FirstOrDefault();

            foreach (var invoice in vendor.PurchaseInvoices)
            {
                var loaded = GetPurchaseInvoiceById(invoice.Id);
                invoice.PurchaseInvoiceLines = loaded.PurchaseInvoiceLines;
                invoice.GeneralLedgerHeader = loaded.GeneralLedgerHeader;
                invoice.Vendor = vendor;
            }

            foreach (var vendorContact in vendor.VendorContact)
            {
                var contact = GetContacyById(vendorContact.ContactId);
                vendorContact.Contact = contact;
            }

            return vendor;
        }

        public IEnumerable<PurchaseOrderHeader> GetPurchaseOrders()
        {
            var query = _purchaseOrderHeaderRepository.GetAllPurchaseOrders();
            return query;
        }

        public PurchaseOrderHeader GetPurchaseOrderById(int id)
        {
            var purchOrder = GetPurchaseOrders()
                .Where(po => po.Id == id)
                .FirstOrDefault();

            return purchOrder;
        }

        public PurchaseOrderLine GetPurchaseOrderLineById(int id)
        {
            var purchaseOrderLine = _purchaseOrderLineRepo.GetAllIncluding(
                line => line.PurhcaseOrderHeader,
                line => line.PurhcaseOrderHeader.PurchaseOrderLines
                )
                .Where(line => line.Id == id)
                .FirstOrDefault();

            return purchaseOrderLine;
        }

        public PurchaseReceiptHeader GetPurchaseReceiptById(int id)
        {
            var purchReceipt = _purchaseReceiptRepo.GetAllIncluding(pr => pr.Vendor,
                pr => pr.Vendor.Party,
                pr => pr.PurchaseReceiptLines)
                .Where(pr => pr.Id == id)
                .FirstOrDefault();

            return purchReceipt;
        }

        public void AddVendor(Vendor vendor)
        {
            vendor.AccountsPayableAccountId = _accountRepo.Table.Where(a => a.AccountCode == "20110").FirstOrDefault().Id;
            if (!vendor.PurchaseAccountId.HasValue)
                vendor.PurchaseAccountId = _accountRepo.Table.Where(a => a.AccountCode == "50200").FirstOrDefault().Id;
            vendor.PurchaseDiscountAccountId = _accountRepo.Table.Where(a => a.AccountCode == "50400").FirstOrDefault().Id;

            vendor.No = GetNextNumber(SequenceNumberTypes.Vendor).ToString();
            _vendorRepo.Insert(vendor);
        }

        public void UpdateVendor(Vendor vendor)
        {
            _vendorRepo.Update(vendor);
        }

        public IEnumerable<PurchaseInvoiceHeader> GetPurchaseInvoices()
        {
            var query = _purchaseInvoiceRepo.GetAllIncluding(inv => inv.Vendor,
                inv => inv.Vendor.Party,
                inv => inv.VendorPayments,
                inv => inv.PurchaseInvoiceLines,
                inv => inv.GeneralLedgerHeader,
                inv => inv.GeneralLedgerHeader.GeneralLedgerLines);

            return query.AsEnumerable();
        }

        public PurchaseInvoiceHeader GetPurchaseInvoiceById(int id)
        {
            var invoice = _purchaseInvoiceRepo.GetAllIncluding(inv => inv.Vendor,
                inv => inv.Vendor.Party,
                inv => inv.PurchaseInvoiceLines,
                inv => inv.GeneralLedgerHeader.GeneralLedgerLines,
                inv => inv.VendorPayments)
                .Where(inv => inv.Id == id)
                .FirstOrDefault();

            return invoice;
        }

        public void SavePayment(int invoiceId, int vendorId, int accountId, decimal amount, DateTime date)
        {
            var payment = new VendorPayment()
            {
                VendorId = vendorId,
                PurchaseInvoiceHeaderId = invoiceId,
                Date = date,
                Amount = amount,
            };
            var vendor = GetVendorById(vendorId);
            var debit = _financialService.CreateGeneralLedgerLine(DrOrCrSide.Dr, vendor.AccountsPayableAccountId.Value, amount);
            var credit = _financialService.CreateGeneralLedgerLine(DrOrCrSide.Cr, accountId, amount);
            var glHeader = _financialService.CreateGeneralLedgerHeader(DocumentTypes.PurchaseInvoicePayment, date, string.Empty);
            glHeader.GeneralLedgerLines.Add(debit);
            glHeader.GeneralLedgerLines.Add(credit);

            if (!_financialService.ValidateGeneralLedgerEntry(glHeader))
                throw new InvalidOperationException("The payment general ledger entry is invalid.");

            payment.GeneralLedgerHeader = glHeader;
            payment.No = GetNextNumber(SequenceNumberTypes.VendorPayment).ToString();
            _vendorPaymentRepo.Insert(payment);
        }

        public void SavePurchaseInvoice(PurchaseInvoiceHeader purchaseInvoice, PurchaseOrderHeader purchaseOrder)
        {
            // This method should be in a single transaction. when one fails, roll back all changes.
            try
            {
                // is there any new order line item? save it first. otherwise, saving invoice will fail.
                if (purchaseOrder != null && purchaseOrder.PurchaseOrderLines.Where(id => id.Id == 0).Count() > 0)
                {
                    if (purchaseOrder.Id == 0)
                    {
                        purchaseOrder.No = GetNextNumber(SequenceNumberTypes.SalesOrder).ToString();
                        purchaseOrder.Status = (int)PurchaseOrderStatus.Draft;
                        _purchaseOrderRepo.Insert(purchaseOrder);
                    }
                    else
                    {
                        _purchaseOrderRepo.Update(purchaseOrder);
                    }
                }

                if (purchaseInvoice.Id == 0)
                {
                    purchaseInvoice.No = GetNextNumber(SequenceNumberTypes.SalesInvoice).ToString();
                    _purchaseInvoiceRepo.Insert(purchaseInvoice);
                }
                else
                {
                    _purchaseInvoiceRepo.Update(purchaseInvoice);
                }

                UpdatePurchaseOrderStatus(purchaseInvoice, purchaseOrder);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex.Message);
                throw; // throw again
            }
        }

        private void UpdatePurchaseOrderStatus(PurchaseInvoiceHeader purchaseInvoice, PurchaseOrderHeader purchaseOrder)
        {
            // update the purchase order status
            if (purchaseOrder == null)
            {
                // get the first order line
                purchaseOrder =
                    GetPurchaseOrderLineById(
                        purchaseInvoice.PurchaseInvoiceLines.FirstOrDefault().PurchaseOrderLineId.GetValueOrDefault())
                        .PurhcaseOrderHeader;
            }
            // if all orderline has no remaining qty to invoice, set the status to fullyinvoice
            bool hasRemainingQtyToInvoice = false;
            foreach (var line in purchaseOrder.PurchaseOrderLines)
            {
                if (line.GetRemainingQtyToInvoice() > 0)
                {
                    hasRemainingQtyToInvoice = true;
                    break;
                }
            }
            if (!hasRemainingQtyToInvoice)
            {
                purchaseOrder.Status = PurchaseOrderStatus.FullReceived;
                _purchaseOrderRepo.Update(purchaseOrder);
            }
        }

        public void PostPurchaseInvoice(int invoiceId)
        {
            var purchaseInvoice = GetPurchaseInvoiceById(invoiceId);
            if (purchaseInvoice == null)
                throw new InvalidOperationException("Purchase invoice not found.");

            if (purchaseInvoice.GeneralLedgerHeaderId.HasValue)
                throw new Exception("Invoice is already posted. Update is not allowed.");

            purchaseInvoice.GeneralLedgerHeader = CreatePurchaseInvoiceLedger(purchaseInvoice);
            purchaseInvoice.No = GetNextNumber(SequenceNumberTypes.PurchaseInvoice).ToString();
            _purchaseInvoiceRepo.Update(purchaseInvoice);
        }

        public List<KeyValuePair<int, decimal>> CalculatePurchaseInvoiceTaxes(IEnumerable<PurchaseInvoiceLine> lines)
        {
            var lineList = lines.ToList();
            if (lineList.Any(line => line.Quantity <= 0 || line.Amount < 0 ||
                line.Discount.GetValueOrDefault() < 0 || line.Discount.GetValueOrDefault() > 100))
                throw new InvalidOperationException("Invoice quantities must be positive, prices cannot be negative, and discounts must be between 0 and 100 percent.");
            var groupIds = lineList.Where(line => line.TaxGroupId.GetValueOrDefault() > 0)
                .Select(line => line.TaxGroupId.Value).Distinct().ToList();
            if (groupIds.Count == 0) return new List<KeyValuePair<int, decimal>>();
            var groups = _financialService.GetTaxGroups().Where(group => groupIds.Contains(group.Id)).ToList();
            var taxes = _financialService.GetTaxes().ToList();
            var result = new List<KeyValuePair<int, decimal>>();
            foreach (var line in lineList.Where(line => line.TaxGroupId.GetValueOrDefault() > 0))
            {
                var group = groups.FirstOrDefault(value => value.Id == line.TaxGroupId && value.IsActive)
                    ?? throw new InvalidOperationException("The selected tax group is unavailable or inactive.");
                var taxIds = group.TaxGroupTax.Select(value => value.TaxId).Distinct().ToList();
                var components = taxes.Where(tax => tax.IsActive && taxIds.Contains(tax.Id)).ToList();
                if (components.Count != taxIds.Count)
                    throw new InvalidOperationException("The selected tax group contains an unavailable or inactive tax.");
                var item = _inventoryService.GetItemById(line.ItemId);
                if (item == null)
                    throw new InvalidOperationException("The invoice item could not be found.");
                if (item.ItemTaxGroup != null && item.ItemTaxGroup.IsFullyExempt)
                    components.Clear();
                else if (item.ItemTaxGroup?.ItemTaxGroupTax?.Count > 0)
                {
                    var applicableTaxIds = item.ItemTaxGroup.ItemTaxGroupTax
                        .Where(value => !value.IsExempt).Select(value => value.TaxId).ToList();
                    components = components.Where(tax => applicableTaxIds.Contains(tax.Id)).ToList();
                }
                var net = Math.Round(line.Quantity * line.Amount * (1 - line.Discount.GetValueOrDefault() / 100), 2, MidpointRounding.ToEven);
                result.AddRange(TaxCalculator.AddedTaxes(net, components));
            }
            return result;
        }

        public List<KeyValuePair<int, decimal>> CalculatePurchaseInvoiceShippingTaxes(IEnumerable<PurchaseInvoiceLine> lines, decimal shipping)
        {
            if (shipping < 0 || decimal.Round(shipping, 2) != shipping)
                throw new InvalidOperationException("Shipping must be a non-negative amount with at most two decimal places.");
            var result = new List<KeyValuePair<int, decimal>>();
            if (shipping == 0) return result;
            var groupIds = lines.Select(line => line.TaxGroupId.GetValueOrDefault()).Distinct().ToList();
            if (groupIds.Count > 1)
                throw new InvalidOperationException("Select one invoice tax before adding shipping to an invoice with mixed line taxes.");
            if (groupIds.Count == 0 || groupIds[0] == 0) return result;
            var group = _financialService.GetTaxGroups().FirstOrDefault(value => value.Id == groupIds[0] && value.IsActive)
                ?? throw new InvalidOperationException("The selected tax group is unavailable or inactive.");
            var taxIds = group.TaxGroupTax.Select(value => value.TaxId).Distinct().ToList();
            var taxes = _financialService.GetTaxes().Where(tax => tax.IsActive && taxIds.Contains(tax.Id)).ToList();
            if (taxes.Count != taxIds.Count)
                throw new InvalidOperationException("The selected tax group contains an unavailable or inactive tax.");
            return TaxCalculator.AddedTaxes(shipping, taxes);
        }

        public decimal GetPurchaseInvoiceAmount(PurchaseInvoiceHeader invoice)
        {
            if (invoice.GeneralLedgerHeaderId.HasValue)
            {
                var lines = invoice.GeneralLedgerHeader?.GeneralLedgerLines
                    .Where(line => line.AccountId == invoice.Vendor?.AccountsPayableAccountId && line.DrCr == DrOrCrSide.Cr)
                    .ToList();
                if (lines == null || lines.Count == 0)
                    throw new InvalidOperationException("The posted invoice's accounts payable amount is unavailable.");
                return lines.Sum(line => line.Amount);
            }

            var subtotal = invoice.PurchaseInvoiceLines.Sum(line =>
                Math.Round(line.Quantity * line.Amount * (1 - line.Discount.GetValueOrDefault() / 100), 2, MidpointRounding.ToEven));
            return subtotal + invoice.ShippingHandlingCharge
                + CalculatePurchaseInvoiceTaxes(invoice.PurchaseInvoiceLines).Sum(tax => tax.Value)
                + CalculatePurchaseInvoiceShippingTaxes(invoice.PurchaseInvoiceLines, invoice.ShippingHandlingCharge).Sum(tax => tax.Value);
        }

        public decimal GetVendorBalance(Vendor vendor)
        {
            return vendor.PurchaseInvoices.Sum(GetPurchaseInvoiceAmount) - vendor.VendorPayments.Sum(payment => payment.Amount);
        }

        private GeneralLedgerHeader CreatePurchaseInvoiceLedger(PurchaseInvoiceHeader invoice)
        {
            if (invoice.PurchaseInvoiceLines == null || invoice.PurchaseInvoiceLines.Count == 0)
                throw new InvalidOperationException("The invoice must contain at least one line.");
            var ledger = _financialService.CreateGeneralLedgerHeader(DocumentTypes.PurchaseInvoice, invoice.Date, invoice.Description);
            var taxAmounts = CalculatePurchaseInvoiceTaxes(invoice.PurchaseInvoiceLines);
            taxAmounts.AddRange(CalculatePurchaseInvoiceShippingTaxes(invoice.PurchaseInvoiceLines, invoice.ShippingHandlingCharge));
            var settings = GetGeneralLedgerSetting();
            var clearingAccountId = settings?.GoodsReceiptNoteClearingAccountId
                ?? throw new InvalidOperationException("The goods receipt clearing account is not configured.");
            var shippingAccountId = settings?.ShippingChargeAccountId;
            if (invoice.ShippingHandlingCharge > 0 && !shippingAccountId.HasValue)
                throw new InvalidOperationException("The shipping charge account is not configured.");
            var subtotal = 0m;
            foreach (var line in invoice.PurchaseInvoiceLines)
            {
                var item = _inventoryService.GetItemById(line.ItemId);
                if (item == null || !item.GLAccountsValidated())
                    throw new InvalidOperationException("Item is not correctly set up for financial transactions.");
                var net = Math.Round(line.Quantity * line.Amount * (1 - line.Discount.GetValueOrDefault() / 100), 2, MidpointRounding.ToEven);
                subtotal += net;
                ledger.GeneralLedgerLines.Add(_financialService.CreateGeneralLedgerLine(DrOrCrSide.Dr, item.InventoryAccount.Id, net));
                ledger.GeneralLedgerLines.Add(_financialService.CreateGeneralLedgerLine(DrOrCrSide.Cr, clearingAccountId, net));
                line.InventoryControlJournal = _inventoryService.CreateInventoryControlJournal(line.ItemId,
                    item.PurchaseMeasurementId.GetValueOrDefault(1), DocumentTypes.PurchaseReceipt,
                    line.Quantity, null, line.Quantity * item.Cost, null);
            }
            var taxes = _financialService.GetTaxes().ToList();
            foreach (var component in taxAmounts.GroupBy(tax => tax.Key))
            {
                var tax = taxes.FirstOrDefault(value => value.Id == component.Key);
                if (tax == null || !tax.PurchasingAccountId.HasValue)
                    throw new InvalidOperationException("A selected purchase tax has no purchasing account.");
                ledger.GeneralLedgerLines.Add(_financialService.CreateGeneralLedgerLine(DrOrCrSide.Dr, tax.PurchasingAccountId.Value, component.Sum(value => value.Value)));
            }
            var vendor = _vendorRepo.Table.FirstOrDefault(value => value.Id == invoice.VendorId);
            if (vendor == null || !vendor.AccountsPayableAccountId.HasValue)
                throw new InvalidOperationException("The vendor has no accounts payable account.");
            if (invoice.ShippingHandlingCharge > 0)
                ledger.GeneralLedgerLines.Add(_financialService.CreateGeneralLedgerLine(DrOrCrSide.Dr, shippingAccountId.Value, invoice.ShippingHandlingCharge));
            ledger.GeneralLedgerLines.Add(_financialService.CreateGeneralLedgerLine(DrOrCrSide.Cr, vendor.AccountsPayableAccountId.Value, subtotal + invoice.ShippingHandlingCharge + taxAmounts.Sum(tax => tax.Value)));
            ledger.GeneralLedgerLines.Add(_financialService.CreateGeneralLedgerLine(DrOrCrSide.Dr, clearingAccountId, subtotal));
            if (!_financialService.ValidateGeneralLedgerEntry(ledger))
                throw new InvalidOperationException("The purchase invoice ledger entry is invalid.");
            invoice.PostedTaxAmount = taxAmounts.Sum(tax => tax.Value);
            return ledger;
        }

        public Contact GetContacyById(int id)
        {

            var contact = _contactRepo.GetAllIncluding(q => q.Party)
                .Where(q => q.Id == id)
                .FirstOrDefault();
            return contact;
        }

    }
}
