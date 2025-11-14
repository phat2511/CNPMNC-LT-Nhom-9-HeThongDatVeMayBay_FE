using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AirCloud.Pages.Admin
{
    [Authorize(Roles = "Admin")]
    public class BookingsModel : PageModel
    {
        // Dữ liệu thống kê sẽ được nạp từ nguồn thật sau này.
        // Tạm thời không set giá trị giả lập.
        public int? TotalBookings { get; set; }
        public int? CompletedBookings { get; set; }
        public int? PendingBookings { get; set; }
        public decimal? TotalRevenue { get; set; }

        [BindProperty(SupportsGet = true)]
        public string? SearchTerm { get; set; }

        [BindProperty(SupportsGet = true)]
        public string? StatusFilter { get; set; }

        [BindProperty(SupportsGet = true)]
        public DateTime? FromDate { get; set; }

        [BindProperty(SupportsGet = true)]
        public DateTime? ToDate { get; set; }

        public void OnGet() { }
    }
}