using System.Security.Claims;
using AirCloud.Data;
using AirCloud.Models;
using AirCloud.Models.ViewModels;
using AirCloud.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace AirCloud.Pages.Account
{
    public class TwoFactorModel : PageModel
    {
        private readonly AirCloudContext _db;
        private readonly IEmailSender _emailSender;
        private readonly ISmsSender _smsSender;

        public TwoFactorModel(AirCloudContext db, IEmailSender emailSender, ISmsSender smsSender)
        {
            _db = db;
            _emailSender = emailSender;
            _smsSender = smsSender;
        }

        [BindProperty] public TwoFactorForm Input { get; set; } = new();
        public string? ErrorMessage { get; set; }
        public string? SuccessMessage { get; set; }

        public async Task<IActionResult> OnGetAsync(string? u, bool rememberMe = false, bool resend = false)
        {
            if (string.IsNullOrWhiteSpace(u)) return RedirectToPage("/Account/Login");

            Input.UsernameOrEmail = u;
            Input.RememberMe = rememberMe;

            if (resend)
            {
                await SendLoginOtpAsync(u);
                SuccessMessage = "Đã gửi lại mã xác minh.";
            }

            return Page();
        }

        public async Task<IActionResult> OnPostAsync()
        {
            if (!ModelState.IsValid) return Page();

            var user = await _db.Accounts
                .Include(a => a.Role)
                .FirstOrDefaultAsync(a => a.Username == Input.UsernameOrEmail || a.Email == Input.UsernameOrEmail);

            if (user == null) { ErrorMessage = "Phiên đăng nhập không hợp lệ."; return Page(); }
            if (user.IsLocked) { ErrorMessage = "Tài khoản đã bị khóa."; return Page(); }

            var otp = await _db.Otps
                .Where(o => o.AccountId == user.AccountId && o.Purpose == "LOGIN" && o.IsUsed == false)
                .OrderByDescending(o => o.CreatedAt)
                .FirstOrDefaultAsync();

            if (otp == null || otp.ExpiresAt <= DateTime.UtcNow || !string.Equals(otp.Code, Input.Code))
            {
                ErrorMessage = "Mã không hợp lệ hoặc đã hết hạn.";
                return Page();
            }

            otp.IsUsed = true;
            user.LastLoginAt = DateTime.UtcNow;
            await _db.SaveChangesAsync();

            var roleName = (user.RoleId == 2) ? "Admin" : "User";
            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.NameIdentifier, user.AccountId.ToString()),
                new Claim(ClaimTypes.Name, user.Username),
                new Claim(ClaimTypes.Email, user.Email),
                new Claim(ClaimTypes.Role, roleName),
                new Claim("FullName", user.FullName ?? user.Username)
            };

            var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
            await HttpContext.SignInAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                new ClaimsPrincipal(identity),
                new AuthenticationProperties { IsPersistent = Input.RememberMe });

            return user.RoleId == 2
                ? RedirectToPage("/Admin/Dashboard")
                : RedirectToPage("/Account/Profile");
        }

        public async Task<IActionResult> OnPostResendAsync()
        {
            if (string.IsNullOrWhiteSpace(Input.UsernameOrEmail)) return RedirectToPage("/Account/Login");
            await SendLoginOtpAsync(Input.UsernameOrEmail);
            SuccessMessage = "Đã gửi lại mã xác minh.";
            return Page();
        }

        private async Task SendLoginOtpAsync(string usernameOrEmail)
        {
            var user = await _db.Accounts.FirstOrDefaultAsync(a => a.Username == usernameOrEmail || a.Email == usernameOrEmail);
            if (user == null) return;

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

            await _emailSender.SendAsync(user.Email, "Mã đăng nhập 2 bước AirCloud", $"Mã của bạn: <b>{code}</b> (5 phút).");
            if (!string.IsNullOrWhiteSpace(user.Phone))
                await _smsSender.SendAsync(user.Phone!, $"AirCloud 2FA code: {code}");
        }

        public class TwoFactorForm
        {
            public string UsernameOrEmail { get; set; } = string.Empty;
            public string Code { get; set; } = string.Empty;
            public bool RememberMe { get; set; }
        }
    }
}