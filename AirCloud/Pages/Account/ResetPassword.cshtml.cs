
using AirCloud.Data;
using AirCloud.Models.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;

namespace AirCloud.Pages.Account
{
    public class ResetPasswordModel : PageModel
    {
        private readonly AirCloudContext _db;
        private readonly IPasswordHasher<AirCloud.Models.Account> _hasher;
        public ResetPasswordModel(AirCloudContext db, IPasswordHasher<AirCloud.Models.Account> hasher)
        { _db = db; _hasher = hasher; }

        [BindProperty] public ResetPasswordRequest Input { get; set; } = new();

        public void OnGet(string? email) { if (!string.IsNullOrWhiteSpace(email)) Input.Email = email; }

        public async Task<IActionResult> OnPostAsync()
        {
            if (!ModelState.IsValid) return Page();
            if (!PasswordPolicy.IsValid(Input.Password))
            { ModelState.AddModelError(nameof(Input.Password), "Mật khẩu không đạt yêu cầu."); return Page(); }

            var user = await _db.Accounts.FirstOrDefaultAsync(a => a.Email == Input.Email);
            if (user == null) { TempData["Success"] = "Đổi mật khẩu thành công."; return RedirectToPage("/Account/Login"); }

            var otp = await _db.Otps.Where(o => o.AccountId == user.AccountId && o.Purpose == "RESET" && o.IsUsed != true)
            .OrderByDescending(o => o.CreatedAt).FirstOrDefaultAsync();
            if (otp == null || otp.ExpiresAt <= DateTime.UtcNow || !string.Equals(otp.Code, Input.Token?.Trim(), StringComparison.Ordinal))
            {
                ModelState.AddModelError(nameof(Input.Token), "Mã không hợp lệ/đã hết hạn.");
                return Page();
            }
            otp.IsUsed = true;
            user.PasswordHash = _hasher.HashPassword(user, Input.Password);
            await _db.SaveChangesAsync();
            TempData["Success"] = "Đổi mật khẩu thành công.";
            return RedirectToPage("/Account/Login");
        }
    }
}