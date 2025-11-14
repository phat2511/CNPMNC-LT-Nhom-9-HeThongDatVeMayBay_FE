using System.Security.Claims;
using AirCloud.Data;
using AirCloud.Models;
using AirCloud.Models.ViewModels;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using Microsoft.AspNetCore.Authentication;
using AirCloud.Pages.Services;
using AirCloud.Services;

namespace AirCloud.Pages.Account
{
    public class ProfileModel : PageModel
    {
        private readonly AirCloudContext _db;
        private readonly IPasswordHasher<Models.Account> _hasher;
        private readonly IActivityService _act;
        private readonly INotificationService _noti;

        public ProfileModel(AirCloudContext db, IPasswordHasher<Models.Account> hasher, IActivityService act, INotificationService noti)
        {
            _db = db;
            _hasher = hasher;
            _act = act;
            _noti = noti;
        }

        public ProfileResponse Profile { get; set; } = new();
        [BindProperty] public UpdateProfileRequest UpdateInput { get; set; } = new();
        [BindProperty]
        [ValidateNever]
        public ChangePasswordRequest ChangePasswordInput { get; set; } = new();
        public async Task<IActionResult> OnGetAsync()
        {
            var ok = await LoadProfileAsync();
            return ok ? Page() : RedirectToPage("/Account/Login");
        }

        public async Task<IActionResult> OnPostUpdateAsync()
        {
            ModelState.Remove("ChangePasswordInput");
            ModelState.Remove("ChangePasswordInput.CurrentPassword");
            ModelState.Remove("ChangePasswordInput.NewPassword");
            ModelState.Remove("ChangePasswordInput.ConfirmNewPassword");
            ModelState.Remove("CurrentPassword");
            ModelState.Remove("NewPassword");
            ModelState.Remove("ConfirmNewPassword");
            ModelState.Clear();
            var ok = TryValidateModel(UpdateInput, nameof(UpdateInput));
            if (!ok)
            {
                var msgs = ModelState
                    .Where(x => x.Value?.Errors.Count > 0)
                    .Select(kv => $"{kv.Key.Replace("UpdateInput.", "")}: {string.Join(" | ", kv.Value!.Errors.Select(e => string.IsNullOrWhiteSpace(e.ErrorMessage) ? e.Exception?.Message : e.ErrorMessage))}")
                    .ToList();

                TempData["ProfileError"] = "Dữ liệu không hợp lệ: " + string.Join(" ; ", msgs);
                return Page(); // KHÔNG gọi LoadProfileAsync() ở đây
            }
            if (!ModelState.IsValid)
            {
                // In lỗi chi tiết để bạn nhìn thấy ngay trên UI
                var msgs = ModelState
                    .Where(x => x.Value?.Errors.Count > 0)
                    .Select(kv => $"{kv.Key.Replace("UpdateInput.", "")}: {string.Join(" | ", kv.Value!.Errors.Select(e => string.IsNullOrWhiteSpace(e.ErrorMessage) ? e.Exception?.Message : e.ErrorMessage))}")
                    .ToList();

                TempData["ProfileError"] = "Dữ liệu không hợp lệ: " + string.Join(" ; ", msgs);
                return Page(); // KHÔNG gọi LoadProfileAsync() ở đây
            }

            var id = GetUserId();
            if (id == null) return RedirectToPage("/Account/Login");

            var user = await _db.Accounts.FirstOrDefaultAsync(a => a.AccountId == id);
            if (user == null) return RedirectToPage("/Account/Login");

            // Kiểm tra tuổi 18+
            if (UpdateInput.DateOfBirth.HasValue)
            {
                var today = DateOnly.FromDateTime(DateTime.Today);
                var dob = UpdateInput.DateOfBirth.Value;
                var age = today.Year - dob.Year;
                if (dob > today.AddYears(-age)) age--;
                if (age < 18)
                {
                    ModelState.AddModelError("UpdateInput.DateOfBirth", "Bạn phải đủ 18 tuổi.");
                    TempData["ProfileError"] = "Dữ liệu không hợp lệ.";
                    return Page();
                }
            }

            // Trùng Username/Email/Phone
            if (await _db.Accounts.AnyAsync(a => a.Username == UpdateInput.Username && a.AccountId != id))
            { TempData["ProfileError"] = "Username đã được sử dụng."; await LoadProfileAsync(); return Page(); }
            if (await _db.Accounts.AnyAsync(a => a.Email == UpdateInput.Email && a.AccountId != id))
            { TempData["ProfileError"] = "Email đã được sử dụng."; await LoadProfileAsync(); return Page(); }
            if (await _db.Accounts.AnyAsync(a => a.Phone == UpdateInput.Phone && a.AccountId != id))
            { TempData["ProfileError"] = "Số điện thoại đã được sử dụng."; await LoadProfileAsync(); return Page(); }

            var emailChanged = !string.Equals(user.Email, UpdateInput.Email, StringComparison.OrdinalIgnoreCase);

            user.Username = UpdateInput.Username;
            user.FullName = UpdateInput.FullName;
            user.Email = UpdateInput.Email;
            user.Phone = UpdateInput.Phone;
            user.DateOfBirth = UpdateInput.DateOfBirth;

            if (emailChanged) user.IsEmailConfirmed = false;

            await _db.SaveChangesAsync();

            // activity + notification
            _act.Log(user.Username, "Cập nhật hồ sơ", HttpContext.Connection.RemoteIpAddress?.ToString());
            _noti.Add("Cập nhật hồ sơ", $"{user.Username} đã cập nhật hồ sơ", "Account");

            TempData["ProfileSuccess"] = emailChanged
                ? "Cập nhật hồ sơ thành công. Vui lòng xác minh lại email mới."
                : "Cập nhật hồ sơ thành công.";
            return RedirectToPage();
        }

        public async Task<IActionResult> OnPostChangePasswordAsync()
        {
            // Bỏ validate của form Hồ sơ khi submit Đổi mật khẩu
            ModelState.Remove("UpdateInput");
            ModelState.Remove("UpdateInput.Username");
            ModelState.Remove("UpdateInput.FullName");
            ModelState.Remove("UpdateInput.Email");
            ModelState.Remove("UpdateInput.Phone");
            ModelState.Remove("UpdateInput.DateOfBirth");



            // Chỉ validate ChangePasswordInput
            ModelState.Clear();
            var ok2 = TryValidateModel(ChangePasswordInput, nameof(ChangePasswordInput));
            if (!ok2)
            {
                var msgs = ModelState
                    .Where(x => x.Value?.Errors.Count > 0)
                    .Select(kv => $"{kv.Key.Replace("ChangePasswordInput.", "")}: {string.Join(" | ", kv.Value!.Errors.Select(e => string.IsNullOrWhiteSpace(e.ErrorMessage) ? e.Exception?.Message : e.ErrorMessage))}")
                    .ToList();
                TempData["ProfileError"] = string.Join(" ; ", msgs);
                return Page();
            }

            if (!PasswordPolicy.IsValid(ChangePasswordInput.NewPassword))
            {
                TempData["ProfileError"] = "Mật khẩu mới không đạt yêu cầu.";
                return Page();
            }

            var id = GetUserId();
            if (id == null) return RedirectToPage("/Account/Login");

            var user = await _db.Accounts.FirstOrDefaultAsync(a => a.AccountId == id);
            if (user == null) return RedirectToPage("/Account/Login");

            var vr = _hasher.VerifyHashedPassword(user, user.PasswordHash, ChangePasswordInput.CurrentPassword);
            if (vr == PasswordVerificationResult.Failed)
            {
                TempData["ProfileError"] = "Mật khẩu hiện tại không đúng.";
                return Page();
            }

            user.PasswordHash = _hasher.HashPassword(user, ChangePasswordInput.NewPassword);
            await _db.SaveChangesAsync();

            // activity + notification
            _act.Log(user.Username, "Đổi mật khẩu", HttpContext.Connection.RemoteIpAddress?.ToString());
            _noti.Add("Đổi mật khẩu", $"{user.Username} vừa đổi mật khẩu", "Security");

            TempData["ProfileSuccess"] = "Đổi mật khẩu thành công.";
            return RedirectToPage();
        }

        // Gửi mã xác minh email
        public async Task<IActionResult> OnPostSendVerifyEmailAsync([FromServices] IEmailSender emailSender)
        {
            var id = GetUserId(); if (id == null) return RedirectToPage("/Account/Login");
            // Tạo bản ghi và gửi mail tương tự API để dùng ngay cả khi không gọi API ngoài
            var user = await _db.Accounts.FindAsync(id);
            if (user == null) return RedirectToPage("/Account/Login");
            var token = Guid.NewGuid().ToString("N").Substring(0,6).ToUpperInvariant();
            _db.EmailVerifications.Add(new EmailVerification{ AccountId = user.AccountId, Code = token, CreatedAt = DateTime.UtcNow, IsUsed = false, ExpiresAt = DateTime.UtcNow.AddMinutes(15) });
            await _db.SaveChangesAsync();
            await emailSender.SendAsync(user.Email, "Xác minh email AirCloud", $"Mã xác minh của bạn: <b>{token}</b> (15 phút)");
            // activity + notification
            _act.Log(user.Username, "Yêu cầu mã xác minh email", HttpContext.Connection.RemoteIpAddress?.ToString());
            _noti.Add("Gửi mã xác minh email", $"{user.Username} yêu cầu mã xác minh email", "Account");
            TempData["ProfileSuccess"] = "Đã gửi mã xác minh qua email."; return RedirectToPage();
        }

        // Xác minh email với mã nhập từ form
        public async Task<IActionResult> OnPostVerifyEmailAsync(string token)
        {
            var id = GetUserId(); if (id == null) return RedirectToPage("/Account/Login");
            var code = (token ?? string.Empty).Trim();
            var ev = await _db.EmailVerifications.Where(x=>x.AccountId==id && x.IsUsed != true)
                .OrderByDescending(x=>x.CreatedAt).FirstOrDefaultAsync();
            if (ev == null || ev.ExpiresAt <= DateTime.UtcNow || !string.Equals(ev.Code, code, StringComparison.OrdinalIgnoreCase))
            { TempData["ProfileError"] = "Mã xác minh không hợp lệ hoặc đã hết hạn."; await LoadProfileAsync(); return Page(); }
            ev.IsUsed = true;
            var user = await _db.Accounts.FindAsync(id); user!.IsEmailConfirmed = true; await _db.SaveChangesAsync();
            // activity + notification
            _act.Log(user.Username, "Xác minh email thành công", HttpContext.Connection.RemoteIpAddress?.ToString());
            _noti.Add("Xác minh email", $"{user.Username} đã xác minh email", "Account");
            TempData["ProfileSuccess"] = "Xác minh email thành công."; return RedirectToPage();
        }

        // 2FA: gửi mã qua email
        public async Task<IActionResult> OnPostSend2FAAsync([FromServices] IEmailSender emailSender)
        {
            var id = GetUserId(); if (id == null) return RedirectToPage("/Account/Login");
            var user = await _db.Accounts.FindAsync(id); if (user == null) return RedirectToPage("/Account/Login");
            var code = new Random().Next(100000, 999999).ToString();
            _db.Otps.Add(new Otp{ AccountId = id.Value, Destination = user.Email, Purpose = "2FA", Code = code, CreatedAt = DateTime.UtcNow, IsUsed = false, ExpiresAt = DateTime.UtcNow.AddMinutes(5) });
            await _db.SaveChangesAsync();
            await emailSender.SendAsync(user.Email, "Mã bảo mật 2 lớp", $"Mã 2FA: <b>{code}</b> (5 phút)");
            // activity + notification
            _act.Log(user.Username, "Gửi mã 2FA", HttpContext.Connection.RemoteIpAddress?.ToString());
            _noti.Add("Gửi mã 2FA", $"{user.Username} yêu cầu mã 2FA", "Security");
            TempData["ProfileSuccess"] = "Đã gửi mã 2FA qua email."; return RedirectToPage();
        }

        public async Task<IActionResult> OnPostEnable2FAAsync(string code)
        {
            var id = GetUserId(); if (id == null) return RedirectToPage("/Account/Login");
            var otp = await _db.Otps.Where(o=>o.AccountId==id && o.Purpose=="2FA" && o.IsUsed != true)
                .OrderByDescending(o=>o.CreatedAt).FirstOrDefaultAsync();
            if (otp == null || otp.ExpiresAt <= DateTime.UtcNow || !string.Equals(otp.Code, (code??"").Trim()))
            { TempData["ProfileError"] = "Mã 2FA không hợp lệ/đã hết hạn."; await LoadProfileAsync(); return Page(); }
            otp.IsUsed = true; var user = await _db.Accounts.FindAsync(id); user!.IsTwoFactorEnabled = true; await _db.SaveChangesAsync();
            // activity + notification
            _act.Log(user.Username, "Bật 2FA", HttpContext.Connection.RemoteIpAddress?.ToString());
            _noti.Add("Bật 2FA", $"{user.Username} đã bật 2FA", "Security");
            TempData["ProfileSuccess"] = "Đã bật bảo mật 2 lớp."; return RedirectToPage();
        }

        public async Task<IActionResult> OnPostDisable2FAAsync()
        {
            var id = GetUserId(); if (id == null) return RedirectToPage("/Account/Login");
            var user = await _db.Accounts.FindAsync(id); if (user == null) return RedirectToPage("/Account/Login");
            user.IsTwoFactorEnabled = false; user.TwoFactorSecret = null; await _db.SaveChangesAsync();
            // activity + notification
            _act.Log(user.Username, "Tắt 2FA", HttpContext.Connection.RemoteIpAddress?.ToString());
            _noti.Add("Tắt 2FA", $"{user.Username} đã tắt 2FA", "Security");
            TempData["ProfileSuccess"] = "Đã tắt bảo mật 2 lớp."; return RedirectToPage();
        }

        // Tự khóa và tự mở khóa (chặn mở nếu admin khóa)
        public async Task<IActionResult> OnPostLockSelfAsync()
        {
            var id = GetUserId(); if (id == null) return RedirectToPage("/Account/Login");
            var u = await _db.Accounts.FindAsync(id); if (u == null) return RedirectToPage("/Account/Login");
            // Self-lock should use 'user' so both user and admin can log back in and self-unlock
            u.IsLocked = true; u.LockReason = "User self-locked"; u.LockedBy = "user"; u.LockedAt = DateTime.UtcNow; await _db.SaveChangesAsync();
            // activity + notification
            _act.Log(u.Username, "Tự khóa tài khoản", HttpContext.Connection.RemoteIpAddress?.ToString());
            _noti.Add("Tự khóa tài khoản", $"{u.Username} đã tự khóa tài khoản", "Account");
            // Sign out mọi trường hợp (user & admin). Admin vẫn đăng nhập lại được do đã nới logic Login.
            await HttpContext.SignOutAsync(Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationDefaults.AuthenticationScheme);
            return RedirectToPage("/Account/Login");
        }

        public async Task<IActionResult> OnPostUnlockSelfAsync()
        {
            var id = GetUserId(); if (id == null) return RedirectToPage("/Account/Login");
            var u = await _db.Accounts.FindAsync(id); if (u == null) return RedirectToPage("/Account/Login");
            var lockedBy = (u.LockedBy ?? string.Empty).Trim().ToLowerInvariant();
            // If locked by admin/system, do not allow self-unlock
            if (lockedBy == "admin" || lockedBy == "system")
            { TempData["ProfileError"] = "Tài khoản bị admin khóa. Không thể tự mở."; await LoadProfileAsync(); return Page(); }
            u.IsLocked = false; u.LockReason = null; u.LockedBy = null; u.LockedAt = null; await _db.SaveChangesAsync();
            // activity + notification
            _act.Log(u.Username, "Tự mở khóa tài khoản", HttpContext.Connection.RemoteIpAddress?.ToString());
            _noti.Add("Tự mở khóa tài khoản", $"{u.Username} đã tự mở khóa tài khoản", "Account");
            TempData["ProfileSuccess"] = "Đã mở khóa tài khoản."; return RedirectToPage();
        }

        // Xóa hẳn tài khoản (thử delete, fallback ẩn danh)
        public async Task<IActionResult> OnPostHardDeleteAsync()
        {
            var id = GetUserId(); if (id == null) return RedirectToPage("/Account/Login");
            var user = await _db.Accounts.FindAsync(id); if (user == null) return RedirectToPage("/Account/Login");
            try { _db.Accounts.Remove(user); await _db.SaveChangesAsync();
                // activity + notification
                _act.Log(user.Username, "Xóa tài khoản (vĩnh viễn)", HttpContext.Connection.RemoteIpAddress?.ToString());
                _noti.Add("Xóa tài khoản", $"{user.Username} đã xóa tài khoản", "Account");
                TempData["ProfileSuccess"] = "Đã xóa tài khoản vĩnh viễn."; return RedirectToPage("/Index"); }
            catch
            {
                user.IsLocked = true; user.LockReason = "User requested deletion (anonymized)"; user.LockedBy = "system"; user.LockedAt = DateTime.UtcNow;
                user.Email = $"deleted_{user.AccountId}@example.local"; user.Phone = null; user.FullName = $"Deleted User {user.AccountId}"; user.TwoFactorSecret = null; user.IsTwoFactorEnabled = false;
                await _db.SaveChangesAsync();
                // activity + notification
                _act.Log(user.Username, "Không thể xóa do ràng buộc. Đã ẩn danh và vô hiệu hóa", HttpContext.Connection.RemoteIpAddress?.ToString());
                _noti.Add("Ẩn danh tài khoản", $"{user.Username} đã được ẩn danh và vô hiệu hóa", "Account");
                TempData["ProfileSuccess"] = "Không thể xóa do ràng buộc. Đã ẩn danh và vô hiệu hóa tài khoản."; return RedirectToPage();
            }
        }

        private int? GetUserId()
        {
            var idStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            return int.TryParse(idStr, out var id) ? id : (int?)null;
        }

        private async Task<bool> LoadProfileAsync()
        {
            var id = GetUserId();
            if (id == null) return false;

            var u = await _db.Accounts.Include(a => a.Role).Include(a => a.MembershipTier)
                        .FirstOrDefaultAsync(a => a.AccountId == id);
            if (u == null) return false;

            Profile = new ProfileResponse
            {
                AccountId = u.AccountId,
                Username = u.Username,
                Email = u.Email,
                FullName = u.FullName,
                Phone = u.Phone,
                DateOfBirth = u.DateOfBirth,
                Role = u.Role?.RoleName ?? (u.RoleId == 2 ? "Admin"  : "User"),
                LoyaltyPoints = u.LoyaltyPoints,
                MembershipTier = u.MembershipTier?.Name,
                CreatedAt = u.CreatedAt,
                IsEmailConfirmed = u.IsEmailConfirmed,
                IsTwoFactorEnabled = u.IsTwoFactorEnabled,
                LastLoginAt = u.LastLoginAt,
                IsLocked = u.IsLocked,
                LockReason = u.LockReason
            };

            UpdateInput = new UpdateProfileRequest
            {
                Username = u.Username,
                FullName = u.FullName,
                Email = u.Email,
                Phone = u.Phone ?? "",
                DateOfBirth = u.DateOfBirth,
               
            };
            return true;
        }
    }
}