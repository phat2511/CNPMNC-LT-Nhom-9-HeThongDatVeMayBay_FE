using System.Security.Claims;
using AirCloud.Data;
using AirCloud.Models.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using AirCloud.Services;
using AirCloud.Pages.Services;

namespace AirCloud.Pages.Admin
{
    [Authorize(Roles = "Admin")]
    public class UsersModel : PageModel
    {
        private readonly AirCloudContext _db;

        private readonly IPasswordHasher<AirCloud.Models.Account> _hasher;
        private readonly INotificationService _noti;
        private readonly IActivityService _act;
        private readonly IEmailSender _email;

        public UsersModel(AirCloudContext db, IPasswordHasher<AirCloud.Models.Account> hasher, INotificationService noti, IActivityService act, IEmailSender email)
        {
            _db = db;
            _hasher = hasher;
            _noti = noti;
            _act = act;
            _email = email;
        }

        public UserManagementViewModel Users { get; set; } = new();

        [BindProperty(SupportsGet = true)]
        public string? SearchTerm { get; set; }

        [BindProperty(SupportsGet = true)]
        public string? RoleFilter { get; set; }

        [BindProperty(SupportsGet = true)]
        public string? StatusFilter { get; set; }

        [BindProperty(SupportsGet = true)]
        public int PageNumber { get; set; } = 1;

        public async Task OnGetAsync()
        {
            await LoadUsersAsync();
        }
        public async Task<IActionResult> OnPostAddUserAsync(
    string username, string fullName, string email, string? phone,
    string password, int roleId, DateTime? dateOfBirth)
        {
            if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(fullName)
                || string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
            { TempData["ErrorMessage"] = "Thiếu dữ liệu bắt buộc."; return RedirectToPage(); }

            if (dateOfBirth.HasValue)
            {
                var today = DateTime.Today; var dob = dateOfBirth.Value.Date;
                var age = today.Year - dob.Year; if (dob > today.AddYears(-age)) age--;
                if (age < 18) { TempData["ErrorMessage"] = "Người dùng phải đủ 18 tuổi."; return RedirectToPage(); }
            }

            if (!PasswordPolicy.IsValid(password)) { TempData["ErrorMessage"] = "Mật khẩu không đạt yêu cầu."; return RedirectToPage(); }
            if (await _db.Accounts.AnyAsync(a => a.Username == username)) { TempData["ErrorMessage"] = "Username đã tồn tại."; return RedirectToPage(); }
            if (await _db.Accounts.AnyAsync(a => a.Email == email)) { TempData["ErrorMessage"] = "Email đã tồn tại."; return RedirectToPage(); }
            if (!string.IsNullOrWhiteSpace(phone) && await _db.Accounts.AnyAsync(a => a.Phone == phone)) { TempData["ErrorMessage"] = "Số điện thoại đã tồn tại."; return RedirectToPage(); }

            var acc = new AirCloud.Models.Account
            {
                Username = username,
                FullName = fullName,
                Email = email,
                Phone = string.IsNullOrWhiteSpace(phone) ? null : phone,
                DateOfBirth = dateOfBirth.HasValue ? DateOnly.FromDateTime(dateOfBirth.Value) : null,
                RoleId = roleId,
                CreatedAt = DateTime.UtcNow,
                IsEmailConfirmed = true
            };
            acc.PasswordHash = _hasher.HashPassword(acc, password);
            _db.Accounts.Add(acc);
            await _db.SaveChangesAsync();

            TempData["SuccessMessage"] = "Thêm người dùng thành công.";
            return RedirectToPage();
        }

        public async Task<JsonResult> OnGetUserDetailAsync(int accountId)
        {
            var u = await _db.Accounts.Include(a => a.Role).Include(a => a.MembershipTier)
                .FirstOrDefaultAsync(a => a.AccountId == accountId);
            if (u == null) return new JsonResult(new { ok = false, message = "Không tìm thấy người dùng" }) { StatusCode = 404 };

            return new JsonResult(new
            {
                ok = true,
                data = new
                {
                    u.AccountId,
                    u.Username,
                    u.FullName,
                    u.Email,
                    u.Phone,
                    u.DateOfBirth,
                    u.IsLocked,
                    u.IsEmailConfirmed,
                    u.LastLoginAt,
                    u.CreatedAt,
                    Role = u.Role?.RoleName ?? (u.RoleId == 2 ? "Admin" : "User"),
                    u.RoleId,
                    u.LoyaltyPoints,
                    MembershipTier = u.MembershipTier?.Name,
                    u.LockReason
                }
            });
        }

        public async Task<IActionResult> OnPostEditUserAsync(
            int accountId, string fullName, string email, string? phone, int roleId, DateTime? dateOfBirth)
        {
            var u = await _db.Accounts.FirstOrDefaultAsync(a => a.AccountId == accountId);
            if (u == null) { TempData["ErrorMessage"] = "Không tìm thấy người dùng."; return RedirectToPage(); }
            if (u.RoleId != 2)
            {
                TempData["ErrorMessage"] = "Chỉ được chỉnh sửa tài khoản Admin.";
                return RedirectToPage();
            }
            if (dateOfBirth.HasValue)
            {
                var today = DateTime.Today; var dob = dateOfBirth.Value.Date;
                var age = today.Year - dob.Year; if (dob > today.AddYears(-age)) age--;
                if (age < 18) { TempData["ErrorMessage"] = "Người dùng phải đủ 18 tuổi."; return RedirectToPage(); }
            }

            if (await _db.Accounts.AnyAsync(a => a.Email == email && a.AccountId != accountId))
            { TempData["ErrorMessage"] = "Email đã được sử dụng."; return RedirectToPage(); }

            if (!string.IsNullOrWhiteSpace(phone) &&
                await _db.Accounts.AnyAsync(a => a.Phone == phone && a.AccountId != accountId))
            { TempData["ErrorMessage"] = "Số điện thoại đã được sử dụng."; return RedirectToPage(); }

            u.FullName = fullName;
            u.Email = email;
            u.Phone = string.IsNullOrWhiteSpace(phone) ? null : phone;
            u.DateOfBirth = dateOfBirth.HasValue ? DateOnly.FromDateTime(dateOfBirth.Value) : null;
            u.RoleId = roleId;

            await _db.SaveChangesAsync();
            TempData["SuccessMessage"] = "Đã cập nhật người dùng.";
            return RedirectToPage();
        }
        public async Task<IActionResult> OnPostLockUserAsync(int accountId, string reason)
        {
            var user = await _db.Accounts.FindAsync(accountId);
            if (user == null) return NotFound();

            user.IsLocked = true;
            user.LockReason = reason;
            // Use short tag for DB check/length
            user.LockedBy = "admin";
            user.LockedAt = DateTime.UtcNow;

            await _db.SaveChangesAsync();
            // notify + activity + email
            var adminName = User.FindFirstValue(ClaimTypes.Name) ?? "admin";
            _act.Log(adminName, $"Khóa tài khoản {user.Username}", HttpContext.Connection.RemoteIpAddress?.ToString());
            _noti.Add("Khóa tài khoản", $"{adminName} đã khóa {user.Username}", "Account");
            if (!string.IsNullOrWhiteSpace(user.Email))
            {
                await _email.SendAsync(user.Email, "Tài khoản của bạn đã bị khóa", $"Tài khoản {user.Username} đã bị khóa. Lý do: {System.Net.WebUtility.HtmlEncode(reason)}");
            }
            TempData["SuccessMessage"] = $"Đã khóa tài khoản {user.Username}";
            return RedirectToPage();
        }

        public async Task<IActionResult> OnPostUnlockUserAsync(int accountId)
        {
            var user = await _db.Accounts.FindAsync(accountId);
            if (user == null) return NotFound();

            user.IsLocked = false;
            user.LockReason = null;
            user.LockedBy = null;

            await _db.SaveChangesAsync();
            var adminName = User.FindFirstValue(ClaimTypes.Name) ?? "admin";
            _act.Log(adminName, $"Mở khóa tài khoản {user.Username}", HttpContext.Connection.RemoteIpAddress?.ToString());
            _noti.Add("Mở khóa tài khoản", $"{adminName} đã mở khóa {user.Username}", "Account");
            if (!string.IsNullOrWhiteSpace(user.Email))
            {
                await _email.SendAsync(user.Email, "Tài khoản đã được mở khóa", $"Tài khoản {user.Username} đã được mở khóa. Bạn có thể đăng nhập lại.");
            }
            TempData["SuccessMessage"] = $"Đã mở khóa tài khoản {user.Username}";
            return RedirectToPage();
        }

        private async Task LoadUsersAsync()
        {
            var query = _db.Accounts.Include(a => a.Role).AsQueryable();

            // Filter by search term
            if (!string.IsNullOrEmpty(SearchTerm))
            {
                query = query.Where(a => a.Username.Contains(SearchTerm) ||
                                       a.Email.Contains(SearchTerm) ||
                                       a.FullName.Contains(SearchTerm));
            }

            // Filter by role
            if (!string.IsNullOrEmpty(RoleFilter))
            {
                query = query.Where(a => a.Role != null && a.Role.RoleName == RoleFilter);
            }

            // Filter by status
            if (!string.IsNullOrEmpty(StatusFilter))
            {
                switch (StatusFilter)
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

            Users.TotalUsers = await query.CountAsync();
            Users.Users = await query
                .OrderByDescending(a => a.CreatedAt)
                .Skip((PageNumber - 1) * Users.PageSize)
                .Take(Users.PageSize)
                .ToListAsync();
        }
    }
}