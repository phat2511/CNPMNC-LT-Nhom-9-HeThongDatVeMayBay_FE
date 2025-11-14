using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AirCloud.Pages.Admin
{
    [Authorize(Roles = "Admin")]
    public class ReportsModel : PageModel
    {
        // Bỏ dữ liệu giả lập, chờ nguồn dữ liệu thật
        public decimal? TotalRevenue { get; set; }
        public decimal? MonthlyRevenue { get; set; }
        public int? TotalBookings { get; set; }
        public decimal? AverageOrderValue { get; set; }

        [BindProperty(SupportsGet = true)]
        public DateTime? FromDate { get; set; }

        [BindProperty(SupportsGet = true)]
        public DateTime? ToDate { get; set; }

        [BindProperty(SupportsGet = true)]
        public string ReportType { get; set; } = "daily";

        public void OnGet() { }
    }
}