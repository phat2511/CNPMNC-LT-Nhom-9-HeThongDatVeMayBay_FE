using AirCloud.Data;
using AirCloud.Models;
using AirCloud.Models.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace AirCloud.Pages.Account
{
    public class ForgotPasswordModel : PageModel
    {
        private readonly AirCloudContext _db;
        private readonly AirCloud.Services.IEmailSender _email;

        public ForgotPasswordModel(AirCloudContext db, AirCloud.Services.IEmailSender email)
        {
            _db = db;
            _email = email;
        }

        [BindProperty] public ForgotPasswordRequest Input { get; set; } = new();

        public void OnGet() { }

        public async Task<IActionResult> OnPostAsync()
        {
            if (!ModelState.IsValid) return Page();

            var user = await _db.Accounts.FirstOrDefaultAsync(a => a.Email == Input.Email);
            if (user != null)
            {
                var now = DateTime.UtcNow;

                // Rate limit 60s theo OTP gần nhất của RESET
                var last = await _db.Otps
                    .Where(o => o.AccountId == user.AccountId && o.Purpose == "RESET")
                    .OrderByDescending(o => o.CreatedAt)
                    .FirstOrDefaultAsync();

                if (last != null && last.CreatedAt.HasValue && (now - last.CreatedAt.Value).TotalSeconds < 60)
                {
                    TempData["SuccessMessage"] = "Nếu email tồn tại, mã xác minh đã được gửi.";
                    return RedirectToPage("/Account/ResetPassword", new { email = Input.Email });
                }

                // Vô hiệu hóa OTP RESET chưa dùng
                var pendings = await _db.Otps
                    .Where(o => o.AccountId == user.AccountId && o.Purpose == "RESET" && o.IsUsed == false)
                    .ToListAsync();
                foreach (var p in pendings) p.IsUsed = true;

                // Tạo mã mới
                var code = new Random().Next(100000, 999999).ToString();
                _db.Otps.Add(new Otp
                {
                    AccountId = user.AccountId,
                    Destination = user.Email,
                    Purpose = "RESET",
                    Code = code,
                    CreatedAt = now,
                    ExpiresAt = now.AddMinutes(10),
                    IsUsed = false
                });
                await _db.SaveChangesAsync();

                await _email.SendAsync(user.Email, "Mã đặt lại mật khẩu AirCloud",
                    $"Mã của bạn: <b>{code}</b> (hiệu lực 10 phút).");
                return RedirectToPage("/Account/ResetPassword", new { email = Input.Email });
            }

            TempData["SuccessMessage"] = "Nếu email tồn tại, mã xác minh đã được gửi.";
            return Page();
        }
    }
}