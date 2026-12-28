using System.Linq.Expressions;
using Api.Controllers;
using Api.Data;
using Core.Data;
using Core.Domain;
using Core.Domain.Financials;
using Core.Domain.Items;
using Core.Domain.Purchases;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Newtonsoft.Json.Linq;
using Services.Administration;
using Services.Financial;
using Services.Inventory;
using Services.Purchasing;

namespace GoodBooks.ServicesTests
{
    public class VendorPaymentPostingTests
    {
        [Theory]
        [InlineData(0, 200)]
        [InlineData(-25, 400)]
        public void SavePayment_ZeroOrNegativeBankBalance_PostsPayablesDebitAndBankCredit(decimal balance, decimal amount)
        {
            var bankAccount = new Account { AccountClass = new AccountClass { NormalBalance = "Dr" } };
            if (balance < 0)
                bankAccount.GeneralLedgerLines.Add(new GeneralLedgerLine { DrCr = DrOrCrSide.Cr, Amount = -balance });

            var financial = CreateFinancialService(true);
            financial.Setup(service => service.GetAccount(20)).Returns(bankAccount);
            var payments = new Mock<IRepository<VendorPayment>>();
            var savedPayments = new List<VendorPayment>();
            payments.Setup(repo => repo.Insert(It.IsAny<VendorPayment>())).Callback<VendorPayment>(savedPayments.Add);
            var service = CreatePurchasingService(financial.Object, payments.Object);
            var date = new DateTime(2026, 12, 14);

            service.SavePayment(1, 2, 20, amount, date);

            var saved = Assert.Single(savedPayments);
            Assert.Equal(1, saved.PurchaseInvoiceHeaderId);
            Assert.Equal(2, saved.VendorId);
            Assert.Equal(amount, saved.Amount);
            Assert.Equal(date, saved.Date);
            var ledger = saved.GeneralLedgerHeader;
            Assert.Equal(DocumentTypes.PurchaseInvoicePayment, ledger.DocumentType);
            Assert.Equal(date, ledger.Date);
            Assert.Equal(2, ledger.GeneralLedgerLines.Count);
            Assert.Contains(ledger.GeneralLedgerLines, line => line.AccountId == 10 && line.DrCr == DrOrCrSide.Dr && line.Amount == amount);
            Assert.Contains(ledger.GeneralLedgerLines, line => line.AccountId == 20 && line.DrCr == DrOrCrSide.Cr && line.Amount == amount);
        }

        [Fact]
        public void SavePayment_InvalidLedger_DoesNotSavePayment()
        {
            var payments = new Mock<IRepository<VendorPayment>>();
            var service = CreatePurchasingService(CreateFinancialService(false).Object, payments.Object);

            Assert.Throws<InvalidOperationException>(() => service.SavePayment(1, 2, 20, 200m, DateTime.Today));
            payments.Verify(repo => repo.Insert(It.IsAny<VendorPayment>()), Times.Never);
        }

        [Theory]
        [InlineData(20, true)]
        [InlineData(null, false)]
        [InlineData(0, false)]
        public void SavePayment_UsesSelectedBanksLedgerAccount(int? accountId, bool valid)
        {
            var financial = new Mock<IFinancialService>();
            financial.Setup(service => service.GetCashAndBanks()).Returns(new[] { new Bank { Id = 7, AccountId = accountId } });
            var purchasing = new Mock<IPurchasingService>();
            var controller = new PurchasingController(Mock.Of<IAdministrationService>(), purchasing.Object, financial.Object);
            var date = new DateTime(2026, 12, 14);
            dynamic request = JObject.FromObject(new { InvoiceId = 1, VendorId = 2, AccountId = 7, AmountToPay = 200m, Date = date });

            var result = controller.SavePayment(request);

            if (valid)
            {
                Assert.IsType<ObjectResult>(result);
                purchasing.Verify(service => service.SavePayment(1, 2, 20, 200m, date), Times.Once);
            }
            else
            {
                Assert.IsType<BadRequestObjectResult>(result);
                purchasing.Verify(service => service.SavePayment(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<decimal>(), It.IsAny<DateTime>()), Times.Never);
            }
        }

        [Fact]
        public void Insert_WhenSavingFails_PropagatesError()
        {
            var options = new DbContextOptionsBuilder<ApiDbContext>().Options;
            var context = new Mock<ApiDbContext>(options);
            context.Setup(db => db.Set<VendorPayment>()).Returns(new Mock<DbSet<VendorPayment>>().Object);
            context.Setup(db => db.SaveChanges()).Throws(new DbUpdateException("Save failed."));
            var repo = new EfRepository<VendorPayment>(NullLogger<VendorPayment>.Instance, context.Object);

            Assert.Throws<DbUpdateException>(() => repo.Insert(new VendorPayment()));
        }

        private static Mock<IFinancialService> CreateFinancialService(bool ledgerValid)
        {
            var financial = new Mock<IFinancialService>();
            financial.Setup(service => service.CreateGeneralLedgerLine(It.IsAny<DrOrCrSide>(), It.IsAny<int>(), It.IsAny<decimal>()))
                .Returns((DrOrCrSide side, int accountId, decimal amount) =>
                    new GeneralLedgerLine { DrCr = side, AccountId = accountId, Amount = amount });
            financial.Setup(service => service.CreateGeneralLedgerHeader(It.IsAny<DocumentTypes>(), It.IsAny<DateTime>(), It.IsAny<string>()))
                .Returns((DocumentTypes type, DateTime date, string description) =>
                    new GeneralLedgerHeader { DocumentType = type, Date = date, Description = description });
            financial.Setup(service => service.ValidateGeneralLedgerEntry(It.IsAny<GeneralLedgerHeader>())).Returns(ledgerValid);
            return financial;
        }

        private static PurchasingService CreatePurchasingService(IFinancialService financial, IRepository<VendorPayment> payments)
        {
            var vendors = new Mock<IRepository<Vendor>>();
            vendors.Setup(repo => repo.GetAllIncluding(It.IsAny<Expression<Func<Vendor, object>>[]>()))
                .Returns(new[] { new Vendor { Id = 2, AccountsPayableAccountId = 10, VendorContact = new List<VendorContact>() } }.AsQueryable());
            var sequences = new Mock<IRepository<SequenceNumber>>();
            sequences.Setup(repo => repo.Table).Returns(Array.Empty<SequenceNumber>().AsQueryable());
            return new PurchasingService(financial, Mock.Of<IInventoryService>(),
                Mock.Of<IRepository<PurchaseOrderHeader>>(), Mock.Of<IRepository<PurchaseOrderLine>>(),
                Mock.Of<IRepository<PurchaseInvoiceHeader>>(), Mock.Of<IRepository<PurchaseReceiptHeader>>(),
                vendors.Object, Mock.Of<IRepository<Account>>(), Mock.Of<IRepository<Item>>(),
                Mock.Of<IRepository<Measurement>>(), sequences.Object, payments,
                Mock.Of<IRepository<GeneralLedgerSetting>>(), Mock.Of<IRepository<PaymentTerm>>(),
                Mock.Of<IRepository<Bank>>(), Mock.Of<IRepository<Contact>>(),
                Mock.Of<IPurchaseOrderRepository>(), NullLogger<PurchasingService>.Instance);
        }
    }
}
