using System.Security.Claims;
using AirCloud.Data;
using AirCloud.Models.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using AirCloud.Pages.Services;

namespace AirCloud.Pages.Admin
{
    [Authorize(Roles = "Admin")]
    public class DashboardModel : PageModel
    {
        private readonly AirCloudContext _db;
        private readonly IActivityService _act;

        public DashboardModel(AirCloudContext db, IActivityService act)
        {
            _db = db;
            _act = act;
        }

        public AdminDashboardViewModel Dashboard { get; set; } = new();

        public async Task OnGetAsync()
        {
            await LoadDashboardData();
        }

        private async Task LoadDashboardData()
        {
            // Tổng số người dùng
            Dashboard.TotalUsers = await _db.Accounts.CountAsync();

            // Tổng số đặt vé
            Dashboard.TotalBookings = await _db.Bookings.CountAsync();

            // Tổng doanh thu
            Dashboard.TotalRevenue = await _db.Bookings
                .Where(b => b.BookingStatus == "Completed")
                .SumAsync(b => b.TotalAmount);

            // Người dùng hoạt động (đăng nhập trong 30 ngày)
            var thirtyDaysAgo = DateTime.UtcNow.AddDays(-30);
            Dashboard.ActiveUsers = await _db.Accounts
                .Where(a => a.LastLoginAt >= thirtyDaysAgo)
                .CountAsync();

            // Đặt vé gần đây
            Dashboard.RecentBookings = await _db.Bookings
                .Include(b => b.Account)
                .OrderByDescending(b => b.CreatedAt)
                .Take(10)
                .Select(b => new RecentBookingViewModel
                {
                    BookingId = b.BookingId,
                    BookingCode = b.BookingCode ?? "N/A",
                    CustomerName = b.Account != null ? b.Account.FullName : "N/A",
                    Amount = b.TotalAmount,
                    Status = b.BookingStatus ?? "Unknown",
                    CreatedAt = b.CreatedAt ?? DateTime.UtcNow
                })
                .ToListAsync();

            // Hoạt động người dùng: lấy từ activity service (gần nhất)
            var recent = _act.GetRecent(10);
            Dashboard.UserActivities = recent.Select(a => new UserActivityViewModel
            {
                Username = a.Username,
                Action = a.Action,
                Timestamp = a.Timestamp,
                IpAddress = a.IpAddress ?? string.Empty
            }).ToList();
        }
    }
}