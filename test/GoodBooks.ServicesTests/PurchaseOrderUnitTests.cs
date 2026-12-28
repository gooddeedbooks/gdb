using Api.Controllers;
using Core.Domain;
using Core.Domain.Financials;
using Core.Domain.Purchases;
using Microsoft.AspNetCore.Mvc;
using Moq;
using Services.Administration;
using Services.Financial;
using Services.Purchasing;
using OrderDto = global::Dto.Purchasing.PurchaseOrder;
using LineDto = global::Dto.Purchasing.PurchaseOrderLine;
using InvoiceDto = global::Dto.Purchasing.PurchaseInvoice;
using InvoiceLineDto = global::Dto.Purchasing.PurchaseInvoiceLine;

namespace GoodBooks.ServicesTests
{
    public class PurchaseOrderUnitTests
    {
        private readonly Mock<IPurchasingService> purchasing = new Mock<IPurchasingService>();

        [Fact]
        public void SaveAndLoadPurchaseOrder_NewOrder_RetainsSelectedUnit()
        {
            PurchaseOrderHeader? saved = null;
            purchasing.Setup(service => service.AddPurchaseOrder(It.IsAny<PurchaseOrderHeader>(), true))
                .Callback<PurchaseOrderHeader, bool>((order, _) => saved = order);
            var controller = Controller();
            var input = new OrderDto { VendorId = 1 };
            input.PurchaseOrderLines.Add(new LineDto { ItemId = 2, MeasurementId = 7 });

            var result = controller.SavePurchaseOrder(input);

            Assert.IsType<OkObjectResult>(result);
            Assert.NotNull(saved);
            Assert.Equal(7, Assert.Single(saved.PurchaseOrderLines).MeasurementId);
            saved.No = "1";
            saved.Vendor = new Vendor { Party = new Party { Name = "Vendor" } };
            purchasing.Setup(service => service.GetPurchaseOrderById(1)).Returns(saved);
            var response = Assert.IsType<ObjectResult>(controller.PurchaseOrder(1));
            var loaded = Assert.IsType<OrderDto>(response.Value);
            Assert.Equal("1", loaded.No);
            Assert.Equal(7, Assert.Single(loaded.PurchaseOrderLines).MeasurementId);
        }

        [Fact]
        public void SavePurchaseOrder_ExistingAndNewLines_RetainsTheirUnits()
        {
            var order = ExistingOrder();
            purchasing.Setup(service => service.GetPurchaseOrderById(1)).Returns(order);
            var input = new OrderDto { Id = 1, VendorId = 1 };
            input.PurchaseOrderLines.Add(new LineDto { Id = 3, ItemId = 2, MeasurementId = 8 });
            input.PurchaseOrderLines.Add(new LineDto { ItemId = 4, MeasurementId = 9 });
            input.PurchaseOrderLines.Add(new LineDto { ItemId = 5, MeasurementId = 10 });

            var result = Controller().SavePurchaseOrder(input);

            Assert.IsType<OkObjectResult>(result);
            Assert.Equal(8, order.PurchaseOrderLines.Single(line => line.Id == 3).MeasurementId);
            Assert.Equal(9, order.PurchaseOrderLines.Single(line => line.ItemId == 4).MeasurementId);
            Assert.Equal(10, order.PurchaseOrderLines.Single(line => line.ItemId == 5).MeasurementId);
            purchasing.Verify(service => service.UpdatePurchaseOrder(order), Times.Once);
        }

        [Theory]
        [InlineData(null, 7)]
        [InlineData(0, null)]
        public void SavePurchaseOrder_OmittedOrClearedUnit_PreservesOrClearsExistingUnit(int? requested, int? expected)
        {
            var order = ExistingOrder();
            purchasing.Setup(service => service.GetPurchaseOrderById(1)).Returns(order);
            var input = new OrderDto { Id = 1, VendorId = 1 };
            input.PurchaseOrderLines.Add(new LineDto { Id = 3, ItemId = 2, MeasurementId = requested });

            Assert.IsType<OkObjectResult>(Controller().SavePurchaseOrder(input));

            Assert.Equal(expected, Assert.Single(order.PurchaseOrderLines).MeasurementId);
        }

        [Fact]
        public void SavePurchaseOrder_NegativeUnit_ReturnsBadRequest()
        {
            var input = new OrderDto { VendorId = 1 };
            input.PurchaseOrderLines.Add(new LineDto { ItemId = 2, MeasurementId = -1 });

            Assert.IsType<BadRequestObjectResult>(Controller().SavePurchaseOrder(input));
            purchasing.Verify(service => service.AddPurchaseOrder(It.IsAny<PurchaseOrderHeader>(), It.IsAny<bool>()), Times.Never);
        }

        [Fact]
        public void SavePurchaseInvoice_PartialQuantity_LinksOriginalOrderLine()
        {
            var order = InvoiceOrder();
            purchasing.Setup(service => service.GetPurchaseOrderById(2)).Returns(order);
            PurchaseInvoiceHeader? saved = null;
            purchasing.Setup(service => service.SavePurchaseInvoice(It.IsAny<PurchaseInvoiceHeader>(), order))
                .Callback<PurchaseInvoiceHeader, PurchaseOrderHeader>((invoice, _) => saved = invoice);
            var invoice = Invoice(3, 384);

            var result = Controller().SavePurchaseInvoice(invoice);

            Assert.IsType<ObjectResult>(result);
            Assert.NotNull(saved);
            var line = Assert.Single(saved.PurchaseInvoiceLines);
            Assert.Equal(11, line.PurchaseOrderLineId);
            Assert.Equal(3m, line.Quantity);
            Assert.Equal(384m, line.Amount);
            Assert.Single(order.PurchaseOrderLines);
        }

        [Fact]
        public void SaveAndLoadPurchaseInvoice_Shipping_PersistsAndContributesToTotal()
        {
            var order = InvoiceOrder();
            purchasing.Setup(service => service.GetPurchaseOrderById(2)).Returns(order);
            PurchaseInvoiceHeader? saved = null;
            purchasing.Setup(service => service.SavePurchaseInvoice(It.IsAny<PurchaseInvoiceHeader>(), order))
                .Callback<PurchaseInvoiceHeader, PurchaseOrderHeader>((invoice, _) => saved = invoice);
            var input = Invoice(3, 384);
            input.Shipping = 25m;
            Assert.IsType<ObjectResult>(Controller().SavePurchaseInvoice(input));
            Assert.NotNull(saved);
            Assert.Equal(25m, saved.ShippingHandlingCharge);
            saved.Vendor = new Vendor { Party = new Party { Name = "Vendor" } };
            purchasing.Setup(service => service.GetPurchaseInvoiceById(4)).Returns(saved);
            purchasing.Setup(service => service.CalculatePurchaseInvoiceShippingTaxes(It.IsAny<IEnumerable<PurchaseInvoiceLine>>(), 25m))
                .Returns(new List<KeyValuePair<int, decimal>>());

            var response = Assert.IsType<ObjectResult>(Controller().PurchaseInvoice(4));
            var loaded = Assert.IsType<InvoiceDto>(response.Value);
            Assert.Equal(25m, loaded.Shipping);
            Assert.Equal(1177m, loaded.Amount);
        }

        [Theory]
        [InlineData(-1)]
        [InlineData(0.001)]
        public void SavePurchaseInvoice_InvalidShipping_ReturnsBadRequest(decimal shipping)
        {
            purchasing.Setup(service => service.GetPurchaseOrderById(2)).Returns(InvoiceOrder());
            var invoice = Invoice(3, 384);
            invoice.Shipping = shipping;

            Assert.IsType<BadRequestObjectResult>(Controller().SavePurchaseInvoice(invoice));
            purchasing.Verify(service => service.SavePurchaseInvoice(It.IsAny<PurchaseInvoiceHeader>(), It.IsAny<PurchaseOrderHeader>()), Times.Never);
        }

        [Theory]
        [InlineData(9, 384)]
        [InlineData(0, 384)]
        [InlineData(3, 48)]
        public void SavePurchaseInvoice_InvalidQuantityOrPrice_ReturnsBadRequest(decimal quantity, decimal price)
        {
            purchasing.Setup(service => service.GetPurchaseOrderById(2)).Returns(InvoiceOrder());

            Assert.IsType<BadRequestObjectResult>(Controller().SavePurchaseInvoice(Invoice(quantity, price)));
            purchasing.Verify(service => service.SavePurchaseInvoice(It.IsAny<PurchaseInvoiceHeader>(), It.IsAny<PurchaseOrderHeader>()), Times.Never);
        }

        [Fact]
        public void SavePurchaseInvoice_QuantityExceedsRemaining_ReturnsBadRequest()
        {
            var order = InvoiceOrder();
            Assert.Single(order.PurchaseOrderLines).PurchaseInvoiceLines.Add(new PurchaseInvoiceLine { Quantity = 6 });
            purchasing.Setup(service => service.GetPurchaseOrderById(2)).Returns(order);

            Assert.IsType<BadRequestObjectResult>(Controller().SavePurchaseInvoice(Invoice(3, 384)));
        }

        [Fact]
        public void SavePurchaseInvoice_ExistingInvoice_CanAddAnotherOrderLine()
        {
            var order = InvoiceOrder();
            order.PurchaseOrderLines.Add(new PurchaseOrderLine { Id = 12, ItemId = 5, Quantity = 2, Amount = 50 });
            var existing = new PurchaseInvoiceHeader { Id = 4, VendorId = 1 };
            existing.PurchaseInvoiceLines.Add(new PurchaseInvoiceLine { Id = 20, PurchaseOrderLineId = 11, ItemId = 4, Quantity = 3, Amount = 384 });
            Assert.Single(order.PurchaseOrderLines, line => line.Id == 11).PurchaseInvoiceLines.Add(existing.PurchaseInvoiceLines.Single());
            purchasing.Setup(service => service.GetPurchaseOrderById(2)).Returns(order);
            purchasing.Setup(service => service.GetPurchaseInvoiceById(4)).Returns(existing);
            var invoice = Invoice(3, 384);
            invoice.Id = 4;
            invoice.PurchaseInvoiceLines[0].Id = 20;
            invoice.PurchaseInvoiceLines.Add(new InvoiceLineDto { PurchaseOrderLineId = 12, ItemId = 5, Quantity = 2, Amount = 50 });

            Assert.IsType<ObjectResult>(Controller().SavePurchaseInvoice(invoice));
            Assert.Equal(2, existing.PurchaseInvoiceLines.Count);
            Assert.Contains(existing.PurchaseInvoiceLines, line => line.PurchaseOrderLineId == 12);
        }

        [Fact]
        public void SavePurchaseInvoice_ExistingMixedTaxes_PreservesLineTaxes()
        {
            var order = InvoiceOrder();
            order.PurchaseOrderLines.Add(new PurchaseOrderLine { Id = 12, ItemId = 5, Quantity = 2, Amount = 50 });
            var existing = new PurchaseInvoiceHeader { Id = 4, VendorId = 1 };
            existing.PurchaseInvoiceLines.Add(new PurchaseInvoiceLine { Id = 20, PurchaseOrderLineId = 11, ItemId = 4, Quantity = 3, Amount = 384, TaxGroupId = 1 });
            existing.PurchaseInvoiceLines.Add(new PurchaseInvoiceLine { Id = 21, PurchaseOrderLineId = 12, ItemId = 5, Quantity = 2, Amount = 50, TaxGroupId = 2 });
            purchasing.Setup(service => service.GetPurchaseOrderById(2)).Returns(order);
            purchasing.Setup(service => service.GetPurchaseInvoiceById(4)).Returns(existing);
            var invoice = Invoice(3, 384);
            invoice.Id = 4;
            invoice.PurchaseInvoiceLines[0].Id = 20;
            invoice.PurchaseInvoiceLines[0].TaxGroupId = 1;
            invoice.PurchaseInvoiceLines.Add(new InvoiceLineDto { Id = 21, PurchaseOrderLineId = 12, ItemId = 5, Quantity = 2, Amount = 50, TaxGroupId = 2 });

            Assert.IsType<ObjectResult>(Controller().SavePurchaseInvoice(invoice));
            Assert.Equal(1, existing.PurchaseInvoiceLines.Single(line => line.Id == 20).TaxGroupId);
            Assert.Equal(2, existing.PurchaseInvoiceLines.Single(line => line.Id == 21).TaxGroupId);
        }

        [Fact]
        public void PurchaseInvoice_LinkedOrder_IncludesOrderReferenceAndUnit()
        {
            var order = InvoiceOrder();
            order.No = "2";
            var orderLine = Assert.Single(order.PurchaseOrderLines);
            orderLine.PurhcaseOrderHeader = order;
            var invoice = new PurchaseInvoiceHeader
            {
                Id = 2,
                VendorId = 1,
                Vendor = new Vendor { Party = new Party { Name = "Vendor" } }
            };
            invoice.PurchaseInvoiceLines.Add(new PurchaseInvoiceLine
            {
                Id = 10, PurchaseOrderLineId = 11, ItemId = 4, Quantity = 8, Amount = 384
            });
            purchasing.Setup(service => service.GetPurchaseInvoiceById(2)).Returns(invoice);
            purchasing.Setup(service => service.GetPurchaseOrderLineById(11)).Returns(orderLine);

            var response = Assert.IsType<ObjectResult>(Controller().PurchaseInvoice(2));
            var result = Assert.IsType<InvoiceDto>(response.Value);
            Assert.Equal("2", result.PurchaseOrderNumber);
            Assert.Equal(2, result.PurchaseOrderHeaderId);
            Assert.Equal(7, Assert.Single(result.PurchaseInvoiceLines).MeasurementId);
        }

        [Theory]
        [InlineData(null, false)]
        [InlineData(42, true)]
        public void PurchaseInvoice_PostingStatus_UsesLedgerId(int? ledgerId, bool expected)
        {
            var invoice = new PurchaseInvoiceHeader
            {
                Id = 2,
                VendorId = 1,
                Vendor = new Vendor { Party = new Party { Name = "Vendor" }, AccountsPayableAccountId = 10 },
                GeneralLedgerHeaderId = ledgerId
            };
            if (ledgerId.HasValue)
            {
                invoice.GeneralLedgerHeader = new GeneralLedgerHeader();
                invoice.GeneralLedgerHeader.GeneralLedgerLines.Add(new GeneralLedgerLine { AccountId = 10, DrCr = DrOrCrSide.Cr, Amount = 123 });
            }
            purchasing.Setup(service => service.GetPurchaseInvoiceById(2)).Returns(invoice);

            var response = Assert.IsType<ObjectResult>(Controller().PurchaseInvoice(2));

            Assert.Equal(expected, Assert.IsType<InvoiceDto>(response.Value).Posted);
        }

        [Fact]
        public void PurchaseInvoice_UnpostedInvoice_IncludesSelectedTaxInAmount()
        {
            var invoice = new PurchaseInvoiceHeader
            {
                Id = 2, VendorId = 1, Vendor = new Vendor { Party = new Party { Name = "Vendor" } }
            };
            invoice.PurchaseInvoiceLines.Add(new PurchaseInvoiceLine { ItemId = 4, Quantity = 2, Amount = 100, Discount = 10, TaxGroupId = 3 });
            purchasing.Setup(service => service.GetPurchaseInvoiceById(2)).Returns(invoice);
            purchasing.Setup(service => service.CalculatePurchaseInvoiceTaxes(It.IsAny<IEnumerable<PurchaseInvoiceLine>>()))
                .Returns(new List<KeyValuePair<int, decimal>> { new(1, 23.40m) });

            var response = Assert.IsType<ObjectResult>(Controller().PurchaseInvoice(2));

            Assert.Equal(203.40m, Assert.IsType<InvoiceDto>(response.Value).Amount);
        }

        [Fact]
        public void PurchaseInvoice_PostedInvoice_UsesRecordedPayableForAmount()
        {
            var invoice = new PurchaseInvoiceHeader
            {
                Id = 2, VendorId = 1, GeneralLedgerHeaderId = 42,
                Vendor = new Vendor { Party = new Party { Name = "Vendor" }, AccountsPayableAccountId = 10 },
                GeneralLedgerHeader = new GeneralLedgerHeader()
            };
            invoice.PurchaseInvoiceLines.Add(new PurchaseInvoiceLine { ItemId = 4, Quantity = 2, Amount = 100, TaxGroupId = 3 });
            invoice.GeneralLedgerHeader.GeneralLedgerLines.Add(new GeneralLedgerLine { AccountId = 10, DrCr = DrOrCrSide.Cr, Amount = 219 });
            purchasing.Setup(service => service.GetPurchaseInvoiceById(2)).Returns(invoice);

            var response = Assert.IsType<ObjectResult>(Controller().PurchaseInvoice(2));

            Assert.Equal(219, Assert.IsType<InvoiceDto>(response.Value).Amount);
            purchasing.Verify(service => service.CalculatePurchaseInvoiceTaxes(It.IsAny<IEnumerable<PurchaseInvoiceLine>>()), Times.Never);
        }

        [Theory]
        [InlineData(null)]
        [InlineData(6960)]
        public void PurchaseInvoice_PostedInvoice_ReturnsRecordedTaxWithoutRecalculation(int? recordedTaxCents)
        {
            decimal? recordedTax = recordedTaxCents / 100m;
            var invoice = new PurchaseInvoiceHeader
            {
                Id = 2, VendorId = 1, GeneralLedgerHeaderId = 42, PostedTaxAmount = recordedTax,
                Vendor = new Vendor { Party = new Party { Name = "Vendor" }, AccountsPayableAccountId = 10 },
                GeneralLedgerHeader = new GeneralLedgerHeader()
            };
            invoice.GeneralLedgerHeader.GeneralLedgerLines.Add(new GeneralLedgerLine { AccountId = 10, DrCr = DrOrCrSide.Cr, Amount = 649.60m });
            purchasing.Setup(service => service.GetPurchaseInvoiceById(2)).Returns(invoice);

            var response = Assert.IsType<ObjectResult>(Controller().PurchaseInvoice(2));

            Assert.Equal(recordedTax, Assert.IsType<InvoiceDto>(response.Value).TaxAmount);
            purchasing.Verify(service => service.CalculatePurchaseInvoiceTaxes(It.IsAny<IEnumerable<PurchaseInvoiceLine>>()), Times.Never);
        }

        [Fact]
        public void SavePurchaseInvoice_PostedInvoice_RejectsChanges()
        {
            var order = InvoiceOrder();
            purchasing.Setup(service => service.GetPurchaseOrderById(2)).Returns(order);
            purchasing.Setup(service => service.GetPurchaseInvoiceById(4))
                .Returns(new PurchaseInvoiceHeader { Id = 4, VendorId = 1, GeneralLedgerHeaderId = 42 });
            var invoice = Invoice(3, 384);
            invoice.Id = 4;

            Assert.IsType<BadRequestObjectResult>(Controller().SavePurchaseInvoice(invoice));
            purchasing.Verify(service => service.SavePurchaseInvoice(It.IsAny<PurchaseInvoiceHeader>(), It.IsAny<PurchaseOrderHeader>()), Times.Never);
        }

        private static PurchaseOrderHeader InvoiceOrder()
        {
            var order = new PurchaseOrderHeader { Id = 2, VendorId = 1 };
            order.PurchaseOrderLines.Add(new PurchaseOrderLine { Id = 11, ItemId = 4, Quantity = 8, Amount = 384, MeasurementId = 7 });
            return order;
        }

        private static InvoiceDto Invoice(decimal quantity, decimal price)
        {
            var invoice = new InvoiceDto { VendorId = 1, FromPurchaseOrderId = 2 };
            invoice.PurchaseInvoiceLines.Add(new InvoiceLineDto { PurchaseOrderLineId = 11, ItemId = 4, Quantity = quantity, Amount = price });
            return invoice;
        }

        private static PurchaseOrderHeader ExistingOrder()
        {
            var order = new PurchaseOrderHeader { Id = 1, VendorId = 1 };
            order.PurchaseOrderLines.Add(new PurchaseOrderLine { Id = 3, ItemId = 2, MeasurementId = 7 });
            return order;
        }

        private PurchasingController Controller()
        {
            return new PurchasingController(Mock.Of<IAdministrationService>(), purchasing.Object, Mock.Of<IFinancialService>());
        }
    }
}
