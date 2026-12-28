using Microsoft.AspNetCore.Mvc;
using Services.Administration;
using Services.Financial;
using Services.Purchasing;

namespace Api.Controllers
{
    [Route("api/[controller]")]
    public class PurchasingController : BaseController
    {
        private readonly IAdministrationService _adminService;
        private readonly IPurchasingService _purchasingService;
        private readonly IFinancialService _financialService;

        public PurchasingController(IAdministrationService adminService,
            IPurchasingService purchasingService,
            IFinancialService financialService)
        {
            _adminService = adminService;
            _purchasingService = purchasingService;
            _financialService = financialService;
        }

        [HttpGet]
        [Route("PurchaseOrders")]
        public IActionResult PurchaseOrders()
        {
            var purchaseOrders = _purchasingService.GetPurchaseOrders();
            IList<Dto.Purchasing.PurchaseOrder> purchaseOrdersDto = new List<Dto.Purchasing.PurchaseOrder>();

            foreach (var purchaseOrder in purchaseOrders)
            {
                var purchaseOrderDto = new Dto.Purchasing.PurchaseOrder()
                {
                    Id = purchaseOrder.Id,
                    No = purchaseOrder.No,
                    VendorId = purchaseOrder.VendorId!.Value,
                    VendorName = purchaseOrder.Vendor.Party.Name,
                    OrderDate = purchaseOrder.Date,
                    ReferenceNo = purchaseOrder.ReferenceNo,
                    StatusId = (int)purchaseOrder.Status.GetValueOrDefault()
                };

                foreach (var line in purchaseOrder.PurchaseOrderLines)
                {
                    var lineDto = new Dto.Purchasing.PurchaseOrderLine()
                    {
                        Id = line.Id,
                        ItemId = line.ItemId,
                        MeasurementId = line.MeasurementId,
                        TaxGroupId = line.TaxGroupId,
                        Quantity = line.Quantity,
                        Amount = line.Amount,
                        Discount = line.Discount,
                        RemainingQtyToInvoice = line.GetRemainingQtyToInvoice(),
                    };
                    purchaseOrderDto.PurchaseOrderLines.Add(lineDto);
                }

                purchaseOrdersDto.Add(purchaseOrderDto);
            }

            return new ObjectResult(purchaseOrdersDto);
        }

        [HttpGet]
        [Route("PurchaseOrder")]
        public IActionResult PurchaseOrder(int id)
        {
            var purchaseOrder = _purchasingService.GetPurchaseOrderById(id);

            // Bug 7 fix: guard against invalid ID
            if (purchaseOrder == null)
                return NotFound($"Purchase order with ID {id} was not found.");

            Dto.Purchasing.PurchaseOrder purchaseOrderDto;

            purchaseOrderDto = new Dto.Purchasing.PurchaseOrder()
            {
                Id = purchaseOrder.Id,
                No = purchaseOrder.No,
                VendorId = purchaseOrder.VendorId!.Value,
                VendorName = purchaseOrder.Vendor.Party.Name,
                OrderDate = purchaseOrder.Date,
                PaymentTermId = purchaseOrder.PaymentTermId,
                ReferenceNo = purchaseOrder.ReferenceNo,
                StatusId = (int)purchaseOrder.Status.GetValueOrDefault()
            };

            foreach (var item in purchaseOrder.PurchaseOrderLines)
            {
                var line = new Dto.Purchasing.PurchaseOrderLine()
                {
                    Id = item.Id,
                    ItemId = item.ItemId,
                    MeasurementId = item.MeasurementId,
                    TaxGroupId = item.TaxGroupId,
                    Quantity = item.Quantity,
                    Amount = item.Amount,
                    Discount = item.Discount,
                    RemainingQtyToInvoice = item.GetRemainingQtyToInvoice(),
                };

                purchaseOrderDto.PurchaseOrderLines.Add(line);
            }

            return new ObjectResult(purchaseOrderDto);
        }

        [HttpPost]
        [Route("savepurchaseorder")]
        public IActionResult SavePurchaseOrder([FromBody] Dto.Purchasing.PurchaseOrder purchaseOrderDto)
        {
            string[]? errors = null;

            if (!ModelState.IsValid)
            {
                // Bug 6 fix: use an index counter to avoid IndexOutOfRange across Values/Errors
                errors = new string[ModelState.ErrorCount];
                int idx = 0;
                foreach (var val in ModelState.Values)
                    foreach (var err in val.Errors)
                        if (idx < errors.Length)
                            errors[idx++] = err.ErrorMessage;

                return new BadRequestObjectResult(errors);
            }

            if (purchaseOrderDto.PurchaseOrderLines.Any(line => line.MeasurementId < 0))
                return new BadRequestObjectResult("The selected unit is invalid.");

            try
            {
                bool isNew = purchaseOrderDto.Id == 0;
                Core.Domain.Purchases.PurchaseOrderHeader? purchaseOrder = null;

                if (isNew)
                {
                    purchaseOrder = new Core.Domain.Purchases.PurchaseOrderHeader();
                }
                else
                {
                    purchaseOrder = _purchasingService.GetPurchaseOrderById(purchaseOrderDto.Id);
                }
                purchaseOrder.ReferenceNo = purchaseOrderDto.ReferenceNo;
                purchaseOrder.PaymentTermId = purchaseOrderDto.PaymentTermId;
                purchaseOrder.VendorId = purchaseOrderDto.VendorId;
                purchaseOrder.Date = purchaseOrderDto.OrderDate;

                foreach (var line in purchaseOrderDto.PurchaseOrderLines)
                {
                    if (!isNew)
                    {
                        var existingLine = line.Id > 0
                            ? purchaseOrder.PurchaseOrderLines.FirstOrDefault(existing => existing.Id == line.Id)
                            : null;
                        if (existingLine != null)
                        {
                            existingLine.Amount = line.Amount.GetValueOrDefault();
                            existingLine.Discount = line.Discount.GetValueOrDefault();
                            existingLine.Quantity = line.Quantity.GetValueOrDefault();
                            existingLine.ItemId = line.ItemId.GetValueOrDefault();
                            if (line.MeasurementId.HasValue)
                                existingLine.MeasurementId = line.MeasurementId > 0 ? line.MeasurementId : null;
                            existingLine.TaxGroupId = line.TaxGroupId;
                        }
                        else
                        {
                            var purchaseOrderLine = new Core.Domain.Purchases.PurchaseOrderLine();
                            purchaseOrderLine.Amount = line.Amount.GetValueOrDefault();
                            purchaseOrderLine.Discount = line.Discount.GetValueOrDefault();
                            purchaseOrderLine.Quantity = line.Quantity.GetValueOrDefault();
                            purchaseOrderLine.ItemId = line.ItemId.GetValueOrDefault();
                            purchaseOrderLine.MeasurementId = line.MeasurementId > 0 ? line.MeasurementId : null;
                            purchaseOrderLine.TaxGroupId = line.TaxGroupId;

                            purchaseOrder.PurchaseOrderLines.Add(purchaseOrderLine);
                        }
                    }
                    else
                    {
                        var purchaseOrderLine = new Core.Domain.Purchases.PurchaseOrderLine();
                        purchaseOrderLine.Amount = line.Amount.GetValueOrDefault();
                        purchaseOrderLine.Discount = line.Discount.GetValueOrDefault();
                        purchaseOrderLine.Quantity = line.Quantity.GetValueOrDefault();
                        purchaseOrderLine.ItemId = line.ItemId.GetValueOrDefault();
                        purchaseOrderLine.MeasurementId = line.MeasurementId > 0 ? line.MeasurementId : null;
                        purchaseOrderLine.TaxGroupId = line.TaxGroupId;

                        purchaseOrder.PurchaseOrderLines.Add(purchaseOrderLine);
                    }
                }

                if (isNew)
                {
                    _purchasingService.AddPurchaseOrder(purchaseOrder, true);
                }
                else
                {
                    var deleted = (from line in purchaseOrder.PurchaseOrderLines
                                   where !purchaseOrderDto.PurchaseOrderLines.Any(x => x.Id == line.Id)
                                   select line).ToList();

                    foreach (var line in deleted)
                    {
                        if (line.PurchaseInvoiceLines.Count() > 0)
                            throw new Exception("The line cannot be deleted. An invoice line is created from the item.");
                    }

                    foreach (var line in deleted)
                    {
                        purchaseOrder.PurchaseOrderLines.Remove(line);
                    }

                    _purchasingService.UpdatePurchaseOrder(purchaseOrder);
                }

                return new OkObjectResult(Ok());
            }
            catch (Exception ex)
            {
                errors = new string[1] { ex.InnerException != null ? ex.InnerException.Message : ex.Message };
                return new BadRequestObjectResult(errors);
            }
        }

        [HttpGet]
        [Route("PurchaseInvoices")]
        public IActionResult PurchaseInvoices()
        {
            var purchaseInvoices = _purchasingService.GetPurchaseInvoices();
            IList<Dto.Purchasing.PurchaseInvoice> purchaseInvoicesDto = new List<Dto.Purchasing.PurchaseInvoice>();

            foreach (var purchaseInvoice in purchaseInvoices)
            {
                // Bug 2 fix: derive PO info from the line's linked PO line instead of the
                // unloaded PurchaseOrders navigation collection (mirrors the single-item endpoint)
                int? poHeaderId = null;
                string? poNumber = null;
                var firstLine = purchaseInvoice.PurchaseInvoiceLines.FirstOrDefault(line => line.PurchaseOrderLineId.HasValue);
                if (firstLine?.PurchaseOrderLineId is int orderLineId)
                {
                    var poLine = _purchasingService.GetPurchaseOrderLineById(orderLineId);
                    poHeaderId = poLine?.PurhcaseOrderHeader?.Id;
                    poNumber   = poLine?.PurhcaseOrderHeader?.No;
                }

                var purchaseInvoiceDto = new Dto.Purchasing.PurchaseInvoice()
                {
                    Id = purchaseInvoice.Id,
                    No = purchaseInvoice.No,
                    VendorId = purchaseInvoice.VendorId!.Value,
                    VendorName = purchaseInvoice.Vendor.Party.Name,
                    InvoiceDate = purchaseInvoice.Date,
                    AmountPaid = purchaseInvoice.AmountPaid(),
                    Shipping = purchaseInvoice.ShippingHandlingCharge,
                    IsPaid = purchaseInvoice.IsPaid(),
                    Posted = purchaseInvoice.GeneralLedgerHeaderId.HasValue,
                    VendorInvoiceNo = purchaseInvoice.VendorInvoiceNo,
                    ReferenceNo = purchaseInvoice.ReferenceNo,
                    PurchaseOrderNumber = poNumber,
                    PurchaseOrderHeaderId = poHeaderId
                };

                foreach (var line in purchaseInvoice.PurchaseInvoiceLines)
                {
                    var lineDto = new Dto.Purchasing.PurchaseInvoiceLine()
                    {
                        PurchaseOrderLineId = line.PurchaseOrderLineId,
                        MeasurementId = line.PurchaseOrderLineId.HasValue
                            ? _purchasingService.GetPurchaseOrderLineById(line.PurchaseOrderLineId.Value)?.MeasurementId : null,
                        ItemId = line.ItemId,
                        TaxGroupId = line.TaxGroupId,
                        Quantity = line.Quantity,
                        Amount = line.Amount,
                        Discount = line.Discount
                    };
                    purchaseInvoiceDto.PurchaseInvoiceLines.Add(lineDto);
                }

                SetPurchaseInvoiceTotals(purchaseInvoice, purchaseInvoiceDto);
                purchaseInvoicesDto.Add(purchaseInvoiceDto);
            }

            return new ObjectResult(purchaseInvoicesDto);
        }

        [HttpGet]
        [Route("PurchaseInvoice")]
        public IActionResult PurchaseInvoice(int id)
        {
            var purchaseInvoice = _purchasingService.GetPurchaseInvoiceById(id);

            // Bug 7 fix: guard against invalid ID
            if (purchaseInvoice == null)
                return NotFound($"Purchase invoice with ID {id} was not found.");

            // Derive PO info from the invoice line's linked PO line
            int? poHeaderId = null;
            string? poNumber = null;
            var firstLine = purchaseInvoice.PurchaseInvoiceLines.FirstOrDefault(line => line.PurchaseOrderLineId.HasValue);
            if (firstLine?.PurchaseOrderLineId is int orderLineId)
            {
                var poLine = _purchasingService.GetPurchaseOrderLineById(orderLineId);
                poHeaderId = poLine?.PurhcaseOrderHeader?.Id;
                poNumber   = poLine?.PurhcaseOrderHeader?.No;
            }

            var purchaseInvoiceDto = new Dto.Purchasing.PurchaseInvoice()
            {
                Id = purchaseInvoice.Id,
                VendorId = purchaseInvoice.VendorId!.Value,
                VendorName = purchaseInvoice.Vendor.Party.Name,
                InvoiceDate = purchaseInvoice.Date,
                AmountPaid = purchaseInvoice.AmountPaid(),
                Shipping = purchaseInvoice.ShippingHandlingCharge,
                IsPaid = purchaseInvoice.IsPaid(),
                Posted = purchaseInvoice.GeneralLedgerHeaderId.HasValue,
                ReferenceNo = purchaseInvoice.ReferenceNo,
                PurchaseOrderNumber = poNumber,
                PurchaseOrderHeaderId = poHeaderId,
                FromPurchaseOrderId = poHeaderId
            };

            foreach (var item in purchaseInvoice.PurchaseInvoiceLines)
            {
                var line = new Dto.Purchasing.PurchaseInvoiceLine()
                {
                    Id = item.Id,
                    PurchaseOrderLineId = item.PurchaseOrderLineId,
                    MeasurementId = item.PurchaseOrderLineId.HasValue
                        ? _purchasingService.GetPurchaseOrderLineById(item.PurchaseOrderLineId.Value)?.MeasurementId : null,
                    ItemId = item.ItemId,
                    TaxGroupId = item.TaxGroupId,
                    Quantity = item.Quantity,
                    Amount = item.Amount,
                    Discount = item.Discount
                };

                purchaseInvoiceDto.PurchaseInvoiceLines.Add(line);
            }

            SetPurchaseInvoiceTotals(purchaseInvoice, purchaseInvoiceDto);
            if (!purchaseInvoiceDto.Posted && purchaseInvoiceDto.PurchaseInvoiceLines.Count >= 1)
            {
                purchaseInvoiceDto.ReadyForPosting = true;
            }

            return new ObjectResult(purchaseInvoiceDto);
        }

        private void SetPurchaseInvoiceTotals(Core.Domain.Purchases.PurchaseInvoiceHeader invoice, Dto.Purchasing.PurchaseInvoice dto)
        {
            if (invoice.GeneralLedgerHeaderId.HasValue)
            {
                var accountId = invoice.Vendor?.AccountsPayableAccountId;
                var lines = invoice.GeneralLedgerHeader?.GeneralLedgerLines
                    .Where(line => line.AccountId == accountId && line.DrCr == Core.Domain.DrOrCrSide.Cr).ToList();
                if (lines == null || lines.Count == 0)
                    throw new InvalidOperationException("The posted invoice's accounts payable amount is unavailable.");
                dto.PostedAmount = lines.Sum(line => line.Amount);
                dto.TaxAmount = invoice.PostedTaxAmount;
            }
            else if (invoice.PurchaseInvoiceLines.Any(line => line.TaxGroupId.GetValueOrDefault() > 0))
            {
                dto.TaxAmount = _purchasingService.CalculatePurchaseInvoiceTaxes(invoice.PurchaseInvoiceLines).Sum(tax => tax.Value);
            }
            if (!invoice.GeneralLedgerHeaderId.HasValue && invoice.ShippingHandlingCharge > 0)
                dto.TaxAmount += _purchasingService.CalculatePurchaseInvoiceShippingTaxes(invoice.PurchaseInvoiceLines, invoice.ShippingHandlingCharge).Sum(tax => tax.Value);
            dto.IsPaid = dto.AmountPaid >= dto.Amount && dto.Amount > 0;
        }

        [HttpPost("CalculatePurchaseInvoiceTax")]
        public IActionResult CalculatePurchaseInvoiceTax([FromBody] Dto.Purchasing.PurchaseInvoice invoice)
        {
            if (invoice == null)
                return BadRequest("An invoice is required.");
            try
            {
                var lines = invoice.PurchaseInvoiceLines.Select(line => new Core.Domain.Purchases.PurchaseInvoiceLine
                {
                    TaxGroupId = line.TaxGroupId,
                    ItemId = line.ItemId.GetValueOrDefault(),
                    Quantity = line.Quantity.GetValueOrDefault(),
                    Amount = line.Amount.GetValueOrDefault(),
                    Discount = line.Discount.GetValueOrDefault()
                }).ToList();
                var lineTax = _purchasingService.CalculatePurchaseInvoiceTaxes(lines).Sum(tax => tax.Value);
                var shippingTax = _purchasingService.CalculatePurchaseInvoiceShippingTaxes(lines, invoice.Shipping).Sum(tax => tax.Value);
                return Ok(new { Amount = lineTax + shippingTax });
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(ex.Message);
            }
        }

        [HttpPost]
        [Route("PostPurchaseInvoice")]
        public IActionResult PostPurchaseInvoice([FromBody] Dto.Purchasing.PurchaseInvoice purchaseInvoiceDto)
        {
            string[]? errors = null;

            try
            {
                if (!ModelState.IsValid)
                {
                    // Bug 6 fix: use an index counter to avoid IndexOutOfRange across Values/Errors
                    errors = new string[ModelState.ErrorCount];
                    int idx = 0;
                    foreach (var val in ModelState.Values)
                        foreach (var err in val.Errors)
                            if (idx < errors.Length)
                                errors[idx++] = err.ErrorMessage;

                    return new BadRequestObjectResult(errors);
                }

                _purchasingService.PostPurchaseInvoice(purchaseInvoiceDto.Id);

                return new ObjectResult(Ok());
            }
            catch (Exception ex)
            {
                errors = new string[1] { ex.InnerException != null ? ex.InnerException.Message : ex.Message };
                return new BadRequestObjectResult(errors);
            }
        }

        [HttpPost]
        [Route("SavePurchaseInvoice")]
        public IActionResult SavePurchaseInvoice([FromBody] Dto.Purchasing.PurchaseInvoice purchaseInvoiceDto)
        {
            string[]? errors = null;

            try
            {
                if (!ModelState.IsValid)
                {
                    // Bug 6 fix: use an index counter to avoid IndexOutOfRange across Values/Errors
                    errors = new string[ModelState.ErrorCount];
                    int idx = 0;
                    foreach (var val in ModelState.Values)
                        foreach (var err in val.Errors)
                            if (idx < errors.Length)
                                errors[idx++] = err.ErrorMessage;

                    return new BadRequestObjectResult(errors);
                }

                bool isNew = purchaseInvoiceDto.Id == 0;
                Core.Domain.Purchases.PurchaseInvoiceHeader? purchaseInvoice = null;
                Core.Domain.Purchases.PurchaseOrderHeader? purchaseOrder = null;

                if (!purchaseInvoiceDto.FromPurchaseOrderId.HasValue)
                    return BadRequest("A purchase order must be selected.");

                purchaseOrder = _purchasingService.GetPurchaseOrderById(purchaseInvoiceDto.FromPurchaseOrderId.Value);
                if (purchaseOrder == null || purchaseOrder.VendorId != purchaseInvoiceDto.VendorId)
                    return BadRequest("The selected purchase order does not belong to this vendor.");

                if (!isNew)
                {
                    purchaseInvoice = _purchasingService.GetPurchaseInvoiceById(purchaseInvoiceDto.Id);
                    if (purchaseInvoice == null)
                        return NotFound("Purchase invoice not found.");
                    if (purchaseInvoice.GeneralLedgerHeaderId.HasValue)
                        return BadRequest("Invoice is already posted. Update is not allowed.");
                    if (purchaseInvoice.VendorId != purchaseInvoiceDto.VendorId ||
                        purchaseInvoice.PurchaseInvoiceLines.Any(line =>
                            !line.PurchaseOrderLineId.HasValue ||
                            !purchaseOrder.PurchaseOrderLines.Any(orderLine => orderLine.Id == line.PurchaseOrderLineId)))
                        return BadRequest("The invoice must remain linked to its original purchase order and vendor.");
                }

                if (!purchaseInvoiceDto.PurchaseInvoiceLines.Any() ||
                    purchaseInvoiceDto.PurchaseInvoiceLines.Any(line => !line.PurchaseOrderLineId.HasValue) ||
                    purchaseInvoiceDto.PurchaseInvoiceLines.GroupBy(line => line.PurchaseOrderLineId).Any(group => group.Count() > 1))
                    return BadRequest("Each invoice line must reference a different purchase order line.");
                if (purchaseInvoiceDto.Shipping < 0 || decimal.Round(purchaseInvoiceDto.Shipping, 2) != purchaseInvoiceDto.Shipping)
                    return BadRequest("Shipping must be a non-negative amount with at most two decimal places.");
                if (purchaseInvoiceDto.Shipping > 0 &&
                    purchaseInvoiceDto.PurchaseInvoiceLines.Select(line => line.TaxGroupId.GetValueOrDefault()).Distinct().Count() > 1)
                    return BadRequest("Select one invoice tax before adding shipping to an invoice with mixed line taxes.");

                foreach (var line in purchaseInvoiceDto.PurchaseInvoiceLines)
                {
                    if (line.Discount.GetValueOrDefault() < 0 || line.Discount.GetValueOrDefault() > 100)
                        return BadRequest("Invoice discounts must be between 0 and 100 percent.");
                    var orderLine = purchaseOrder.PurchaseOrderLines.FirstOrDefault(source => source.Id == line.PurchaseOrderLineId);
                    var existingLine = isNew ? null : purchaseInvoice!.PurchaseInvoiceLines.FirstOrDefault(source => source.Id == line.Id);
                    if ((!isNew && line.Id != 0 && existingLine == null) ||
                        (existingLine != null && existingLine.PurchaseOrderLineId != line.PurchaseOrderLineId) ||
                        orderLine == null || line.ItemId != orderLine.ItemId || line.Amount != orderLine.Amount)
                        return BadRequest("Invoice items and unit prices must match their purchase order lines.");

                    var previousQuantity = existingLine == null ? 0m : existingLine.Quantity;
                    if (!line.Quantity.HasValue || line.Quantity <= 0 ||
                        line.Quantity > orderLine.GetRemainingQtyToInvoice() + previousQuantity)
                        return BadRequest("Invoice quantity must be positive and cannot exceed the remaining order quantity.");
                }

                if (isNew)
                {
                    purchaseInvoice = new Core.Domain.Purchases.PurchaseInvoiceHeader();
                    purchaseInvoice.VendorId = purchaseInvoiceDto.VendorId;
                    purchaseInvoice.Date = purchaseInvoiceDto.InvoiceDate;
                    purchaseInvoice.VendorInvoiceNo = purchaseInvoice.VendorId.GetValueOrDefault().ToString();
                    purchaseInvoice.ReferenceNo = purchaseInvoiceDto.ReferenceNo;
                    purchaseInvoice.PaymentTermId = purchaseInvoiceDto.PaymentTermId;
                    purchaseInvoice.ShippingHandlingCharge = purchaseInvoiceDto.Shipping;

                    foreach (var line in purchaseInvoiceDto.PurchaseInvoiceLines)
                    {
                        var purchaseInvoiceLine = new Core.Domain.Purchases.PurchaseInvoiceLine();
                        purchaseInvoice.PurchaseInvoiceLines.Add(purchaseInvoiceLine);
                        purchaseInvoiceLine.Amount = line.Amount.GetValueOrDefault();
                        purchaseInvoiceLine.Discount = line.Discount.GetValueOrDefault();
                        purchaseInvoiceLine.Quantity = line.Quantity.GetValueOrDefault();
                        purchaseInvoiceLine.ItemId = line.ItemId.GetValueOrDefault();
                        purchaseInvoiceLine.TaxGroupId = line.TaxGroupId > 0 ? line.TaxGroupId : null;
                        purchaseInvoiceLine.PurchaseOrderLineId = line.PurchaseOrderLineId;
                    }
                }
                else
                {
                    purchaseInvoice!.Date = purchaseInvoiceDto.InvoiceDate;
                    purchaseInvoice.VendorInvoiceNo = purchaseInvoice.VendorId.GetValueOrDefault().ToString();
                    purchaseInvoice.ReferenceNo = purchaseInvoiceDto.ReferenceNo;
                    purchaseInvoice.PaymentTermId = purchaseInvoiceDto.PaymentTermId;
                    purchaseInvoice.ShippingHandlingCharge = purchaseInvoiceDto.Shipping;
                    purchaseInvoice.VendorId = purchaseInvoiceDto.VendorId;

                    foreach (var line in purchaseInvoiceDto.PurchaseInvoiceLines)
                    {
                        var existingLine = purchaseInvoice.PurchaseInvoiceLines
                            .FirstOrDefault(l => l.Id == line.Id);

                        if (existingLine != null)
                        {
                            existingLine.Amount = line.Amount.GetValueOrDefault();
                            existingLine.Discount = line.Discount.GetValueOrDefault();
                            existingLine.Quantity = line.Quantity.GetValueOrDefault();
                            existingLine.ItemId = line.ItemId.GetValueOrDefault();
                            existingLine.TaxGroupId = line.TaxGroupId > 0 ? line.TaxGroupId : null;
                        }
                        else
                        {
                            purchaseInvoice.PurchaseInvoiceLines.Add(new Core.Domain.Purchases.PurchaseInvoiceLine
                            {
                                PurchaseOrderLineId = line.PurchaseOrderLineId,
                                Amount = line.Amount.GetValueOrDefault(),
                                Discount = line.Discount.GetValueOrDefault(),
                                Quantity = line.Quantity.GetValueOrDefault(),
                                ItemId = line.ItemId.GetValueOrDefault(),
                                TaxGroupId = line.TaxGroupId > 0 ? line.TaxGroupId : null
                            });
                        }
                    }
                }

                if (!isNew)
                {
                    var deleted = (from line in purchaseInvoice.PurchaseInvoiceLines
                                   where line.Id != 0 && !purchaseInvoiceDto.PurchaseInvoiceLines.Any(x => x.Id == line.Id)
                                   select line).ToList();

                    foreach (var line in deleted)
                    {
                        purchaseInvoice.PurchaseInvoiceLines.Remove(line);
                    }
                }

                _purchasingService.SavePurchaseInvoice(purchaseInvoice, purchaseOrder);

                return new ObjectResult(Ok());
            }
            catch (Exception ex)
            {
                errors = new string[1] { ex.InnerException != null ? ex.InnerException.Message : ex.Message };
                return new BadRequestObjectResult(errors);
            }
        }

        [HttpPost]
        [Route("SaveVendor")]
        public IActionResult SaveVendor([FromBody] Dto.Purchasing.Vendor vendorDto)
        {
            string[]? errors = null;

            try
            {
                if (!ModelState.IsValid)
                {
                    errors = new string[ModelState.ErrorCount];
                    int idx = 0;
                    foreach (var val in ModelState.Values)
                        foreach (var err in val.Errors)
                            if (idx < errors.Length)
                                errors[idx++] = err.ErrorMessage;

                    return new BadRequestObjectResult(errors);
                }

                bool isNew = vendorDto.Id == 0;
                Core.Domain.Purchases.Vendor vendor;

                if (isNew)
                {
                    vendor = new Core.Domain.Purchases.Vendor();
                }
                else
                {
                    vendor = _purchasingService.GetVendorById(vendorDto.Id);
                }

                if (vendor.Party == null) vendor.Party = new Core.Domain.Party();

                vendor.VendorType = vendorDto.VendorType;
                vendor.Party.PartyType = Core.Domain.PartyTypes.Vendor;
                vendor.Party.Name = vendorDto.Name;
                vendor.Party.Phone = vendorDto.Phone;
                vendor.Party.Email = vendorDto.Email;
                vendor.Party.Website = vendorDto.Website;

                vendor.AccountsPayableAccountId = vendorDto.AccountsPayableAccountId == 0 ? (int?)null : vendorDto.AccountsPayableAccountId;
                vendor.PurchaseAccountId = vendorDto.PurchaseAccountId == 0 ? (int?)null : vendorDto.PurchaseAccountId;
                vendor.PurchaseDiscountAccountId = vendorDto.PurchaseDiscountAccountId == 0 ? (int?)null : vendorDto.PurchaseDiscountAccountId;
                vendor.PaymentTermId = vendorDto.PaymentTermId == 0 ? (int?)null : vendorDto.PaymentTermId;
                vendor.PaymentMethod = vendorDto.PaymentMethod == 0 ? (int?)null : vendorDto.PaymentMethod;

                vendor.DiscountPercentage = vendorDto.DiscountPercentage;
                vendor.Street1 = vendorDto.Street1;
                vendor.Street2 = vendorDto.Street2;
                vendor.City = vendorDto.City;
                vendor.Province = vendorDto.Province;
                vendor.PostalCode = vendorDto.PostalCode;
                vendor.Country = vendorDto.Country;

                if (vendorDto.PrimaryContact != null)
                {
                    if (vendor.PrimaryContact == null) vendor.PrimaryContact = new Core.Domain.Contact();
                    if (vendor.PrimaryContact.Party == null) vendor.PrimaryContact.Party = new Core.Domain.Party();

                    vendor.PrimaryContact.FirstName = vendorDto.PrimaryContact.FirstName;
                    vendor.PrimaryContact.LastName = vendorDto.PrimaryContact.LastName;
                    vendor.PrimaryContact.Party.PartyType = Core.Domain.PartyTypes.Contact;

                    if (vendorDto.PrimaryContact.Party != null)
                    {
                        vendor.PrimaryContact.Party.Email = vendorDto.PrimaryContact.Party.Email;
                        vendor.PrimaryContact.Party.Phone = vendorDto.PrimaryContact.Party.Phone;
                        vendor.PrimaryContact.Party.Website = vendorDto.PrimaryContact.Party.Website;
                        vendor.PrimaryContact.Party.Name = vendorDto.PrimaryContact.Party.Name;
                    }
                }

                if (isNew)
                {
                    _purchasingService.AddVendor(vendor);
                }
                else
                {
                    _purchasingService.UpdateVendor(vendor);
                }

                return Ok();
            }
            catch (Exception ex)
            {
                errors = new string[1] { ex.InnerException != null ? ex.InnerException.Message : ex.Message };
                return new BadRequestObjectResult(errors);
            }
        }

        [HttpGet]
        [Route("Vendors")]
        public IActionResult Vendors()
        {
            IList<Dto.Purchasing.Vendor> vendorsDto = new List<Dto.Purchasing.Vendor>();
            try
            {
                var vendors = _purchasingService.GetVendors();
                foreach (var vendor in vendors)
                {
                    var vendorDto = new Dto.Purchasing.Vendor()
                    {
                        Id = vendor.Id,
                        No = vendor.No,
                        VendorType = vendor.VendorType,
                        Name = vendor.Party?.Name,
                        Email = vendor.Party?.Email,
                        Phone = vendor.Party?.Phone,
                        Website = vendor.Party?.Website,
                        Balance = _purchasingService.GetVendorBalance(vendor),
                        PaymentTermId = vendor.PaymentTermId,
                        PaymentMethod = vendor.PaymentMethod,
                        DiscountPercentage = vendor.DiscountPercentage,
                        Street1 = vendor.Street1,
                        Street2 = vendor.Street2,
                        City = vendor.City,
                        Province = vendor.Province,
                        PostalCode = vendor.PostalCode,
                        Country = vendor.Country,
                        Contact = vendor.PrimaryContact != null ? $"{vendor.PrimaryContact.FirstName} {vendor.PrimaryContact.LastName}".Trim() : string.Empty,
                        TaxGroup = vendor.TaxGroup == null ? string.Empty : vendor.TaxGroup.Description,
                    };

                    vendorsDto.Add(vendorDto);
                }

                return new ObjectResult(vendorsDto);
            }
            catch (Exception ex)
            {
                return new ObjectResult(ex);
            }
        }

        [HttpGet]
        [Route("Vendor")]
        public IActionResult Vendor(int id)
        {
            try
            {
                var vendor = _purchasingService.GetVendorById(id);

                var vendorDto = new Dto.Purchasing.Vendor()
                {
                    Id = vendor.Id,
                    No = vendor.No,
                    VendorType = vendor.VendorType,
                    Name = vendor.Party?.Name,
                    Email = vendor.Party?.Email,
                    Phone = vendor.Party?.Phone,
                    Website = vendor.Party?.Website,
                    AccountsPayableAccountId = vendor.AccountsPayableAccountId.GetValueOrDefault(),
                    PurchaseAccountId = vendor.PurchaseAccountId.GetValueOrDefault(),
                    PurchaseDiscountAccountId = vendor.PurchaseDiscountAccountId.GetValueOrDefault(),
                    TaxGroupId = vendor.TaxGroupId.GetValueOrDefault(),
                    PaymentTermId = vendor.PaymentTermId.GetValueOrDefault(),
                    PaymentMethod = vendor.PaymentMethod.GetValueOrDefault(),
                    DiscountPercentage = vendor.DiscountPercentage,
                    Street1 = vendor.Street1,
                    Street2 = vendor.Street2,
                    City = vendor.City,
                    Province = vendor.Province,
                    PostalCode = vendor.PostalCode,
                    Country = vendor.Country,
                };

                if (vendor.PrimaryContact != null)
                {
                    if (vendorDto.PrimaryContact == null)
                    {
                        var contactProp = vendorDto.GetType().GetProperty("PrimaryContact");
                        if (contactProp != null)
                        {
                            var contactInstance = Activator.CreateInstance(contactProp.PropertyType);
                            contactProp.SetValue(vendorDto, contactInstance);
                        }
                    }

                    if (vendorDto.PrimaryContact != null)
                    {
                        vendorDto.PrimaryContact.FirstName = vendor.PrimaryContact.FirstName;
                        vendorDto.PrimaryContact.LastName = vendor.PrimaryContact.LastName;

                        if (vendor.PrimaryContact.Party != null)
                        {
                            if (vendorDto.PrimaryContact.Party == null)
                            {
                                var partyProp = vendorDto.PrimaryContact.GetType().GetProperty("Party");
                                if (partyProp != null)
                                {
                                    var partyInstance = Activator.CreateInstance(partyProp.PropertyType);
                                    partyProp.SetValue(vendorDto.PrimaryContact, partyInstance);
                                }
                            }

                            if (vendorDto.PrimaryContact.Party != null)
                            {
                                vendorDto.PrimaryContact.Party.Email = vendor.PrimaryContact.Party.Email;
                                vendorDto.PrimaryContact.Party.Phone = vendor.PrimaryContact.Party.Phone;
                                vendorDto.PrimaryContact.Party.Website = vendor.PrimaryContact.Party.Website;
                                vendorDto.PrimaryContact.Party.Name = vendor.PrimaryContact.Party.Name;
                            }
                        }
                    }
                }

                return new ObjectResult(vendorDto);
            }
            catch (Exception ex)
            {
                return new BadRequestObjectResult(ex);
            }
        }

        [HttpPost]
        [Route("SavePayment")]
        public IActionResult SavePayment([FromBody] dynamic paymentDto)
        {
            string[]? errors = null;

            try
            {
                if (!ModelState.IsValid)
                {
                    errors = new string[ModelState.ErrorCount];
                    foreach (var val in ModelState.Values)
                        for (int i = 0; i < ModelState.ErrorCount; i++)
                            errors[i] = val.Errors[i].ErrorMessage;

                    return new BadRequestObjectResult(errors);
                }

                var bank = _financialService.GetCashAndBanks().Where(id => id.Id == (int)paymentDto.AccountId).FirstOrDefault();
                if (bank == null || !bank.AccountId.HasValue || bank.AccountId.Value <= 0)
                    return new BadRequestObjectResult("The selected bank does not have a general ledger account.");

                _purchasingService.SavePayment(
                    (int)paymentDto.InvoiceId,
                    (int)paymentDto.VendorId,
                    bank.AccountId.Value,
                    (decimal)paymentDto.AmountToPay,
                    (DateTime)paymentDto.Date);

                return new ObjectResult(Ok());
            }
            catch (Exception ex)
            {
                errors = new string[1] { ex.InnerException != null ? ex.InnerException.Message : ex.Message };
                return new BadRequestObjectResult(errors);
            }
        }
    }
}
