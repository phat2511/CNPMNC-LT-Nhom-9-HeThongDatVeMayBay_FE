using AirCloud.Data;
using AirCloud.Models;
using AirCloud.Models.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace AirCloud.Controllers.Api
{
    [ApiController]
    [Route("api/admin")]
    [Authorize(Roles = "Admin")]
    public class AdminApiController : ControllerBase
    {
        private readonly AirCloudContext _db;

        public AdminApiController(AirCloudContext db)
        {
            _db = db;
        }

        [HttpGet("dashboard")]
        public async Task<IActionResult> Dashboard()
        {
            var totalUsers = await _db.Accounts.CountAsync();
            var totalBookings = await _db.Bookings.CountAsync();
            var totalRevenue = await _db.Bookings
                .Where(b => b.BookingStatus == "Completed")
                .SumAsync(b => b.TotalAmount);
            var activeUsers = await _db.Accounts
                .Where(a => a.LastLoginAt >= DateTime.UtcNow.AddDays(-30))
                .CountAsync();

            var recentBookings = await _db.Bookings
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

            return Ok(new AdminDashboardViewModel
            {
                TotalUsers = totalUsers,
                TotalBookings = totalBookings,
                TotalRevenue = totalRevenue,
                ActiveUsers = activeUsers,
                RecentBookings = recentBookings,
                UserActivities = new List<UserActivityViewModel>()
            });
        }

        [HttpGet("users")]
        public async Task<IActionResult> GetUsers(
            string? search = null,
            string? role = null,
            string? status = null,
            int page = 1,
            int pageSize = 10)
        {
            var query = _db.Accounts.Include(a => a.Role).AsQueryable();

            if (!string.IsNullOrEmpty(search))
            {
                query = query.Where(a => a.Username.Contains(search) ||
                                       a.Email.Contains(search) ||
                                       a.FullName.Contains(search));
            }

            if (!string.IsNullOrEmpty(role))
            {
                query = query.Where(a => a.Role.RoleName == role);
            }

            if (!string.IsNullOrEmpty(status))
            {
                switch (status)
                {
                    case "Active":
                        query = query.Where(a => a.IsLocked != true && a.IsEmailConfirmed == true);
                        break;
                    case "Locked":
                        query = query.Where(a => a.IsLocked == true);
                        break;
                    case "Unconfirmed":
                        query = query.Where(a => a.IsEmailConfirmed != true);
                        break;
                }
            }

            var total = await query.CountAsync();
            var users = await query
                .OrderByDescending(a => a.CreatedAt)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(a => new
                {
                    a.AccountId,
                    a.Username,
                    a.Email,
                    a.FullName,
                    a.Phone,
                    a.DateOfBirth,
                    a.IsLocked,
                    a.IsEmailConfirmed,
                    a.LastLoginAt,
                    a.CreatedAt,
                    Role = a.Role != null ? a.Role.RoleName : "User",
                    a.LockReason
                })
                .ToListAsync();

            return Ok(new
            {
                users,
                total,
                page,
                pageSize,
                totalPages = (int)Math.Ceiling((double)total / pageSize)
            });
        }

        [HttpPost("users/{id}/lock")]
        public async Task<IActionResult> LockUser(int id, [FromBody] LockAccountRequest request)
        {
            var user = await _db.Accounts.FindAsync(id);
            if (user == null) return NotFound();

            user.IsLocked = true;
            user.LockReason = request.Reason;
            // Use short allowed tag for DB CHECK
            user.LockedBy = "admin";
            user.LockedAt = DateTime.UtcNow;

            await _db.SaveChangesAsync();

            return Ok(new { message = $"Đã khóa tài khoản {user.Username}" });
        }

        [HttpPost("users/{id}/unlock")]
        public async Task<IActionResult> UnlockUser(int id)
        {
            var user = await _db.Accounts.FindAsync(id);
            if (user == null) return NotFound();

            user.IsLocked = false;
            user.LockReason = null;
            user.LockedBy = null;

            await _db.SaveChangesAsync();

            return Ok(new { message = $"Đã mở khóa tài khoản {user.Username}" });
        }

        [HttpPost("users")]
        public async Task<IActionResult> CreateUser([FromBody] CreateUserRequest request)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);

            if (await _db.Accounts.AnyAsync(a => a.Username == request.Username))
                return Conflict(new { message = "Username đã tồn tại." });
            if (await _db.Accounts.AnyAsync(a => a.Email == request.Email))
                return Conflict(new { message = "Email đã tồn tại." });

            var account = new Account
            {
                Username = request.Username,
                Email = request.Email,
                FullName = request.FullName,
                Phone = request.Phone,
                DateOfBirth = request.DateOfBirth.HasValue ? DateOnly.FromDateTime(request.DateOfBirth.Value) : null,
                RoleId = request.RoleId,
                CreatedAt = DateTime.UtcNow,
                IsEmailConfirmed = true
            };

            _db.Accounts.Add(account);
            await _db.SaveChangesAsync();

            return Ok(new { message = "Tạo người dùng thành công", accountId = account.AccountId });
        }
        // XEM CHI TIẾT: Admin có thể xem mọi user (User/Admin)
        [HttpGet("users/{id}")]
        public async Task<IActionResult> GetUserById(int id)
        {
            var u = await _db.Accounts.Include(a => a.Role).FirstOrDefaultAsync(a => a.AccountId == id);
            if (u == null) return NotFound();
            return Ok(new
            {
                u.AccountId,
                u.Username,
                u.Email,
                u.FullName,
                u.Phone,
                u.DateOfBirth,
                u.IsLocked,
                u.IsEmailConfirmed,
                u.LastLoginAt,
                u.CreatedAt,
                Role = u.Role != null ? u.Role.RoleName : (u.RoleId == 2 ? "Admin" : "User"),
                u.LockReason
            });
        }

        // CHỈ SỬA ADMIN: không tạo model, nhận JSON động
        [HttpPut("users/{id}")]
        public async Task<IActionResult> UpdateAdminUser(int id, [FromBody] System.Text.Json.JsonElement data)
        {
            var u = await _db.Accounts.FirstOrDefaultAsync(a => a.AccountId == id);
            if (u == null) return NotFound();
            if (u.RoleId != 2) return StatusCode(403, new { message = "Chỉ được chỉnh sửa tài khoản Admin." });

            string? fullName = data.TryGetProperty("fullName", out var v1) ? v1.GetString() : null;
            string? email = data.TryGetProperty("email", out var v2) ? v2.GetString() : null;
            string? phone = data.TryGetProperty("phone", out var v3) ? v3.GetString() : null;
            DateTime? dob = data.TryGetProperty("dateOfBirth", out var v4) && v4.ValueKind != System.Text.Json.JsonValueKind.Null
                                ? v4.GetDateTime() : (DateTime?)null;

            if (!string.IsNullOrWhiteSpace(email) &&
                await _db.Accounts.AnyAsync(a => a.Email == email && a.AccountId != id))
                return Conflict(new { field = "Email", message = "Email đã được sử dụng." });

            if (!string.IsNullOrWhiteSpace(phone) &&
                await _db.Accounts.AnyAsync(a => a.Phone == phone && a.AccountId != id))
                return Conflict(new { field = "Phone", message = "SĐT đã được sử dụng." });

            if (!string.IsNullOrWhiteSpace(fullName)) u.FullName = fullName;
            if (!string.IsNullOrWhiteSpace(email)) u.Email = email;
            if (phone != null) u.Phone = string.IsNullOrWhiteSpace(phone) ? null : phone;
            if (dob.HasValue) u.DateOfBirth = DateOnly.FromDateTime(dob.Value);

            await _db.SaveChangesAsync();
            return Ok(new { message = "Đã cập nhật admin." });
        }

        // CHỈ XÓA ADMIN
        [HttpDelete("users/{id}")]
        public async Task<IActionResult> DeleteAdminUser(int id)
        {
            var u = await _db.Accounts.FirstOrDefaultAsync(a => a.AccountId == id);
            if (u == null) return NotFound();
            if (u.RoleId != 2) return StatusCode(403, new { message = "Chỉ được xóa tài khoản Admin." });

            try
            {
                _db.Accounts.Remove(u);
                await _db.SaveChangesAsync();
                return Ok(new { message = $"Đã xóa Admin {u.Username}" });
            }
            catch
            {
                // fallback ẩn danh nếu vướng ràng buộc
                u.IsLocked = true;
                u.LockReason = "Admin deleted (anonymized)";
                u.LockedBy = "system";
                u.LockedAt = DateTime.UtcNow;
                u.Email = $"deleted_{u.AccountId}@example.local";
                u.Phone = null;
                u.FullName = $"Deleted Admin {u.AccountId}";
               
                u.TwoFactorSecret = null;
                u.IsTwoFactorEnabled = false;
                await _db.SaveChangesAsync();
                return Ok(new { message = "Không thể xóa do ràng buộc. Đã ẩn danh admin." });
            }
        }
        [HttpGet("bookings")]
        public async Task<IActionResult> GetBookings(
            string? search = null,
            string? status = null,
            DateTime? fromDate = null,
            DateTime? toDate = null,
            int page = 1,
            int pageSize = 10)
        {
            var query = _db.Bookings.Include(b => b.Account).AsQueryable();

            if (!string.IsNullOrEmpty(search))
            {
                query = query.Where(b => (b.BookingCode != null && b.BookingCode.Contains(search)) ||
                                       (b.Account != null && b.Account.FullName.Contains(search)));
            }

            if (!string.IsNullOrEmpty(status))
            {
                query = query.Where(b => b.BookingStatus == status);
            }

            if (fromDate.HasValue)
            {
                query = query.Where(b => b.CreatedAt >= fromDate);
            }

            if (toDate.HasValue)
            {
                query = query.Where(b => b.CreatedAt <= toDate);
            }

            var total = await query.CountAsync();
            var bookings = await query
                .OrderByDescending(b => b.CreatedAt)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(b => new
                {
                    b.BookingId,
                    BookingCode = b.BookingCode ?? "N/A",
                    CustomerName = b.Account != null ? b.Account.FullName : "N/A",
                    b.TotalAmount,
                    BookingStatus = b.BookingStatus ?? "Unknown",
                    b.CreatedAt
                })
                .ToListAsync();

            return Ok(new
            {
                bookings,
                total,
                page,
                pageSize,
                totalPages = (int)Math.Ceiling((double)total / pageSize)
            });
        }
        [HttpGet("reports/revenue")]
        public async Task<IActionResult> GetRevenueReport(
            DateTime? fromDate = null,
            DateTime? toDate = null,
            string reportType = "daily")
        {
            var query = _db.Bookings.Where(b => b.BookingStatus == "Completed");

            if (fromDate.HasValue)
                query = query.Where(b => b.CreatedAt >= fromDate);
            if (toDate.HasValue)
                query = query.Where(b => b.CreatedAt <= toDate);

            var totalRevenue = await query.SumAsync(b => b.TotalAmount);
            var totalBookings = await query.CountAsync();
            var averageOrderValue = totalBookings > 0 ? totalRevenue / totalBookings : 0;

            return Ok(new
            {
                totalRevenue,
                totalBookings,
                averageOrderValue,
                reportType
            });
        }
        [HttpPost("notify")]
        public async Task<IActionResult> Notify([FromBody] Notification n)
        {
            n.CreatedAt = DateTime.UtcNow;
            _db.Notifications.Add(n);
            await _db.SaveChangesAsync();
            return Ok();
        }
    }
}