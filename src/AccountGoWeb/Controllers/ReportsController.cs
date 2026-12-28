using Microsoft.AspNetCore.Mvc;

namespace AccountGoWeb.Controllers
{
    public class ReportsController : Controller
    {
        public IActionResult Customers()
        {
            ViewBag.PageContentHeader = "Customer Report";
            return View("Activity", model: "customer");
        }

        public IActionResult Vendors()
        {
            ViewBag.PageContentHeader = "Vendor Report";
            return View("Activity", model: "vendor");
        }

        public IActionResult Banks()
        {
            ViewBag.PageContentHeader = "Bank Report";
            return View("Activity", model: "bank");
        }
    }
}
