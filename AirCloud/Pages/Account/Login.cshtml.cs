using System.Security.Claims;
using AirCloud.Data;
using AirCloud.Models;
using AirCloud.Models.ViewModels;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using AirCloud.Pages.Services;

namespace AirCloud.Pages.Account
{
    public class LoginModel : PageModel
    {
        private readonly AirCloudContext _db;
        private readonly IPasswordHasher<Models.Account> _hasher;
        private readonly IActivityService _act;
        private readonly INotificationService _noti;

        public LoginModel(AirCloudContext db, IPasswordHasher<Models.Account> hasher, IActivityService act, INotificationService noti)
        {
            _db = db;
            _hasher = hasher;
            _act = act;
            _noti = noti;
        }

        [BindProperty] public LoginRequest Input { get; set; } = new();
        [BindProperty(SupportsGet = true)] public string? ReturnUrl { get; set; }
        public string? ErrorMessage { get; set; }

        public void OnGet() { }

        public async Task<IActionResult> OnPostAsync()
        {

            if (!ModelState.IsValid) return Page();

            var user = await _db.Accounts.Include(a => a.Role)
                .FirstOrDefaultAsync(a => a.Username == Input.UsernameOrEmail || a.Email == Input.UsernameOrEmail);

            if (user == null)
            {
                ErrorMessage = "Tài khoản hoặc mật khẩu không đúng.";
                _act.Log("anonymous", $"Đăng nhập thất bại: {Input.UsernameOrEmail}", HttpContext.Connection.RemoteIpAddress?.ToString());
                return Page();
            }

            // Nếu bị khóa: chỉ cho đăng nhập nếu là tự khóa (LockedBy = 'user').
            if (user.IsLocked == true)
            {
                var lockedBy = (user.LockedBy ?? string.Empty).Trim().ToLowerInvariant();
                if (lockedBy == "admin" || lockedBy == "system")
                {
                    ErrorMessage = "Tài khoản đã bị khóa.";
                    _act.Log(user.Username, "Đăng nhập bị chặn do bị khóa", HttpContext.Connection.RemoteIpAddress?.ToString());
                    return Page();
                }
                // lockedBy == "user" => cho phép đăng nhập để vào Profile tự mở khóa
            }

            var vr = _hasher.VerifyHashedPassword(user, user.PasswordHash, Input.Password);
            if (vr == PasswordVerificationResult.Failed)
            {
                ErrorMessage = "Tài khoản hoặc mật khẩu không đúng.";
                _act.Log(user.Username, "Đăng nhập thất bại", HttpContext.Connection.RemoteIpAddress?.ToString());
                return Page();
            }
            // Nếu đã bật 2FA -> gửi mã và chuyển sang trang nhập mã
            if (user.IsTwoFactorEnabled == true)
            {
                var code = new Random().Next(100000, 999999).ToString();

                _db.Otps.Add(new Otp
                {
                    AccountId = user.AccountId,
                    Destination = user.Email,
                    Purpose = "LOGIN",
                    Code = code,
                    CreatedAt = DateTime.UtcNow,
                    ExpiresAt = DateTime.UtcNow.AddMinutes(5),
                    IsUsed = false
                });
                await _db.SaveChangesAsync();

                // Gửi mã qua email và nếu có số điện thoại thì gửi SMS
                var emailSender = HttpContext.RequestServices.GetRequiredService<AirCloud.Services.IEmailSender>();
                var smsSender = HttpContext.RequestServices.GetRequiredService<AirCloud.Services.ISmsSender>();
                await emailSender.SendAsync(user.Email, "Mã đăng nhập 2 bước AirCloud", $"Mã của bạn: <b>{code}</b> (5 phút).");
                if (!string.IsNullOrWhiteSpace(user.Phone))
                    await smsSender.SendAsync(user.Phone!, $"AirCloud 2FA code: {code}");

                // Chuyển tới trang nhập mã 2FA
                return RedirectToPage("/Account/TwoFactor", new { u = Input.UsernameOrEmail, rememberMe = Input.RememberMe });
            }

            // Đăng nhập bình thường (không bật 2FA)
            user.LastLoginAt = DateTime.UtcNow;
            await _db.SaveChangesAsync();
            _act.Log(user.Username, "Đăng nhập thành công", HttpContext.Connection.RemoteIpAddress?.ToString());
            if (user.RoleId == 2)
            {
                _noti.Add("Admin đăng nhập", $"{user.Username} vừa đăng nhập hệ thống", "System");
            }

            // Thêm claim và đăng nhập
            var roleName = (user.RoleId == 2) ? "Admin" : "User";

            var claims = new List<Claim>
{
    new Claim(ClaimTypes.NameIdentifier, user.AccountId.ToString()),
    new Claim(ClaimTypes.Name, user.Username),           // username (sẽ hiện trên header)
    new Claim(ClaimTypes.Email, user.Email),
    new Claim(ClaimTypes.Role, roleName),
    new Claim("FullName", user.FullName ?? user.Username) // thêm full name
};

            var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
            await HttpContext.SignInAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                new ClaimsPrincipal(identity),
                new AuthenticationProperties { IsPersistent = Input.RememberMe }
            );

            // Điều hướng sau đăng nhập
            var returnUrl = ReturnUrl;
            if (string.IsNullOrWhiteSpace(returnUrl))
            {
                // lấy từ query nếu middleware đặt
                var qs = HttpContext.Request.Query["ReturnUrl"].ToString();
                if (!string.IsNullOrWhiteSpace(qs)) returnUrl = qs;
            }

            if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
            {
                return LocalRedirect(returnUrl);
            }

            // không có ReturnUrl: nếu là Admin thì về trang quản trị chat, còn lại về trang chủ
            if (user.RoleId == 2)
                return RedirectToPage("/Admin/Chat");
            return RedirectToPage("/Index");
        }
    }
}