using System.ComponentModel.DataAnnotations;
using Api.Controllers;
using Core.Data;
using Core.Domain;
using Core.Domain.Financials;
using Core.Domain.Items;
using Core.Domain.Purchases;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Services.Administration;
using Services.Financial;
using Services.Inventory;
using Services.Purchasing;
using VendorDto = Dto.Purchasing.Vendor;

namespace GoodBooks.ServicesTests
{
    public class VendorTests
    {
        [Theory]
        [InlineData(null, false)]
        [InlineData("", false)]
        [InlineData("Other", false)]
        [InlineData("Company", true)]
        [InlineData("Individual", true)]
        public void VendorType_RequiresValidSelection(string? vendorType, bool valid)
        {
            var vendor = new VendorDto { Name = "Vendor", VendorType = vendorType };
            var results = new List<ValidationResult>();

            var isValid = Validator.TryValidateObject(vendor, new ValidationContext(vendor), results, true);

            Assert.Equal(valid, isValid);
        }

        [Theory]
        [InlineData("Company")]
        [InlineData("Individual")]
        public void SaveAndLoadVendor_PreservesTypeAndExistingNumberAndTaxGroup(string vendorType)
        {
            var purchasing = new Mock<IPurchasingService>();
            var existing = new Vendor { Id = 42, No = "12", TaxGroupId = 7, Party = new Party() };
            purchasing.Setup(service => service.GetVendorById(42)).Returns(existing);
            var controller = new PurchasingController(Mock.Of<IAdministrationService>(), purchasing.Object,
                Mock.Of<IFinancialService>());

            var result = controller.SaveVendor(new VendorDto
            {
                Id = 42, No = "999", Name = "Vendor", VendorType = vendorType, PurchaseAccountId = 23,
                PaymentTermId = 4, PaymentMethod = 2, DiscountPercentage = 5
            });

            Assert.IsType<OkResult>(result);
            Assert.Equal("12", existing.No);
            Assert.Equal(7, existing.TaxGroupId);
            Assert.Equal(23, existing.PurchaseAccountId);
            Assert.Equal(4, existing.PaymentTermId);
            Assert.Equal(2, existing.PaymentMethod);
            Assert.Equal(5, existing.DiscountPercentage);
            purchasing.Verify(service => service.UpdateVendor(existing), Times.Once);
            var response = Assert.IsType<ObjectResult>(controller.Vendor(42));
            var loaded = Assert.IsType<VendorDto>(response.Value);
            Assert.Equal(vendorType, loaded.VendorType);
            Assert.Equal(23, loaded.PurchaseAccountId);
            Assert.Equal(4, loaded.PaymentTermId);
            Assert.Equal(2, loaded.PaymentMethod);
            Assert.Equal(5, loaded.DiscountPercentage);
        }

        [Fact]
        public void AddVendor_NewSequence_StartsAtOneAndIncrements()
        {
            var sequenceNumbers = new List<SequenceNumber>();
            var sequenceRepo = new Mock<IRepository<SequenceNumber>>();
            sequenceRepo.Setup(repo => repo.Table).Returns(() => sequenceNumbers.AsQueryable());
            sequenceRepo.Setup(repo => repo.Insert(It.IsAny<SequenceNumber>()))
                .Callback<SequenceNumber>(sequenceNumbers.Add);
            var accountRepo = new Mock<IRepository<Account>>();
            accountRepo.Setup(repo => repo.Table).Returns(new[]
            {
                new Account { Id = 1, AccountCode = "20110" },
                new Account { Id = 2, AccountCode = "50200" },
                new Account { Id = 3, AccountCode = "50400" }
            }.AsQueryable());
            var service = new PurchasingService(Mock.Of<IFinancialService>(), Mock.Of<IInventoryService>(),
                Mock.Of<IRepository<PurchaseOrderHeader>>(), Mock.Of<IRepository<PurchaseOrderLine>>(),
                Mock.Of<IRepository<PurchaseInvoiceHeader>>(), Mock.Of<IRepository<PurchaseReceiptHeader>>(),
                Mock.Of<IRepository<Vendor>>(), accountRepo.Object, Mock.Of<IRepository<Item>>(),
                Mock.Of<IRepository<Measurement>>(), sequenceRepo.Object, Mock.Of<IRepository<VendorPayment>>(),
                Mock.Of<IRepository<GeneralLedgerSetting>>(), Mock.Of<IRepository<PaymentTerm>>(),
                Mock.Of<IRepository<Bank>>(), Mock.Of<IRepository<Contact>>(),
                Mock.Of<IPurchaseOrderRepository>(), NullLogger<PurchasingService>.Instance);
            var first = new Vendor { PurchaseAccountId = 23 };
            var second = new Vendor();

            service.AddVendor(first);
            service.AddVendor(second);

            Assert.Equal("1", first.No);
            Assert.Equal("2", second.No);
            Assert.Equal(23, first.PurchaseAccountId);
            Assert.Equal(2, second.PurchaseAccountId);
        }
    }
}
