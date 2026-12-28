using System.Globalization;
using System.Linq.Expressions;
using Api.Controllers;
using Core.Data;
using Core.Domain;
using Core.Domain.Financials;
using Core.Domain.Items;
using Core.Domain.Purchases;
using Core.Domain.TaxSystem;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.AspNetCore.Mvc;
using Moq;
using Services.Financial;
using Services.Inventory;
using Services.Purchasing;
using Services.Administration;

namespace GoodBooks.ServicesTests
{
    public class PurchaseInvoicePostingTests
    {
        [Theory]
        [InlineData(true, 20, 864, "112.32", "976.32")]
        [InlineData(false, 0, 1080, "0", "1080")]
        public void PostPurchaseInvoice_PostsNetInventoryAndGrossPayable(bool taxable, decimal discount, decimal net, string expectedTax, string expectedPayable)
        {
            var fixture = new Fixture(taxable, discount);
            var tax = decimal.Parse(expectedTax, CultureInfo.InvariantCulture);
            var payable = decimal.Parse(expectedPayable, CultureInfo.InvariantCulture);

            fixture.Service.PostPurchaseInvoice(1);

            var lines = fixture.Invoice.GeneralLedgerHeader.GeneralLedgerLines;
            Assert.Contains(lines, line => line.AccountId == 20 && line.DrCr == DrOrCrSide.Dr && line.Amount == net);
            Assert.Contains(lines, line => line.AccountId == 10 && line.DrCr == DrOrCrSide.Cr && line.Amount == payable);
            Assert.Equal(tax, lines.Where(line => line.AccountId == 40 || line.AccountId == 41).Sum(line => line.Amount));
            Assert.Equal(lines.Where(line => line.DrCr == DrOrCrSide.Dr).Sum(line => line.Amount),
                lines.Where(line => line.DrCr == DrOrCrSide.Cr).Sum(line => line.Amount));
            fixture.Invoices.Verify(repo => repo.Update(fixture.Invoice), Times.Once);
        }

        [Fact]
        public void PostPurchaseInvoice_InvalidTaxAccount_DoesNotSave()
        {
            var fixture = new Fixture(true, 0);
            fixture.Taxes[0].PurchasingAccountId = null;

            Assert.Throws<InvalidOperationException>(() => fixture.Service.PostPurchaseInvoice(1));
            fixture.Invoices.Verify(repo => repo.Update(It.IsAny<PurchaseInvoiceHeader>()), Times.Never);
        }

        [Fact]
        public void PostPurchaseInvoice_AlreadyPosted_DoesNotSave()
        {
            var fixture = new Fixture(false, 0);
            fixture.Invoice.GeneralLedgerHeaderId = 12;

            Assert.Throws<Exception>(() => fixture.Service.PostPurchaseInvoice(1));
            fixture.Invoices.Verify(repo => repo.Update(It.IsAny<PurchaseInvoiceHeader>()), Times.Never);
        }

        [Fact]
        public void GetPurchaseInvoiceAmount_PostedInvoice_UsesRecordedPayableRatherThanCurrentTax()
        {
            var fixture = new Fixture(true, 20);
            fixture.Invoice.GeneralLedgerHeaderId = 12;
            fixture.Invoice.GeneralLedgerHeader = new GeneralLedgerHeader();
            fixture.Invoice.GeneralLedgerHeader.GeneralLedgerLines.Add(new GeneralLedgerLine
            {
                AccountId = 10, DrCr = DrOrCrSide.Cr, Amount = 999
            });

            Assert.Equal(999, fixture.Service.GetPurchaseInvoiceAmount(fixture.Invoice));
        }

        [Fact]
        public void GetVendorBalance_UnpostedInvoice_IncludesDiscountedTax()
        {
            var fixture = new Fixture(true, 20);
            fixture.Invoice.Vendor.PurchaseInvoices.Add(fixture.Invoice);
            fixture.Invoice.Vendor.VendorPayments.Add(new VendorPayment { Amount = 100 });

            Assert.Equal(876.32m, fixture.Service.GetVendorBalance(fixture.Invoice.Vendor));
        }

        [Fact]
        public void CalculatePurchaseInvoiceTaxes_ExemptItemTax_IsExcluded()
        {
            var fixture = new Fixture(true, 0);
            fixture.ItemTaxGroup.ItemTaxGroupTax.Single(tax => tax.TaxId == 2).IsExempt = true;

            var taxes = fixture.Service.CalculatePurchaseInvoiceTaxes(fixture.Invoice.PurchaseInvoiceLines);

            Assert.Equal(54m, Assert.Single(taxes).Value);
        }

        [Fact]
        public void PostPurchaseInvoice_ItemWithoutTaxGroup_UsesSelectedTaxForTotalAndLedger()
        {
            var fixture = new Fixture(true, 0);
            fixture.Item.ItemTaxGroup = null;
            fixture.Taxes[1].Rate = 7;
            fixture.Invoice.PurchaseInvoiceLines.Clear();
            fixture.Invoice.PurchaseInvoiceLines.Add(new PurchaseInvoiceLine { ItemId = 1, Quantity = 9, Amount = 19, Discount = 5, TaxGroupId = 3 });
            fixture.Invoice.PurchaseInvoiceLines.Add(new PurchaseInvoiceLine { ItemId = 1, Quantity = 5, Amount = 10, Discount = 2, TaxGroupId = 3 });
            fixture.Invoice.PurchaseInvoiceLines.Add(new PurchaseInvoiceLine { ItemId = 1, Quantity = 7, Amount = 13, Discount = 3, TaxGroupId = 3 });

            var total = fixture.Service.GetPurchaseInvoiceAmount(fixture.Invoice);
            fixture.Service.PostPurchaseInvoice(1);

            Assert.Equal(335.68m, total);
            Assert.Contains(fixture.Invoice.GeneralLedgerHeader.GeneralLedgerLines,
                line => line.AccountId == 10 && line.DrCr == DrOrCrSide.Cr && line.Amount == total);
        }

        [Theory]
        [InlineData(true, "0")]
        [InlineData(false, "140.4")]
        public void CalculatePurchaseInvoiceTaxes_EmptyItemTaxGroup_RespectsFullExemption(bool exempt, string expected)
        {
            var fixture = new Fixture(true, 0);
            fixture.ItemTaxGroup.ItemTaxGroupTax.Clear();
            fixture.ItemTaxGroup.IsFullyExempt = exempt;

            var taxes = fixture.Service.CalculatePurchaseInvoiceTaxes(fixture.Invoice.PurchaseInvoiceLines);

            Assert.Equal(decimal.Parse(expected, CultureInfo.InvariantCulture), taxes.Sum(tax => tax.Value));
        }

        [Theory]
        [InlineData(false, "1446.40", "166.40")]
        [InlineData(true, "1446.40", "166.40")]
        public void PostPurchaseInvoice_Shipping_AppliesTaxAndBalancesLedger(bool shippingTaxable, string expectedPayable, string expectedTax)
        {
            var fixture = new Fixture(true, 0);
            var payable = decimal.Parse(expectedPayable, CultureInfo.InvariantCulture);
            var tax = decimal.Parse(expectedTax, CultureInfo.InvariantCulture);
            fixture.Invoice.ShippingHandlingCharge = 200m;
            fixture.TaxGroup.TaxAppliedToShipping = shippingTaxable;

            var preview = fixture.Service.GetPurchaseInvoiceAmount(fixture.Invoice);
            fixture.Service.PostPurchaseInvoice(1);

            var lines = fixture.Invoice.GeneralLedgerHeader.GeneralLedgerLines;
            Assert.Equal(payable, preview);
            Assert.Contains(lines, line => line.AccountId == 50 && line.DrCr == DrOrCrSide.Dr && line.Amount == 200m);
            Assert.Contains(lines, line => line.AccountId == 10 && line.DrCr == DrOrCrSide.Cr && line.Amount == payable);
            Assert.Equal(tax, lines.Where(line => line.AccountId == 40 || line.AccountId == 41).Sum(line => line.Amount));
            Assert.Equal(tax, fixture.Invoice.PostedTaxAmount);
            Assert.Equal(lines.Where(line => line.DrCr == DrOrCrSide.Dr).Sum(line => line.Amount),
                lines.Where(line => line.DrCr == DrOrCrSide.Cr).Sum(line => line.Amount));
        }

        [Fact]
        public void CalculatePurchaseInvoiceShippingTaxes_MixedLineTaxes_RequiresSelection()
        {
            var fixture = new Fixture(true, 0);
            fixture.Invoice.PurchaseInvoiceLines.Add(new PurchaseInvoiceLine { ItemId = 1, Quantity = 1, Amount = 10 });

            Assert.Throws<InvalidOperationException>(() =>
                fixture.Service.CalculatePurchaseInvoiceShippingTaxes(fixture.Invoice.PurchaseInvoiceLines, 10m));
        }

        [Fact]
        public void PostPurchaseInvoice_ShippingWithoutTax_DoesNotAddTax()
        {
            var fixture = new Fixture(false, 0);
            fixture.Invoice.ShippingHandlingCharge = 100m;

            var preview = fixture.Service.GetPurchaseInvoiceAmount(fixture.Invoice);
            fixture.Service.PostPurchaseInvoice(1);

            Assert.Equal(0m, fixture.Invoice.PostedTaxAmount);
            Assert.Contains(fixture.Invoice.GeneralLedgerHeader.GeneralLedgerLines,
                line => line.AccountId == 10 && line.DrCr == DrOrCrSide.Cr && line.Amount == preview);
        }

        [Fact]
        public void CalculatePurchaseInvoiceTax_Preview_IncludesTaxableShipping()
        {
            var fixture = new Fixture(true, 0);
            fixture.TaxGroup.TaxAppliedToShipping = false;
            var controller = new PurchasingController(Mock.Of<IAdministrationService>(), fixture.Service, Mock.Of<IFinancialService>());
            var invoice = new global::Dto.Purchasing.PurchaseInvoice { Shipping = 200m };
            invoice.PurchaseInvoiceLines.Add(new global::Dto.Purchasing.PurchaseInvoiceLine
            {
                ItemId = 1, Quantity = 3, Amount = 360, TaxGroupId = 3
            });

            var response = Assert.IsType<OkObjectResult>(controller.CalculatePurchaseInvoiceTax(invoice));
            var json = System.Text.Json.JsonSerializer.SerializeToElement(response.Value);

            Assert.Equal(166.4m, json.GetProperty("Amount").GetDecimal());
        }

        [Fact]
        public void CalculatePurchaseInvoiceTax_Example_PricesAndShippingIncludeSelectedTaxes()
        {
            var fixture = new Fixture(true, 0);
            fixture.Taxes[1].Rate = 7m;
            var controller = new PurchasingController(Mock.Of<IAdministrationService>(), fixture.Service, Mock.Of<IFinancialService>());
            var invoice = new global::Dto.Purchasing.PurchaseInvoice { Shipping = 100m };
            invoice.PurchaseInvoiceLines.Add(new global::Dto.Purchasing.PurchaseInvoiceLine
            {
                ItemId = 1, Quantity = 100, Amount = 5, Discount = 4, TaxGroupId = 3
            });

            var response = Assert.IsType<OkObjectResult>(controller.CalculatePurchaseInvoiceTax(invoice));
            var json = System.Text.Json.JsonSerializer.SerializeToElement(response.Value);

            Assert.Equal(69.60m, json.GetProperty("Amount").GetDecimal());
        }

        [Fact]
        public void PostPurchaseInvoice_ShippingWithoutConfiguredAccount_DoesNotSave()
        {
            var fixture = new Fixture(false, 0);
            fixture.Invoice.ShippingHandlingCharge = 10m;
            fixture.Settings.ShippingChargeAccountId = null;

            Assert.Throws<InvalidOperationException>(() => fixture.Service.PostPurchaseInvoice(1));
            fixture.Invoices.Verify(repo => repo.Update(It.IsAny<PurchaseInvoiceHeader>()), Times.Never);
        }

        private sealed class Fixture
        {
            public readonly Mock<IRepository<PurchaseInvoiceHeader>> Invoices = new();
            public readonly PurchaseInvoiceHeader Invoice = new()
            {
                Id = 1, VendorId = 2, Vendor = new Vendor { Id = 2, AccountsPayableAccountId = 10 }
            };
            public readonly List<Tax> Taxes = new()
            {
                new Tax { Id = 1, IsActive = true, Rate = 5, PurchasingAccountId = 40 },
                new Tax { Id = 2, IsActive = true, Rate = 8, PurchasingAccountId = 41 }
            };
            public readonly ItemTaxGroup ItemTaxGroup = new();
            public readonly TaxGroup TaxGroup = new TaxGroup { Id = 3, IsActive = true };
            public readonly GeneralLedgerSetting Settings = new GeneralLedgerSetting
            {
                GoodsReceiptNoteClearingAccountId = 30, ShippingChargeAccountId = 50
            };
            public readonly Item Item = new Item
            {
                InventoryAccount = new Account { Id = 20 }, SalesAccount = new Account(),
                CostOfGoodsSoldAccount = new Account(), InventoryAdjustmentAccount = new Account()
            };
            public readonly PurchasingService Service;

            public Fixture(bool taxable, decimal discount)
            {
                Invoice.PurchaseInvoiceLines.Add(new PurchaseInvoiceLine
                {
                    ItemId = 1, Quantity = 3, Amount = 360, Discount = discount, TaxGroupId = taxable ? 3 : null
                });
                Invoices.Setup(repo => repo.GetAllIncluding(It.IsAny<Expression<Func<PurchaseInvoiceHeader, object>>[]>()))
                    .Returns(new[] { Invoice }.AsQueryable());
                var vendor = new Mock<IRepository<Vendor>>();
                vendor.Setup(repo => repo.Table).Returns(new[] { new Vendor { Id = 2, AccountsPayableAccountId = 10 } }.AsQueryable());
                var settings = new Mock<IRepository<GeneralLedgerSetting>>();
                settings.Setup(repo => repo.Table).Returns(new[] { Settings }.AsQueryable());
                var sequences = new Mock<IRepository<SequenceNumber>>();
                sequences.Setup(repo => repo.Table).Returns(Array.Empty<SequenceNumber>().AsQueryable());
                TaxGroup.TaxGroupTax.Add(new TaxGroupTax { TaxId = 1 });
                TaxGroup.TaxGroupTax.Add(new TaxGroupTax { TaxId = 2 });
                var financial = new Mock<IFinancialService>();
                financial.Setup(service => service.GetTaxGroups()).Returns(new[] { TaxGroup });
                financial.Setup(service => service.GetTaxes()).Returns(Taxes);
                financial.Setup(service => service.CreateGeneralLedgerHeader(It.IsAny<DocumentTypes>(), It.IsAny<DateTime>(), It.IsAny<string>()))
                    .Returns(() => new GeneralLedgerHeader());
                financial.Setup(service => service.CreateGeneralLedgerLine(It.IsAny<DrOrCrSide>(), It.IsAny<int>(), It.IsAny<decimal>()))
                    .Returns((DrOrCrSide side, int account, decimal amount) => new GeneralLedgerLine { DrCr = side, AccountId = account, Amount = amount });
                financial.Setup(service => service.ValidateGeneralLedgerEntry(It.IsAny<GeneralLedgerHeader>())).Returns(true);
                var inventory = new Mock<IInventoryService>();
                ItemTaxGroup.ItemTaxGroupTax.Add(new ItemTaxGroupTax { TaxId = 1 });
                ItemTaxGroup.ItemTaxGroupTax.Add(new ItemTaxGroupTax { TaxId = 2 });
                Item.ItemTaxGroup = ItemTaxGroup;
                inventory.Setup(service => service.GetItemById(1)).Returns(Item);
                Service = new PurchasingService(financial.Object, inventory.Object,
                    Mock.Of<IRepository<PurchaseOrderHeader>>(), Mock.Of<IRepository<PurchaseOrderLine>>(),
                    Invoices.Object, Mock.Of<IRepository<PurchaseReceiptHeader>>(), vendor.Object,
                    Mock.Of<IRepository<Account>>(), Mock.Of<IRepository<Item>>(), Mock.Of<IRepository<Measurement>>(),
                    sequences.Object, Mock.Of<IRepository<VendorPayment>>(), settings.Object,
                    Mock.Of<IRepository<PaymentTerm>>(), Mock.Of<IRepository<Bank>>(), Mock.Of<IRepository<Contact>>(),
                    Mock.Of<IPurchaseOrderRepository>(), NullLogger<PurchasingService>.Instance);
            }
        }
    }
}
