using AirCloud.Data;
using AirCloud.Models.ViewModels;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace AirCloud.Pages.Account
{
    public class RegisterModel : PageModel
    {
        private readonly AirCloudContext _db;
        private readonly IPasswordHasher<Models.Account> _hasher;

        public RegisterModel(AirCloudContext db, IPasswordHasher<Models.Account> hasher)
        {
            _db = db;
            _hasher = hasher;
        }

        [BindProperty] public RegisterRequest Input { get; set; } = new();

        public void OnGet() { }

        public async Task<IActionResult> OnPostAsync()
        {
            if (!ModelState.IsValid) return Page();

            // Kiểm tra tuổi 18
            var age = DateTime.Today.Year - Input.DateOfBirth.Year;
            if (Input.DateOfBirth.Date > DateTime.Today.AddYears(-age)) age--;
            if (age < 18)
            {
                ModelState.AddModelError(nameof(Input.DateOfBirth), "Bạn phải đủ 18 tuổi để đăng ký.");
                return Page();
            }

            if (!PasswordPolicy.IsValid(Input.Password))
            {
                ModelState.AddModelError(nameof(Input.Password), "Mật khẩu phải 8-30 ký tự, gồm chữ hoa, chữ thường, số và ký tự đặc biệt.");
                return Page();
            }

            if (!Input.AcceptTerms)
            {
                ModelState.AddModelError(nameof(Input.AcceptTerms), "Bạn phải đồng ý với điều khoản sử dụng.");
                return Page();
            }

            if (!Input.AcceptPrivacy)
            {
                ModelState.AddModelError(nameof(Input.AcceptPrivacy), "Bạn phải đồng ý với chính sách bảo mật.");
                return Page();
            }

            if (await _db.Accounts.AnyAsync(a => a.Username == Input.Username))
                ModelState.AddModelError(nameof(Input.Username), "Username đã tồn tại.");
            if (await _db.Accounts.AnyAsync(a => a.Email == Input.Email))
                ModelState.AddModelError(nameof(Input.Email), "Email đã tồn tại.");
            if (await _db.Accounts.AnyAsync(a => a.Phone == Input.Phone))
                ModelState.AddModelError(nameof(Input.Phone), "Số điện thoại đã tồn tại.");
            if (!ModelState.IsValid) return Page();

            var account = new Models.Account
            {
                Username = Input.Username,
                Email = Input.Email,
                FullName = Input.FullName,
                Phone = Input.Phone,
                DateOfBirth = DateOnly.FromDateTime(Input.DateOfBirth),
                RoleId = 1, // User
                CreatedAt = DateTime.UtcNow
            };
            account.PasswordHash = _hasher.HashPassword(account, Input.Password);

            _db.Accounts.Add(account);
            await _db.SaveChangesAsync();

            TempData["RegisterSuccess"] = "Đăng ký thành công. Vui lòng đăng nhập.";
            return RedirectToPage("/Account/Login");
        }
    }
}