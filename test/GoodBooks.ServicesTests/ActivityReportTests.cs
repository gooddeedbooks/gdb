using System.Linq.Expressions;
using Api.Controllers;
using Core.Data;
using Core.Domain;
using Core.Domain.Financials;
using Core.Domain.Purchases;
using Core.Domain.Sales;
using Dto.Reports;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Services.Administration;
using Services.Financial;
using Services.Inventory;
using Services.Sales;
using Services.TaxSystem;

namespace GoodBooks.ServicesTests
{
    public class ActivityReportTests
    {
        [Fact]
        public void CustomerActivity_ShowsPostedInvoicesAndPaymentsUsingLedgerAmounts()
        {
            var customer = new Customer { Id = 1, Party = new Party { Name = "Customer" }, AccountsReceivableAccountId = 10 };
            var invoices = Repository(new[]
            {
                new SalesInvoiceHeader { CustomerId = 1, Customer = customer, No = "I-1", GeneralLedgerHeaderId = 1,
                    GeneralLedgerHeader = Ledger(10, DrOrCrSide.Dr, 425m) },
                new SalesInvoiceHeader { CustomerId = 1, Customer = customer, No = "DRAFT" },
                new SalesInvoiceHeader { CustomerId = 1, Customer = customer, No = "I-OLD", GeneralLedgerHeaderId = 2,
                    GeneralLedgerHeader = Ledger(99, DrOrCrSide.Dr, 75m) }
            });
            var receipts = Repository(new[]
            {
                new SalesReceiptHeader { CustomerId = 1, Customer = customer, No = "P-1", GeneralLedgerHeaderId = 3,
                    AccountToDebitId = 20, Amount = 0, GeneralLedgerHeader = Ledger(20, DrOrCrSide.Dr, 200m) },
                new SalesReceiptHeader { CustomerId = 1, Customer = customer, No = "P-OLD", GeneralLedgerHeaderId = 4,
                    AccountToDebitId = 20, GeneralLedgerHeader = Ledger(21, DrOrCrSide.Dr, 50m) },
                new SalesReceiptHeader { CustomerId = 1, Customer = customer, No = "UNPOSTED" }
            });
            var controller = new Fixture { Invoices = invoices, Receipts = receipts }.CreateController();

            var entries = Entries(controller.CustomerActivity());

            Assert.Equal(4, entries.Count);
            Assert.Equal(425m, entries.Single(e => e.Reference == "I-1").Debit);
            Assert.Equal(200m, entries.Single(e => e.Reference == "P-1").Credit);
            var missing = entries.Single(e => e.Reference == "I-OLD");
            Assert.Null(missing.Debit);
            Assert.Contains("unavailable", missing.Warning);
            var missingPayment = entries.Single(e => e.Reference == "P-OLD");
            Assert.Null(missingPayment.Credit);
            Assert.Contains("unavailable", missingPayment.Warning);
            Assert.DoesNotContain(entries, e => e.Reference == "DRAFT" || e.Reference == "UNPOSTED");
        }

        [Fact]
        public void Customers_UsesSameTaxInclusivePostedBalanceAsReport()
        {
            var customer = new Customer { Id = 1, Party = new Party { Name = "Customer" }, PrimaryContact = new Contact(), AccountsReceivableAccountId = 10 };
            customer.SalesInvoices.Add(new SalesInvoiceHeader { CustomerId = 1, Customer = customer, GeneralLedgerHeaderId = 1, GeneralLedgerHeader = Ledger(10, DrOrCrSide.Dr, 425m) });
            customer.SalesInvoices.Add(new SalesInvoiceHeader { CustomerId = 1, Customer = customer });
            customer.SalesReceipts.Add(new SalesReceiptHeader { CustomerId = 1, Customer = customer, GeneralLedgerHeaderId = 2, AccountToDebitId = 20, GeneralLedgerHeader = Ledger(20, DrOrCrSide.Dr, 200m) });
            customer.SalesReceipts.Add(new SalesReceiptHeader { CustomerId = 1, Customer = customer });
            var report = new Fixture { Invoices = Repository(customer.SalesInvoices), Receipts = Repository(customer.SalesReceipts) }.CreateController();
            var sales = new Mock<ISalesService>();
            sales.Setup(s => s.GetCustomers()).Returns(new[] { customer });
            var controller = SalesController(sales.Object);

            var result = Assert.IsType<ObjectResult>(controller.Customers());
            var listed = Assert.Single(Assert.IsAssignableFrom<IList<global::Dto.Sales.Customer>>(result.Value));
            var reportBalance = CustomerActivityBalance.Calculate(Entries(report.CustomerActivity()));

            Assert.Equal(225m, listed.Balance);
            Assert.Equal(listed.Balance, reportBalance);
        }

        [Fact]
        public void Customers_MissingPostedLedgerAmount_ReturnsError()
        {
            var customer = new Customer { Id = 1, Party = new Party { Name = "Customer" }, PrimaryContact = new Contact(), AccountsReceivableAccountId = 10 };
            customer.SalesInvoices.Add(new SalesInvoiceHeader { Customer = customer, GeneralLedgerHeaderId = 1, GeneralLedgerHeader = Ledger(99, DrOrCrSide.Dr, 425m) });
            var sales = new Mock<ISalesService>();
            sales.Setup(s => s.GetCustomers()).Returns(new[] { customer });

            var result = Assert.IsType<ObjectResult>(SalesController(sales.Object).Customers());

            Assert.Equal(500, result.StatusCode);
        }

        [Fact]
        public void CustomerBalance_UsesAllActivityThroughEndDateForSelectedCustomer()
        {
            var entries = new[]
            {
                new ActivityEntry { EntityId = 1, Date = new DateTime(2026, 1, 1), Debit = 425m, Credit = 0 },
                new ActivityEntry { EntityId = 1, Date = new DateTime(2026, 2, 1), Debit = 0, Credit = 200m },
                new ActivityEntry { EntityId = 1, Date = new DateTime(2026, 3, 1), Debit = null, Credit = 0 },
                new ActivityEntry { EntityId = 2, Date = new DateTime(2026, 1, 1), Debit = 100m, Credit = 0 }
            };

            Assert.Equal(225m, CustomerActivityBalance.Calculate(entries, 1, new DateTime(2026, 2, 28)));
            Assert.Equal(325m, CustomerActivityBalance.Calculate(entries, null, new DateTime(2026, 2, 28)));
            Assert.Null(CustomerActivityBalance.Calculate(entries, 1));
        }

        [Fact]
        public void VendorActivity_ShowsPostedInvoicesAndPartialPayments()
        {
            var vendor = new Vendor { Id = 2, Party = new Party { Name = "Vendor" }, AccountsPayableAccountId = 30 };
            var invoices = Repository(new[]
            {
                new PurchaseInvoiceHeader { VendorId = 2, Vendor = vendor, ReferenceNo = "INV", GeneralLedgerHeaderId = 1,
                    GeneralLedgerHeader = Ledger(30, DrOrCrSide.Cr, 400m) },
                new PurchaseInvoiceHeader { VendorId = 2, Vendor = vendor, ReferenceNo = "DRAFT" }
            });
            var payments = Repository(new[]
            {
                new VendorPayment { VendorId = 2, Vendor = vendor, No = "PAY", GeneralLedgerHeaderId = 2, Amount = 200m },
                new VendorPayment { VendorId = 2, Vendor = vendor, No = "UNPOSTED", Amount = 100m }
            });
            var controller = new Fixture { PurchaseInvoices = invoices, Payments = payments }.CreateController();

            var entries = Entries(controller.VendorActivity());

            Assert.Equal(2, entries.Count);
            Assert.Equal(400m, entries.Single(e => e.Reference == "INV").Credit);
            Assert.Equal(200m, entries.Single(e => e.Reference == "PAY").Debit);
        }

        [Fact]
        public void BankActivity_UsesLinkedGlAccountAndPreservesDebitAndCredit()
        {
            var banks = Repository(new[]
            {
                new Bank { Id = 7, Name = "Operating", AccountId = 20 },
                new Bank { Id = 8, Name = "Unmapped" }
            });
            var lines = Repository(new[]
            {
                new GeneralLedgerLine { AccountId = 20, DrCr = DrOrCrSide.Dr, Amount = 500m,
                    GeneralLedgerHeader = new GeneralLedgerHeader { Id = 1, DocumentType = DocumentTypes.SalesReceipt } },
                new GeneralLedgerLine { AccountId = 20, DrCr = DrOrCrSide.Cr, Amount = 200m,
                    GeneralLedgerHeader = new GeneralLedgerHeader { Id = 2, DocumentType = DocumentTypes.PurchaseInvoicePayment } },
                new GeneralLedgerLine { AccountId = 30, DrCr = DrOrCrSide.Cr, Amount = 999m, GeneralLedgerHeader = new GeneralLedgerHeader() }
            });

            var entries = Entries(new Fixture { Banks = banks, LedgerLines = lines }.CreateController().BankActivity());

            Assert.Equal(2, entries.Count);
            Assert.All(entries, e => Assert.Equal("Operating", e.EntityName));
            Assert.Equal(500m, entries.Single(e => e.Reference == "1").Debit);
            Assert.Equal(200m, entries.Single(e => e.Reference == "2").Credit);
        }

        private static GeneralLedgerHeader Ledger(int account, DrOrCrSide side, decimal amount)
        {
            var ledger = new GeneralLedgerHeader();
            ledger.GeneralLedgerLines.Add(new GeneralLedgerLine { AccountId = account, DrCr = side, Amount = amount });
            return ledger;
        }

        private static SalesController SalesController(ISalesService sales)
        {
            return new SalesController(Mock.Of<IAdministrationService>(), sales, Mock.Of<IFinancialService>(),
                Mock.Of<IInventoryService>(), Mock.Of<ITaxService>(), NullLogger<SalesController>.Instance);
        }

        private static List<ActivityEntry> Entries(IActionResult result)
        {
            return Assert.IsType<List<ActivityEntry>>(Assert.IsType<OkObjectResult>(result).Value);
        }

        private static IRepository<T> Repository<T>(IEnumerable<T> rows) where T : BaseEntity
        {
            var data = rows.AsQueryable();
            var repo = new Mock<IRepository<T>>();
            repo.Setup(r => r.Table).Returns(data);
            repo.Setup(r => r.GetAllIncluding(It.IsAny<Expression<Func<T, object>>[]>())).Returns(data);
            return repo.Object;
        }

        private class Fixture
        {
            public IRepository<SalesInvoiceHeader> Invoices = Repository(Array.Empty<SalesInvoiceHeader>());
            public IRepository<SalesReceiptHeader> Receipts = Repository(Array.Empty<SalesReceiptHeader>());
            public IRepository<PurchaseInvoiceHeader> PurchaseInvoices = Repository(Array.Empty<PurchaseInvoiceHeader>());
            public IRepository<VendorPayment> Payments = Repository(Array.Empty<VendorPayment>());
            public IRepository<Bank> Banks = Repository(Array.Empty<Bank>());
            public IRepository<GeneralLedgerLine> LedgerLines = Repository(Array.Empty<GeneralLedgerLine>());

            public ReportsController CreateController()
            {
                return new ReportsController(Invoices, Receipts, PurchaseInvoices, Payments, Banks, LedgerLines);
            }
        }
    }
}
